using Dayframe;
using System;
using System.Linq;
using System.Text.Json;

// Regressions from the Phase 7 Windows QA (docs/handoff/05-QA-Phase7.md), on a simulated clock.
internal static partial class Phase7Checks
{
    private static ReminderItem QaPlan(DateTime day, int inDays)
    {
        var item = new ReminderItem
        {
            Title = "QA", Kind = ReminderKind.Subscription, ScheduleStart = day.AddDays(inDays).AddHours(9), Amount = 100m, Currency = "USD",
            Repeat = RepeatUnit.Monthly, BillingStatus = BillingStatus.Active, AlertDays = [7, 3, 1], AlertTime = "09:00", AlertOnDue = true
        };
        return item;
    }

    private sealed record Views(string Status, bool Attention, string[] Today, string[] Alerts, int Renewals, int Cancels, int OverdueCount, decimal Monthly, string[] Calendar);

    // Every surface the QA compared: status, attention, Today, delivery, Subscriptions and Calendar.
    private static Views Look(ReminderItem item, DateTime now, bool consumeAlerts = false)
    {
        var state = new AppState(); state.Reminders.Add(consumeAlerts ? item : item.Copy());
        var today = TodayBuilder.Build(state, now);
        var ledger = SubscriptionLedger.Build(state.Reminders, now);
        var alerts = AlertDispatcher.Take(state.Reminders, now);
        var total = ledger.Totals.FirstOrDefault();
        return new Views(ReminderSchedule.Status(item, now), ReminderSchedule.NeedsAttention(item, now),
            today.Reminders.Select(r => r.SecondaryLine).ToArray(), alerts.Select(a => a.Message).ToArray(),
            ledger.Upcoming.Count(e => e.Kind == SubscriptionEntryKind.Renew), ledger.Upcoming.Count(e => e.Kind == SubscriptionEntryKind.CancelBy),
            total?.OverdueCount ?? 0, total?.Monthly ?? 0m,
            ReminderSchedule.InRange(item, now.Date, now.Date.AddDays(7)).Select(e => e.Label).ToArray());
    }

    private static string Show(Views v) =>
        $"status={v.Status} attention={v.Attention} today=[{string.Join(", ", v.Today)}] alerts=[{string.Join(", ", v.Alerts)}] renewals={v.Renewals} cancels={v.Cancels} overdue={v.OverdueCount} monthly={v.Monthly} calendar=[{string.Join(", ", v.Calendar)}]";

    public static void QaRegressions()
    {
        var day = new DateTime(2026, 12, 15);
        var now = day.AddHours(11);

        // P1 · A fixed cancel deadline that passed yesterday, never confirmed: the old deadline is dropped
        // everywhere at the end of its day, and the plan keeps billing normally.
        var expired = QaPlan(day, 26); expired.FixedCancelAt = day.AddDays(-1).AddHours(9);
        var v = Look(expired, now);
        Check(v.Status == "In 26 days" && !v.Attention && v.Today.Length == 0 && v.Alerts.Length == 0 && v.Renewals == 1 && v.Cancels == 0 && v.Monthly == 100m && v.Calendar.Length == 0,
            "Expired cancel deadline still shown or billing changed: " + Show(v));
        Check(expired.BillingStatus == BillingStatus.Active, "A passed cancel deadline changed the billing status.");
        var sameDay = Look(expired, day.AddDays(-1).AddHours(20));
        Check(sameDay.Status == "Cancellation deadline reached" && sameDay.Attention && sameDay.Today.Single().Contains("Cancel deadline"),
            "Cancel deadline must stay visible until the end of its own day: " + Show(sameDay));

        // P1 · Cancelled from the same day as its fixed cancel deadline: no cancel alert, no renewal anywhere.
        var cancelled = QaPlan(day, 5); cancelled.FixedCancelAt = day.AddHours(9);
        SubscriptionLedger.SetBilling(cancelled, BillingStatus.Cancelled, day);
        v = Look(cancelled, now);
        Check(v.Status == "Cancelled" && !v.Attention && v.Today.Length == 0 && v.Alerts.Length == 0 && v.Renewals == 0 && v.Cancels == 0 && v.Monthly == 0m && v.Calendar.Length == 0,
            "Cancelled plan still alerts or shows a renewal: " + Show(v));
        // At the cancel moment itself and on the day before the deadline, nothing about cancelling is sent.
        Check(Look(cancelled, day.AddHours(9)).Alerts.Length == 0 && Look(cancelled, day.AddDays(-1).AddHours(9)).Alerts.Length == 0, "Cancelled plan sent a cancel-by alert.");

        // P1 · Studio: cancelled from 18 Dec (its cancel-by date), renewal 20 Dec. Scheduled stop is shown, 20 Dec is gone.
        var studio = QaPlan(day, 5); studio.FixedCancelAt = day.AddDays(3).AddHours(9);
        SubscriptionLedger.SetBilling(studio, BillingStatus.Cancelled, day.AddDays(3));
        v = Look(studio, now);
        Check(v.Status == "Cancels 18 Dec" && !v.Attention && v.Today.Length == 0 && v.Alerts.Length == 0 && v.Renewals == 0 && v.Cancels == 0 && v.Monthly == 0m && v.Calendar.Length == 0,
            "Scheduled cancellation still shows Cancel by or the 20 Dec renewal: " + Show(v));
        Check(ReminderSchedule.InRange(studio, day, day.AddDays(60)).All(e => e.IsCompleted), "Calendar kept renewals after the cancellation date.");
        var studioDays = AlertPlan.Upcoming(studio, now, 5);
        Check(studioDays.Count == 0, "Alert preview still lists moments for a cancelled plan.");
        Check(Look(studio, day.AddDays(4).AddHours(10)).Status == "Cancelled", "Status after the stop date is not Cancelled.");

        // P1 · Billing paused from the fixed deadline day itself (not the day before): nothing left to cancel.
        var pausedOnDeadline = QaPlan(day, 5); pausedOnDeadline.FixedCancelAt = day.AddDays(2).AddHours(9);
        SubscriptionLedger.SetBilling(pausedOnDeadline, BillingStatus.Paused, day.AddDays(2));
        v = Look(pausedOnDeadline, day.AddDays(2).AddHours(8));
        Check(v.Alerts.Length == 0 && !v.Attention && v.Cancels == 0 && v.Calendar.All(c => !c.StartsWith("Cancel", StringComparison.Ordinal)),
            "Billing paused from the deadline day still alerts to cancel: " + Show(v));
        // Paused from the day after the deadline: the deadline still matters on its own day.
        var pausedAfter = QaPlan(day, 5); pausedAfter.FixedCancelAt = day.AddDays(2).AddHours(9);
        SubscriptionLedger.SetBilling(pausedAfter, BillingStatus.Paused, day.AddDays(3));
        Check(ReminderSchedule.ActiveCancelAt(pausedAfter, day.AddDays(2).AddHours(8)) == pausedAfter.FixedCancelAt, "A deadline before the billing pause was dropped.");
        // Rolling deadline guarding a renewal that falls after a billing pause: dropped too.
        var rollingPaused = QaPlan(day, 5); rollingPaused.CancelBeforeDays = 2;
        SubscriptionLedger.SetBilling(rollingPaused, BillingStatus.Paused, day.AddDays(4));
        v = Look(rollingPaused, now);
        Check(ReminderSchedule.ActiveCancelAt(rollingPaused, now) == null && v.Alerts.Length == 0 && v.Cancels == 0, "Rolling deadline before a paused renewal still alerts: " + Show(v));

        // P1 · Cancelled today, renewal yesterday: the unpaid period before the stop date is still owed and alerts as overdue.
        var owed = QaPlan(day, -1);
        SubscriptionLedger.SetBilling(owed, BillingStatus.Cancelled, day);
        v = Look(owed, now);
        Check(v.Status == "Overdue" && v.Attention && v.Today.Single().StartsWith("Renewal overdue", StringComparison.Ordinal) && v.Alerts.Single().StartsWith("Overdue since", StringComparison.Ordinal)
              && v.OverdueCount == 1 && v.Monthly == 0m, "Debt before the cancellation date was lost: " + Show(v));
        SubscriptionLedger.MarkPaid(owed, now, 100m, "USD");
        v = Look(owed, now.AddMinutes(1));
        Check(v.Status == "Cancelled" && !v.Attention && v.Today.Length == 0 && v.Alerts.Length == 0 && owed.History.Count == 1, "Paying the last owed period did not leave a clean cancelled plan: " + Show(v));

        // A stale command must never record the next period after billing stops.
        foreach (var plan in new[] { cancelled, studio, pausedOnDeadline, owed })
        {
            var snapshot = JsonSerializer.Serialize(plan);
            ReminderSchedule.Complete(plan, now);
            SubscriptionLedger.MarkPaid(plan, now, 100m, "USD");
            Check(!ReminderSchedule.CanComplete(plan) && JsonSerializer.Serialize(plan) == snapshot,
                "A stopped period changed via Done or Mark paid.");
        }
        foreach (var stop in new[] { BillingStatus.Paused, BillingStatus.Cancelled })
        {
            var debt = QaPlan(day, -1);
            debt.Repeat = RepeatUnit.Daily;
            SubscriptionLedger.SetBilling(debt, stop, day);
            ReminderSchedule.Complete(debt, now);
            ReminderSchedule.Complete(debt, now);
            SubscriptionLedger.MarkPaid(debt, now, 100m, "USD");
            Check(debt.History.Count == 1 && debt.OccurrenceIndex == 1 && debt.History.Single().DueAt.Date == day.AddDays(-1)
                && SubscriptionLedger.History([debt]).Single().Totals.Single().Total == 100m,
                "Only the last pre-stop debt should be payable, exactly once.");
        }

        // P1 · Pause reminders never changes billing. A plan with unknown billing that was active is recorded as Active first.
        var legacy = QaPlan(day, 4); legacy.BillingStatus = null; legacy.AlertDays = null;
        Check(Look(legacy, now).Monthly == 100m, "Phase 6 active plan not counted.");
        ReminderSchedule.SetEnabled(legacy, false, now);
        Check(!legacy.Enabled && legacy.BillingStatus == BillingStatus.Active && Look(legacy, now).Monthly == 100m, "Pausing reminders removed an active plan from totals.");
        legacy = JsonSerializer.Deserialize<ReminderItem>(JsonSerializer.Serialize(legacy))!;
        ReminderSchedule.Normalize(legacy);
        Check(Look(legacy, now).Monthly == 100m, "Paused plan dropped from totals after reload.");
        ReminderSchedule.SetEnabled(legacy, true, now);
        Check(legacy.Enabled && legacy.BillingStatus == BillingStatus.Active && Look(legacy, now).Monthly == 100m, "Resuming reminders changed billing.");
        // D3 is unchanged: data that was already paused with unknown billing stays unconfirmed.
        var unknown = QaPlan(day, 4); unknown.BillingStatus = null; unknown.Enabled = false;
        Check(SubscriptionLedger.Build([unknown], now).NeedsConfirmation.Single() == unknown && unknown.BillingStatus == null, "D3 legacy plan was counted or changed.");
        ReminderSchedule.SetEnabled(unknown, false, now);
        Check(unknown.BillingStatus == null, "Pausing an already paused plan guessed its billing.");
        // New subscriptions record their billing explicitly.
        var fresh = new ReminderItem { Kind = ReminderKind.Subscription, Title = "New", ScheduleStart = day.AddDays(3), Amount = 5m, Repeat = RepeatUnit.Monthly };
        SubscriptionLedger.PrepareNew(fresh);
        Check(fresh.BillingStatus == BillingStatus.Active, "New subscription left billing unknown.");
        var other = new ReminderItem { Kind = ReminderKind.Bill, Title = "Bill", ScheduleStart = day.AddDays(3) };
        SubscriptionLedger.PrepareNew(other);
        Check(other.BillingStatus == null, "Billing status set on a non-subscription.");

        // P2 · Daily plan unpaid for 410 days: every overdue period counted, plus 30 days ahead.
        var daily = QaPlan(day, -410); daily.Repeat = RepeatUnit.Daily;
        var ledger = SubscriptionLedger.Build([daily], now);
        var usd = ledger.Totals.Single();
        Check(usd.OverdueCount == 410 && usd.Overdue == 41_000m && usd.DueSoonCount == 30 && usd.DueSoon == 3_000m,
            $"Daily overdue/30-day mismatch: overdue {usd.OverdueCount}={usd.Overdue}, next30 {usd.DueSoonCount}={usd.DueSoon}.");
        Check(ledger.Overdue.Count == 1 && ledger.Overdue[0].Count == 410, "Overdue periods should be one summarized row per plan.");

        // P2 · Weekly renewals with cancel-before 1 day: 4 renewals and 5 cancel deadlines, matching Calendar; no money on deadlines.
        var weekly = QaPlan(day, 2); weekly.Repeat = RepeatUnit.Weekly; weekly.CancelBeforeDays = 1;
        var upcoming = SubscriptionLedger.Build([weekly], now).Upcoming;
        var cancels = upcoming.Where(e => e.Kind == SubscriptionEntryKind.CancelBy).Select(e => e.At.Date).ToList();
        var calendarCancels = ReminderSchedule.InRange(weekly, day, day.AddDays(30)).Where(e => e.IsCancellation).Select(e => e.At.Date).ToList();
        Check(upcoming.Count(e => e.Kind == SubscriptionEntryKind.Renew) == 4 && cancels.SequenceEqual(calendarCancels) &&
              cancels.SequenceEqual([new DateTime(2026, 12, 16), new DateTime(2026, 12, 23), new DateTime(2026, 12, 30), new DateTime(2027, 1, 6), new DateTime(2027, 1, 13)]) &&
              upcoming.Where(e => e.Kind == SubscriptionEntryKind.CancelBy).All(e => e.Amount == null),
            $"Weekly cancel deadlines mismatch: [{string.Join(", ", cancels.Select(c => c.ToString("dd MMM")))}] vs calendar [{string.Join(", ", calendarCancels.Select(c => c.ToString("dd MMM")))}].");
        Check(SubscriptionLedger.Build([weekly], now).Totals.Single().DueSoon == 400m, "Cancel deadlines added money.");

        // A one-time charge with no price is flagged too.
        var once = QaPlan(day, 1); once.Repeat = RepeatUnit.None; once.Amount = null;
        Check(SubscriptionLedger.Build([once], now).MissingAmount.Single() == once, "One-time charge without a price was not flagged.");

        // An extreme amount never crashes the dashboard.
        var huge = QaPlan(day, 3); huge.Amount = decimal.MaxValue;
        var safe = SubscriptionLedger.Build([huge], now);
        Check(safe.Count == 1, "Huge amount broke the dashboard.");
        huge.Repeat = RepeatUnit.Daily;
        var valid = QaPlan(day, 1);
        var mixed = SubscriptionLedger.Build([huge, valid], now);
        Check(mixed.MissingAmount.Single() == huge && mixed.Totals.Single().DueSoon == 100m &&
              SubscriptionLedger.TopShares([huge, valid], "USD", now).Single().Monthly == 100m &&
              huge.Amount == decimal.MaxValue, "Unrepresentable legacy price broke the chart or changed valid totals.");
        SubscriptionLedger.MarkPaid(valid, now, decimal.MaxValue, "USD");
        Check(valid.History.Count == 0 && valid.OccurrenceIndex == 0, "An excessive payment advanced its period.");

        Console.WriteLine("Phase 7 QA regressions: expired and confirmed cancellation, scheduled stop, billing paused on the deadline, owed period, pause billing, D3, new billing, 410 daily periods, weekly cancel deadlines, one-time missing price and overflow passed.");
    }
}
