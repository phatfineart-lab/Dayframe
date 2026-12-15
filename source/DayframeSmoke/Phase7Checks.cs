using Dayframe;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

// Phase 7A smart alert logic. Pure: uses a simulated clock and never touches Windows time or real data.
internal static partial class Phase7Checks
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception("Phase 7 check failed: " + message);
    }

    private static ReminderItem Smart(string title, DateTime due, RepeatUnit repeat = RepeatUnit.Monthly, int[]? days = null, bool overdue = false, ReminderKind kind = ReminderKind.Subscription)
    {
        var item = new ReminderItem { Title = title, Kind = kind, ScheduleStart = due, Repeat = repeat, Notify = true };
        AlertPlan.Apply(item, new AlertPreset { Kind = kind, Days = [.. days ?? AlertPlan.DefaultDays], OnDue = true, Time = "09:00", RepeatOverdue = overdue });
        return item;
    }

    private static ReminderItem Restart(ReminderItem item)
    {
        var copy = JsonSerializer.Deserialize<ReminderItem>(JsonSerializer.Serialize(item))!;
        ReminderSchedule.Normalize(copy);
        return copy;
    }

    // Ticks every 30 minutes like the app, optionally reloading from JSON between ticks.
    private static List<(DateTime Tick, AlertMoment Moment)> Run(ref ReminderItem item, DateTime from, DateTime to, bool restartEachTick = false)
    {
        var sent = new List<(DateTime, AlertMoment)>();
        for (var now = from; now <= to; now = now.AddMinutes(30))
        {
            if (restartEachTick) item = Restart(item);
            foreach (var alert in AlertDispatcher.Take([item], now))
                sent.AddRange(alert.Moments.Select(m => (now, m)));
        }
        return sent;
    }

    public static void AlertLogic()
    {
        // Brief example: renewal 30 Dec 2026 15:00 alerts 23, 27, 29 Dec 09:00 and 30 Dec 15:00, nothing in between.
        var due = new DateTime(2026, 12, 30, 15, 0, 0);
        var expected = new[] { new DateTime(2026, 12, 23, 9, 0, 0), new DateTime(2026, 12, 27, 9, 0, 0), new DateTime(2026, 12, 29, 9, 0, 0), due };
        foreach (var restart in new[] { false, true })
        {
            var item = Smart("Render farm", due);
            var sent = Run(ref item, new DateTime(2026, 12, 15, 0, 0, 0), new DateTime(2026, 12, 31, 23, 30, 0), restart);
            Check(sent.Select(s => s.Moment.At).SequenceEqual(expected) && sent.All(s => s.Tick == s.Moment.At),
                $"Brief schedule mismatch (restart={restart}): {string.Join(", ", sent.Select(s => $"{s.Moment.At:dd HH:mm}@{s.Tick:dd HH:mm}"))}.");
            Check(sent.Select(s => s.Moment.Offset).SequenceEqual([7, 3, 1, 0]), "Brief schedule offsets mismatch.");
        }
        var preview = AlertPlan.Upcoming(Smart("Render farm", due), new DateTime(2026, 12, 15, 10, 30, 0), 4);
        Check(preview.Select(m => m.At).SequenceEqual(expected), "Editor preview disagrees with delivery.");
        Check(AlertPlan.Summary(Smart("x", due)) == "7d · 3d · 1d · Due", "Collapsed summary text changed.");

        // Missed moments after sleep or exit: only the newest eligible one is sent, older ones are covered.
        var missed = Smart("Missed", due);
        var late = new DateTime(2026, 12, 29, 10, 0, 0);
        var once = AlertDispatcher.Take([missed], late);
        Check(once.Count == 1 && once[0].Moments.Single().Offset == 1, "Catch-up did not send only the newest missed moment.");
        Check(missed.AlertLog.Count(c => c.State == AlertState.Covered) == 2 && missed.AlertLog.Count(c => c.State == AlertState.Sent) == 1,
            "Older missed moments were not recorded as covered.");
        missed = Restart(missed);
        Check(AlertDispatcher.Take([missed], late.AddHours(2)).Count == 0, "Catch-up alert repeated after restart.");

        // Rename, notes and price edits never reset sent moments; moving only the time keeps them too.
        missed.Title = "Renamed"; missed.Notes = "New note"; missed.Amount = 999;
        missed.ScheduleStart = missed.ScheduleStart.AddHours(1);
        Check(AlertPlan.Pending(missed, late.AddHours(3)).Count == 0, "Editing name, note, price or time replayed an alert.");
        // Changing the date is a new deadline: its passed 7-day moment alerts once, later ones follow.
        missed.ScheduleStart = new DateTime(2027, 1, 5, 15, 0, 0);
        Check(AlertPlan.Pending(missed, late.AddHours(3)).Single().Offset == 7, "Moving the date did not recalculate alerts.");
        Check(AlertPlan.Upcoming(missed, late.AddHours(3), 1).Single().At == new DateTime(2027, 1, 2, 9, 0, 0), "Next alert after moving the date is wrong.");

        // Snooze postpones the current alert, merges what came due meanwhile and keeps later moments.
        var snoozed = Smart("Snoozed", due);
        var first = new DateTime(2026, 12, 23, 9, 0, 0);
        Check(AlertDispatcher.Take([snoozed], first).Count == 1, "First alert missing before snooze.");
        snoozed.SnoozeUntil = first.AddHours(1);
        Check(AlertDispatcher.Take([snoozed], first.AddMinutes(30)).Count == 0, "Alert sent during snooze.");
        var wake = AlertDispatcher.Take([snoozed], first.AddHours(1));
        Check(wake.Count == 1 && wake[0].Moments.Single().Deadline.Kind == DeadlineKind.Snooze, "Snooze did not deliver the postponed alert once.");
        Check(AlertDispatcher.Take([snoozed], first.AddHours(1.5)).Count == 0, "Snoozed alert repeated.");
        Check(AlertDispatcher.Take([snoozed], new DateTime(2026, 12, 27, 9, 0, 0)).Single().Moments.Single().Offset == 3, "Snooze lost the next moment.");
        var longSnooze = Smart("Long snooze", due);
        AlertDispatcher.Take([longSnooze], first);
        longSnooze.SnoozeUntil = new DateTime(2026, 12, 28, 9, 0, 0);
        Check(AlertDispatcher.Take([longSnooze], new DateTime(2026, 12, 27, 9, 0, 0)).Count == 0, "Moment during snooze was not held.");
        var merged = AlertDispatcher.Take([longSnooze], new DateTime(2026, 12, 28, 9, 0, 0));
        Check(merged.Count == 1 && merged[0].Moments.Count == 2, "Snooze end did not merge the held moment into one alert.");

        // Overdue: at most once per local day from the next day, at the alert time; a long gap sends one.
        var bill = Smart("Card", new DateTime(2026, 12, 20, 18, 0, 0), days: [1], overdue: true, kind: ReminderKind.CreditCard);
        var billSent = Run(ref bill, new DateTime(2026, 12, 19, 0, 0, 0), new DateTime(2026, 12, 23, 23, 30, 0));
        Check(billSent.Select(s => s.Moment.Offset).SequenceEqual([1, 0, -1, -2, -3]) &&
              billSent.Skip(2).All(s => s.Moment.At.TimeOfDay == TimeSpan.FromHours(9)), $"Overdue repeat mismatch: {string.Join(",", billSent.Select(s => $"{s.Moment.Offset}@{s.Moment.At:dd HH:mm}"))}.");
        Check(AlertDispatcher.Take([bill], new DateTime(2026, 12, 28, 12, 0, 0)).Single().Moments.Single().Offset == -8, "Overdue gap sent more than the newest day.");
        var noRepeat = Smart("No repeat", new DateTime(2026, 12, 20, 18, 0, 0), days: [1]);
        Check(Run(ref noRepeat, new DateTime(2026, 12, 19, 0, 0, 0), new DateTime(2026, 12, 23, 23, 30, 0)).Count == 2, "Overdue repeated while disabled.");

        // Only the due moment.
        var dueOnly = Smart("Due only", due, days: []);
        Check(Run(ref dueOnly, new DateTime(2026, 12, 15, 0, 0, 0), new DateTime(2026, 12, 31, 0, 0, 0)).Select(s => s.Moment.At).SequenceEqual([due]), "Due-only reminder sent advance alerts.");

        // Days are cleaned: 1–365, unique, sorted.
        Check(AlertPlan.CleanDays([3, 0, 7, 3, 400, 1, 365]).SequenceEqual([365, 7, 3, 1]), "Alert days were not cleaned.");

        // Month end and leap years keep the original anchor.
        var rent = Smart("Rent", new DateTime(2026, 1, 31, 9, 0, 0), days: [1], kind: ReminderKind.Bill);
        Check(AlertDispatcher.Take([rent], new DateTime(2026, 1, 31, 9, 0, 0)).Count == 1, "Jan 31 due alert missing.");
        ReminderSchedule.Complete(rent, new DateTime(2026, 1, 31, 10, 0, 0));
        Check(AlertPlan.Upcoming(rent, new DateTime(2026, 2, 1, 0, 0, 0), 2).Select(m => m.At).SequenceEqual([new DateTime(2026, 2, 27, 9, 0, 0), new DateTime(2026, 2, 28, 9, 0, 0)]), "Feb 28 alerts wrong.");
        ReminderSchedule.Complete(rent, new DateTime(2026, 2, 28, 10, 0, 0));
        Check(rent.DueAt == new DateTime(2026, 3, 31, 9, 0, 0) && AlertPlan.Upcoming(rent, new DateTime(2026, 3, 1), 1).Single().At == new DateTime(2026, 3, 30, 9, 0, 0), "Mar 31 anchor lost.");
        var leap = Smart("Birthday", new DateTime(2028, 2, 29, 8, 0, 0), RepeatUnit.Yearly, [7, 1], kind: ReminderKind.Birthday);
        leap.OccurrenceIndex = 1;
        Check(leap.DueAt == new DateTime(2029, 2, 28, 8, 0, 0) && AlertPlan.Upcoming(leap, new DateTime(2029, 2, 1), 3).Select(m => m.At)
            .SequenceEqual([new DateTime(2029, 2, 21, 9, 0, 0), new DateTime(2029, 2, 27, 9, 0, 0), new DateTime(2029, 2, 28, 8, 0, 0)]), "29 Feb alerts wrong.");

        // A fixed cancellation deadline stays put across several Paid renewals and is never replayed.
        var studio = Smart("Studio", new DateTime(2026, 12, 20, 9, 0, 0), days: [3, 1]);
        studio.FixedCancelAt = new DateTime(2027, 3, 18, 9, 0, 0);
        for (var paid = 0; paid < 3; paid++) ReminderSchedule.Complete(studio, studio.DueAt);
        Check(studio.DueAt == new DateTime(2027, 3, 20, 9, 0, 0) && studio.CancelAt == new DateTime(2027, 3, 18, 9, 0, 0), "Paid moved the fixed cancellation date.");
        var cancelAlert = AlertDispatcher.Take([studio], new DateTime(2027, 3, 17, 9, 0, 0));
        Check(cancelAlert.Count == 1 && cancelAlert[0].Moments.Any(m => m.Deadline.Kind == DeadlineKind.CancelBy && m.Offset == 1), "Fixed cancellation alert missing.");
        Check(cancelAlert[0].Moments.Any(m => m.Deadline.Kind == DeadlineKind.Due && m.Offset == 3), "Simultaneous renewal moment was not merged.");
        Check(cancelAlert[0].Message.Contains("Cancel by") && cancelAlert[0].Message.Contains("Renews"), "Merged message does not describe both deadlines.");
        Check(studio.AlertLog.Count(c => c.State == AlertState.Sent) == 2, "Merged alert did not record each deadline.");
        Check(studio.BillingStatus == null && studio.Enabled && !studio.Completed, "Cancel by changed the billing status.");
        ReminderSchedule.Complete(studio, new DateTime(2027, 3, 17, 10, 0, 0));
        Check(AlertPlan.Pending(studio, new DateTime(2027, 3, 17, 10, 0, 0)).Count == 0 && studio.CancelAt == new DateTime(2027, 3, 18, 9, 0, 0),
            "Paid replayed the cancellation alert or moved its date.");

        // Cancellation on the renewal day: one alert, two checkpoints.
        var sameDay = Smart("Same day", new DateTime(2026, 12, 20, 9, 0, 0), days: [1]);
        sameDay.CancelBeforeDays = 0;
        var both = AlertDispatcher.Take([sameDay], new DateTime(2026, 12, 20, 9, 0, 0));
        Check(both.Count == 1 && both[0].Moments.Select(m => m.Deadline.Kind).OrderBy(k => k).SequenceEqual([DeadlineKind.Due, DeadlineKind.CancelBefore]), "Same-day cancel and renewal were not merged.");

        // Reading Today, previews and plans many times never consumes alerts.
        var state = new AppState();
        var read = Smart("Read only", due);
        state.Reminders.Add(read);
        var readAt = new DateTime(2026, 12, 23, 10, 0, 0);
        for (var i = 0; i < 5; i++)
        {
            TodayBuilder.Build(state, readAt);
            AlertPlan.Pending(read, readAt);
            AlertPlan.Upcoming(read, readAt, 3);
            ReminderSchedule.NeedsAttention(read, readAt);
        }
        Check(read.AlertLog.Count == 0 && AlertDispatcher.Take([read], readAt).Count == 1, "Reading reminders consumed an alert.");

        // Paused, completed and stopped billing do not alert; resuming covers what passed.
        var paused = Smart("Paused", due);
        paused.Enabled = false;
        Check(AlertDispatcher.Take([paused], new DateTime(2026, 12, 29, 10, 0, 0)).Count == 0, "Paused reminder alerted.");
        paused.Enabled = true;
        AlertDispatcher.CoverCurrent(paused, new DateTime(2026, 12, 29, 10, 0, 0));
        Check(AlertDispatcher.Take([paused], new DateTime(2026, 12, 29, 11, 0, 0)).Count == 0, "Resume replayed a passed moment.");
        Check(AlertDispatcher.Take([paused], due).Count == 1, "Resume lost the next moment.");
        var cancelled = Smart("Cancelled", due);
        cancelled.BillingStatus = BillingStatus.Cancelled; cancelled.BillingStatusFrom = new DateTime(2026, 12, 25);
        Check(AlertDispatcher.Take([cancelled], new DateTime(2026, 12, 29, 10, 0, 0)).Count == 0 && !ReminderSchedule.NeedsAttention(cancelled, new DateTime(2026, 12, 29, 10, 0, 0)),
            "Cancelled subscription alerted for a renewal after billing stopped.");

        // Notifications off: nothing is sent or recorded, but the in-app light still sees attention.
        var silent = Smart("Silent", due);
        silent.Notify = false;
        Check(AlertDispatcher.Take([silent], new DateTime(2026, 12, 29, 10, 0, 0)).Count == 0 && silent.AlertLog.Count == 0 &&
              ReminderSchedule.NeedsAttention(silent, new DateTime(2026, 12, 29, 10, 0, 0)), "Notify off changed delivery or attention.");

        // Classic reminders keep the Phase 6 behaviour: daily inside the lead window, at due-time offsets.
        var legacy = JsonSerializer.Deserialize<ReminderItem>("""{"Title":"Legacy","Kind":0,"ScheduleStart":"2026-12-30T15:00:00","LeadDays":3,"Notify":true,"LastNotificationKey":"x"}""")!;
        ReminderSchedule.Normalize(legacy);
        Check(!AlertPlan.IsSmart(legacy) && legacy.AlertLog.Count == 0 && legacy.LastNotificationKey == "x", "Legacy reminder did not stay Classic.");
        var classicDays = new List<DateTime>();
        var legacy2 = JsonSerializer.Deserialize<ReminderItem>("""{"Title":"Legacy","Kind":0,"ScheduleStart":"2026-12-30T15:00:00","LeadDays":3,"Notify":true}""")!;
        for (var now = new DateTime(2026, 12, 26, 0, 0, 0); now <= new DateTime(2026, 12, 30, 23, 30, 0); now = now.AddMinutes(30))
            if (AlertDispatcher.Take([legacy2], now).Count > 0) classicDays.Add(now);
        Check(classicDays.SequenceEqual([new DateTime(2026, 12, 27, 15, 0, 0), new DateTime(2026, 12, 28, 0, 0, 0), new DateTime(2026, 12, 29, 0, 0, 0), new DateTime(2026, 12, 30, 0, 0, 0), new DateTime(2026, 12, 30, 15, 0, 0)]),
            $"Classic delivery changed: {string.Join(", ", classicDays.Select(d => d.ToString("dd HH:mm")))}.");

        // Checkpoints survive copy and stay bounded.
        var heavy = Smart("Heavy", due, RepeatUnit.Daily, [1], overdue: true);
        for (var day = 0; day < 120; day++) AlertDispatcher.Take([heavy], due.AddDays(day));
        Check(heavy.AlertLog.Count <= AlertPlan.MaxCheckpoints && Restart(heavy).AlertLog.Count == heavy.AlertLog.Count, "Checkpoint log is unbounded or lost on copy.");

        Console.WriteLine("Phase 7A logic: alert moments, catch-up, snooze, overdue, month-end/leap, fixed cancel, merge, read-only views, pause/billing, Classic and persistence passed.");
    }
}
