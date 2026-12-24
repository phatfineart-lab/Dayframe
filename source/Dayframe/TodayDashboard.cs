using System.Globalization;
using System.Windows;

namespace Dayframe;

public enum TodayTaskState { Overdue, InProgress, Upcoming }

public sealed record TodayTaskEntry(
    string TaskId,
    ChecklistTask Task,
    TodayTaskState State,
    bool IsScheduledToday,
    string TimeBadge,
    string DetailTooltip);

public sealed record TodayDailyEntry(
    string TaskId,
    ChecklistTask Task,
    string Title,
    int Count,
    int Target,
    bool Complete)
{
    public bool CanIncrement => !Complete;
    public Visibility IncrementVisibility => Target > 1 ? Visibility.Visible : Visibility.Collapsed;
    public string ProgressLabel => $"{Count}/{Target}";
}

public sealed record TodayReminderEntry(
    string ReminderId,
    ReminderItem Item,
    DateTime SortAt,
    int UrgencyBucket,
    bool IsCancellation,
    bool IsOverdue,
    bool IsMileageDue,
    string SecondaryLine,
    string BadgeText,
    string DetailTooltip);

public sealed record TodaySnapshot(
    DateTime Now,
    string Greeting,
    string DateLabel,
    int CompletedCount,
    int TotalCount,
    int Percent,
    int ScheduledTodayTaskCount,
    int CompletedTodayTaskCount,
    int DailyCompletedCount,
    int DailyTotalCount,
    int UnscheduledTaskCount,
    IReadOnlyList<TodayTaskEntry> UpNextTasks,
    IReadOnlyList<TodayDailyEntry> DailyItems,
    IReadOnlyList<TodayReminderEntry> Reminders)
{
    public bool HasPlan => TotalCount > 0;
    public string ProgressSummary => HasPlan ? $"{CompletedCount}/{TotalCount} · {Percent}%" : "Nothing planned yet";
}

/// <summary>Pure, read-only aggregator for the Today dashboard. Never mutates tasks, reminders,
/// notification checkpoints, snooze state, or occurrence indexes.</summary>
public static class TodayBuilder
{
    public static readonly string[] MainTabs =
        ["Today", "Image", "Music", "Focus", "Reminder", "Calendar", "LocalCalendar", "Daily", "Tasks", "Settings"];

    public static bool IsValidMainTab(string? tab) =>
        tab != null && Array.IndexOf(MainTabs, tab) >= 0;

    public static string? NormalizeStartPage(string? page) =>
        string.IsNullOrWhiteSpace(page) || string.Equals(page, "LastUsed", StringComparison.OrdinalIgnoreCase)
            ? null
            : MainTabs.FirstOrDefault(t => string.Equals(t, page, StringComparison.OrdinalIgnoreCase));

    public static string ResolveInitialTab(AppState state)
    {
        if (NormalizeStartPage(state.StartPage) is { } explicitTab) return explicitTab;
        if (IsValidMainTab(state.SelectedTab)) return state.SelectedTab;
        return "Image";
    }

    /// <summary>Half-open [Start, End) intersection with a local calendar day.
    /// A task ending at 00:00 on <paramref name="day"/> does not belong to <paramref name="day"/>.</summary>
    public static bool IntersectsDay(TaskTimeRange range, DateTime day)
    {
        var dayStart = day.Date;
        var dayEnd = dayStart.AddDays(1);
        return range.Start < dayEnd && range.End > dayStart;
    }

    public static TodaySnapshot Build(AppState state, DateTime now)
    {
        var today = now.Date;
        var tomorrow = today.AddDays(1);
        var greeting = now.Hour switch
        {
            < 12 => "Good morning",
            < 18 => "Good afternoon",
            _ => "Good evening"
        };
        var dateLabel = now.ToString("ddd, dd MMM", CultureInfo.CurrentCulture);

        // 1. Tasks scheduled for today (progress denominator) and Up next list.
        var scheduledToday = 0;
        var completedTodayTasks = 0;
        var unscheduled = 0;
        var upNextCandidates = new List<(TodayTaskEntry Entry, int SourceIndex)>();

        for (var i = 0; i < state.OneTimeTasks.Count; i++)
        {
            var task = state.OneTimeTasks[i];
            if (task is null || task.IsArchived(now)) continue;
            var range = task.Schedule is { } r && r.End > r.Start ? r : null;

            if (range == null)
            {
                if (!task.Complete) unscheduled++;
                continue;
            }

            var isToday = IntersectsDay(range, today);
            if (isToday)
            {
                scheduledToday++;
                if (task.Complete) completedTodayTasks++;
            }

            if (task.Complete) continue;

            // Classify incomplete scheduled tasks:
            // - Overdue: ended at or before now (includes prior days and ended earlier today)
            // - InProgress: active right now (includes all-day today and overnight crossing now)
            // - Upcoming: starts later today (< tomorrow)
            TodayTaskState? taskState = range.End <= now
                ? TodayTaskState.Overdue
                : range.Start <= now && range.End > now
                    ? TodayTaskState.InProgress
                    : range.Start > now && range.Start < tomorrow
                        ? TodayTaskState.Upcoming
                        : null;

            if (taskState is not { } kind) continue;

            var badge = FormatTaskBadge(range, kind, today);
            var tip = $"{task.Title}\n{range.Label}" +
                      (kind == TodayTaskState.Overdue ? "\nOverdue" : kind == TodayTaskState.InProgress ? "\nIn progress" : "") +
                      (task.Priority != TaskPriority.None ? $"\n{task.PriorityLabel}" : "");
            upNextCandidates.Add((new TodayTaskEntry(task.Id, task, kind, isToday, badge, tip), i));
        }

        var upNext = upNextCandidates
            .OrderBy(x => x.Entry.State)
            .ThenBy(x => x.Entry.Task.Schedule!.Start)
            .ThenBy(x => x.Entry.Task.Schedule!.End)
            .ThenByDescending(x => x.Entry.Task.Priority)
            .ThenBy(x => x.SourceIndex)
            .ThenBy(x => x.Entry.TaskId, StringComparer.Ordinal)
            .Select(x => x.Entry)
            .ToList();

        // 2. Daily tasks (pure local-day count without mutating AppState).
        var dailyItems = new List<TodayDailyEntry>(state.DailyTasks.Count);
        var dailyDone = 0;
        foreach (var task in state.DailyTasks)
        {
            if (task is null) continue;
            var target = Math.Clamp(task.Target, 1, 999);
            var count = task.ProgressDate.Date == today ? Math.Clamp(task.Count, 0, target) : 0;
            var complete = count >= target;
            if (complete) dailyDone++;
            dailyItems.Add(new TodayDailyEntry(task.Id, task, task.Title, count, target, complete));
        }

        // 3. Today's progress: only today's scheduled tasks + Daily items.
        var total = scheduledToday + dailyItems.Count;
        var completed = completedTodayTasks + dailyDone;
        var percent = total == 0 ? 0 : (int)Math.Round(completed * 100.0 / total, MidpointRounding.AwayFromZero);

        // 4. Upcoming reminders: NeedsAttention + occurrences/cancellations in [today, today + 7).
        var reminders = BuildReminders(state.Reminders, now);

        return new TodaySnapshot(
            now, greeting, dateLabel,
            completed, total, percent,
            scheduledToday, completedTodayTasks,
            dailyDone, dailyItems.Count,
            unscheduled, upNext, dailyItems, reminders);
    }

    private static string FormatTaskBadge(TaskTimeRange range, TodayTaskState state, DateTime today)
    {
        if (state == TodayTaskState.Overdue)
        {
            if (range.End.Date == today && !range.AllDay) return $"Overdue · {range.End:HH:mm}";
            var lastDay = range.AllDay ? range.End.AddTicks(-1).Date : range.End.Date;
            return lastDay == today.AddDays(-1) ? "Overdue · Yesterday" : $"Overdue · {lastDay:dd MMM}";
        }
        if (range.AllDay) return "All day";
        if (state == TodayTaskState.InProgress)
        {
            if (range.End.Date > today) return $"Now → {range.End:HH:mm}";
            return $"Now · {range.Start:HH:mm}–{range.End:HH:mm}";
        }
        if (range.End.Date > today) return $"{range.Start:HH:mm}–{range.End:HH:mm} (+1d)";
        return $"{range.Start:HH:mm}–{range.End:HH:mm}";
    }

    private static List<TodayReminderEntry> BuildReminders(IEnumerable<ReminderItem> items, DateTime now)
    {
        var today = now.Date;
        var windowEnd = today.AddDays(7); // Today + next 6 days inclusive: [today, today+7)
        var result = new List<TodayReminderEntry>();

        foreach (var item in items)
        {
            if (item is null || !item.Enabled || item.Completed || item.SnoozeUntil > now) continue;
            // Nothing left to act on once billing stops before the current renewal.
            if (ReminderSchedule.RenewalsStopped(item)) continue;

            var attention = ReminderSchedule.NeedsAttention(item, now);
            var inWindow = ReminderSchedule.InRange(item, today, windowEnd)
                .Where(e => !e.IsCompleted)
                .ToList();

            if (!attention && inWindow.Count == 0) continue;

            var dueAt = item.DueAt;
            var cancelAt = ReminderSchedule.ActiveCancelAt(item, now);
            var windowDue = inWindow.Where(e => !e.IsCancellation).OrderBy(e => e.At).FirstOrDefault();
            var windowCancel = inWindow.Where(e => e.IsCancellation).OrderBy(e => e.At).FirstOrDefault();

            var effectiveDue = (attention || (dueAt >= today && dueAt < windowEnd))
                ? dueAt
                : windowDue?.At ?? dueAt;
            DateTime? effectiveCancel = (cancelAt is { } c && (attention || (c >= today && c < windowEnd)))
                ? c
                : windowCancel?.At;

            var dueOverdue = effectiveDue < now;
            var cancelReached = effectiveCancel is { } cNow && cNow <= now;
            var cancelInPlay = effectiveCancel is { } cPlay &&
                (cPlay < windowEnd || cPlay <= now || now >= AlertPlan.AttentionStart(item, cPlay));

            bool showCancelPrimary;
            DateTime sortAt;
            bool isOverdue;
            string badge;
            string secondary;

            if (item.MileageDue)
            {
                showCancelPrimary = false;
                sortAt = effectiveDue;
                isOverdue = true;
                badge = "Mileage";
                secondary = item.NextServiceKm.HasValue
                    ? $"Service due · {item.CurrentKm:N0}/{item.NextServiceKm:N0} km"
                    : "Service mileage reached";
            }
            else if (cancelInPlay && effectiveCancel is { } cancel &&
                     (cancel <= effectiveDue || effectiveDue >= windowEnd || (cancelReached && !dueOverdue)))
            {
                showCancelPrimary = true;
                sortAt = cancel;
                isOverdue = cancelReached || dueOverdue;
                var renewPart = item.Kind == ReminderKind.Subscription
                    ? $" · Renews {effectiveDue:dd MMM}"
                    : "";
                if (cancelReached)
                {
                    badge = "Cancel due";
                    secondary = $"Cancel deadline ({cancel:dd MMM}){renewPart}";
                }
                else if (cancel.Date == today)
                {
                    badge = "Cancel today";
                    secondary = $"Cancel by today {cancel:HH:mm}{renewPart}";
                }
                else
                {
                    badge = "Cancel by";
                    secondary = $"Cancel by {cancel:dd MMM}{renewPart}";
                }
            }
            else
            {
                showCancelPrimary = false;
                sortAt = effectiveDue;
                isOverdue = dueOverdue;
                var isRenewal = item.Kind == ReminderKind.Subscription;
                if (dueOverdue)
                {
                    badge = "Overdue";
                    var futureCancel = effectiveCancel is { } fc && fc > now ? $" · Cancel by {fc:dd MMM}" : "";
                    secondary = isRenewal
                        ? $"Renewal overdue · {effectiveDue:dd MMM}{futureCancel}"
                        : $"Overdue · {effectiveDue:dd MMM, HH:mm}{futureCancel}";
                }
                else if (effectiveDue.Date == today)
                {
                    badge = isRenewal ? "Renews today" : "Today";
                    secondary = isRenewal
                        ? $"Renews today · {effectiveDue:HH:mm}"
                        : $"Today · {effectiveDue:HH:mm}";
                }
                else
                {
                    var days = (effectiveDue.Date - today).Days;
                    badge = isRenewal ? "Renewal" : days == 1 ? "Tomorrow" : $"In {days}d";
                    secondary = isRenewal
                        ? $"Renews {effectiveDue:dd MMM}"
                        : $"{effectiveDue:dd MMM · HH:mm}";
                }
            }

            var bucket = (isOverdue || item.MileageDue) ? 0
                : sortAt.Date == today ? 1
                : attention ? 2
                : 3;

            var tooltip = $"{item.Title}\n{item.KindLabel} · {ReminderSchedule.Status(item, now)}\nDue {effectiveDue:dd MMM yyyy, HH:mm}" +
                          (effectiveCancel is { } tipCancel ? $"\nCancel by {tipCancel:dd MMM yyyy, HH:mm}" : "") +
                          (!string.IsNullOrWhiteSpace(item.AmountLabel) ? $"\n{item.AmountLabel}" : "");

            result.Add(new TodayReminderEntry(
                item.Id, item, sortAt, bucket, showCancelPrimary, isOverdue, item.MileageDue, secondary, badge, tooltip));
        }

        return result
            .OrderBy(r => r.UrgencyBucket)
            .ThenBy(r => r.SortAt)
            .ThenByDescending(r => r.IsCancellation)
            .ThenBy(r => r.Item.Title, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(r => r.ReminderId, StringComparer.Ordinal)
            .ToList();
    }
}
