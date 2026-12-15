using System.Text.Json.Serialization;

namespace Dayframe;

public readonly record struct HabitProgress([property: JsonRequired] int Count, int Target);

public sealed class HabitHistory
{
    // Days before Start are isolated observations, not evidence of continuous tracking.
    public required DateOnly Start { get; init; }
    [JsonRequired] // A missing collection is damaged history. An empty collection is a valid first day.
    public Dictionary<DateOnly, HabitProgress> Days { get; init; } = [];
}

public enum HabitState { Done, Partial, Missed, NotYet, NotTracked, Future }
public readonly record struct HabitDay(HabitState State, int Count, int Target);
public readonly record struct HabitMonth(int Done, int Total)
{
    public int Percent => Total == 0 ? 0 : (int)Math.Round(100m * Done / Total, MidpointRounding.AwayFromZero);
}

public static class HabitTracker
{
    // Keep object identity for bindings, open editors and drag handles. History changes are copy-on-write.
    public static bool TryChange(List<ChecklistTask> tasks, DateTime now, Action edit, Func<bool> save)
    {
        var before = tasks.Select(t => (Task: t, t.Title, t.Count, t.Target, t.ProgressDate, t.Habit, t.Schedule)).ToArray();
        bool committed = false;
        try
        {
            foreach (var task in tasks) RollTo(task, now);
            edit();
            committed = save();
            return committed;
        }
        finally
        {
            if (!committed)
            {
                tasks.Clear();
                foreach (var row in before)
                {
                    var t = row.Task;
                    (t.Title, t.Count, t.Target, t.ProgressDate, t.Habit, t.Schedule) =
                        (row.Title, row.Count, row.Target, row.ProgressDate, row.Habit, row.Schedule);
                    tasks.Add(t);
                }
            }
        }
    }

    public static void RollTo(ChecklistTask task, DateTime localTime)
    {
        var today = DateOnly.FromDateTime(localTime);
        var previous = DateOnly.FromDateTime(task.ProgressDate);
        var history = task.Habit;
        if (history == null)
        {
            history = new HabitHistory { Start = today };
            task.Habit = history;
            if (previous == default || previous > today)
            {
                task.Count = 0;
                previous = today;
            }
        }
        if (previous != today)
        {
            // Copy only on a date change. A failed write can put the original history back intact.
            var days = new Dictionary<DateOnly, HabitProgress>(history.Days);
            if (previous != default) days[previous] = new(task.Count, task.Target);
            task.Habit = new HabitHistory { Start = history.Start, Days = days };
            if (days.Remove(today, out var saved))
                (task.Count, task.Target) = saved;
            else
            {
                task.Count = 0;
                task.Target = TargetOn(task.Habit, today, task.Target);
            }
        }
        task.ProgressDate = localTime.Date;
    }

    private static int TargetOn(HabitHistory history, DateOnly day, int fallback)
    {
        // An unobserved day retains the last goal in force, not a later edit.
        DateOnly latest = default;
        foreach (var (date, value) in history.Days)
            if (date >= history.Start && date > latest && date < day)
                (latest, fallback) = (date, value.Target);
        return fallback;
    }

    public static DateOnly FirstDay(ChecklistTask task)
    {
        var first = DateOnly.FromDateTime(task.ProgressDate);
        if (task.Habit is not { } history) return first;
        if (history.Start < first) first = history.Start;
        foreach (var day in history.Days.Keys)
            if (day < first) first = day;
        return first;
    }

    public static HabitDay GetDay(ChecklistTask task, DateOnly day, DateOnly today)
    {
        if (day > today) return new(HabitState.Future, 0, 0);
        HabitProgress value;
        if (DateOnly.FromDateTime(task.ProgressDate) == day) value = new(task.Count, task.Target);
        else if (task.Habit is not { } history) return new(HabitState.NotTracked, 0, 0);
        else if (!history.Days.TryGetValue(day, out value))
        {
            if (day < history.Start) return new(HabitState.NotTracked, 0, 0);
            value = new(0, TargetOn(history, day, task.Target));
        }
        var state = value.Count >= value.Target ? HabitState.Done : value.Count > 0 ? HabitState.Partial
            : day == today ? HabitState.NotYet : HabitState.Missed;
        return new(state, value.Count, value.Target);
    }

    public static HabitMonth Month(ChecklistTask task, DateOnly month, DateOnly today)
    {
        int done = 0, total = 0;
        int last = DateTime.DaysInMonth(month.Year, month.Month);
        for (int i = 1; i <= last; ++i)
        {
            var day = new DateOnly(month.Year, month.Month, i);
            if (day > today) break;
            var state = GetDay(task, day, today).State;
            if (state != HabitState.NotTracked) total++;
            if (state == HabitState.Done) done++;
        }
        return new(done, total);
    }

    public static (int Current, int Best) Streaks(ChecklistTask task, DateOnly today)
    {
        int last = -2, current = 0, best = 0;
        var live = DateOnly.FromDateTime(task.ProgressDate);
        // Only completed dates can extend a run. Gaps (including days offline) cost no storage.
        var completed = task.Habit?.Days.Where(p => p.Key != live && p.Key <= today && p.Value.Count >= p.Value.Target)
            .Select(p => p.Key) ?? [];
        if (live <= today && task.Complete) completed = completed.Append(live);
        foreach (var day in completed.Order())
        {
            current = day.DayNumber == last + 1 ? current + 1 : 1;
            best = Math.Max(best, current);
            last = day.DayNumber;
        }
        return (last >= today.DayNumber - 1 ? current : 0, best);
    }

    // Both lists have been rolled to the same day. Even a missing local row in the tracked
    // interval means zero, so the backup may only fill dates outside that interval.
    public static void Merge(List<ChecklistTask> local, IEnumerable<ChecklistTask> imported)
    {
        var byId = local.ToDictionary(t => t.Id);
        foreach (var incoming in imported)
        {
            if (!byId.TryGetValue(incoming.Id, out var task))
            {
                local.Add(incoming);
                byId.Add(incoming.Id, incoming);
                continue;
            }
            var current = task.Habit!;
            var backup = incoming.Habit!;
            var days = new Dictionary<DateOnly, HabitProgress>(current.Days);
            var today = DateOnly.FromDateTime(task.ProgressDate);
            var through = days.Keys.Append(today).Max();
            foreach (var (day, progress) in backup.Days)
                if (day != today && (day < current.Start || day > through)) days.TryAdd(day, progress);
            task.Habit = new HabitHistory { Start = current.Start < backup.Start ? current.Start : backup.Start, Days = days };
        }
    }
}
