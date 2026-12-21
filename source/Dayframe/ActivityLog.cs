namespace Dayframe;

// Local wall-clock minutes, like the four-day planner. The end is exclusive.
public sealed record ActivityEntry(string Id, string Name, DateTime Start, DateTime End, string? Feeling = null)
{
    public bool Intersects(DateTime start, DateTime end) => Start < end && End > start;
    public int MinutesIn(DateTime start, DateTime end) =>
        !Intersects(start, end) ? 0 : (int)(((End < end ? End : end) - (Start > start ? Start : start)).TotalMinutes);

    public bool Valid() => !string.IsNullOrWhiteSpace(Id) && !string.IsNullOrWhiteSpace(Name) &&
        Start.Year >= 1900 && End.Year <= 9998 && End > Start &&
        Start.Ticks % TimeSpan.TicksPerMinute == 0 && End.Ticks % TimeSpan.TicksPerMinute == 0 &&
        Feeling is null or "Good" or "Neutral" or "Bad";
}

internal sealed record ActivityTotal(string Name, long Minutes, ActivityEntry[] Entries);

internal static class ActivityLog
{
    public static string Duration(long minutes) => minutes < 60 ? $"{minutes} min" :
        minutes % 60 == 0 ? $"{minutes / 60}h" : $"{minutes / 60}h {minutes % 60}m";

    public static DateTime MonthStart(DateTime value) => new(value.Year, value.Month, 1);

    public static ActivityTotal[] Month(IEnumerable<ActivityEntry> items, DateTime date)
    {
        var start = MonthStart(date);
        var end = start.AddMonths(1);
        return items.Where(x => x.Intersects(start, end)).OrderByDescending(x => x.Start)
            .GroupBy(x => x.Name.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(g => new ActivityTotal(g.Key, g.Sum(x => (long)x.MinutesIn(start, end)), g.ToArray()))
            .OrderByDescending(g => g.Minutes).ThenBy(g => g.Name, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public static string? Change(AppState state, ActivityEntry? original, ActivityEntry? updated, Func<bool> save)
    {
        var next = state.Activities.ToList();
        int index = original == null ? next.Count : next.IndexOf(original);
        if (index < 0) return "This activity changed. Open it again.";
        if (original != null) next.RemoveAt(index);
        if (updated != null)
        {
            if (!updated.Valid()) return "Enter an activity and a valid time range.";
            if (next.Any(x => x.Id == updated.Id || (x.Start == updated.Start && x.End == updated.End &&
                    string.Equals(x.Name.Trim(), updated.Name.Trim(), StringComparison.OrdinalIgnoreCase))))
                return "This activity is already logged for that time.";
            next.Insert(index, updated);
        }
        return TryReplace(state, next, save) ? null : "Could not save. Try again.";
    }

    // Keep the previous collection intact until the existing atomic library write succeeds.
    public static bool TryReplace(AppState state, List<ActivityEntry> next, Func<bool> save)
    {
        var previous = state.Activities;
        var saved = false;
        try
        {
            state.Activities = next;
            saved = save();
            return saved;
        }
        finally { if (!saved) state.Activities = previous; }
    }

    public static List<ActivityEntry> Merge(AppState current, AppState backup) =>
        current.Activities.Concat(backup.Activities).DistinctBy(x => x.Id).ToList();
}
