using System.Globalization;
using System.Text.Json.Serialization;

namespace Dayframe;

public enum DeadlineKind { Due, CancelBy, CancelBefore, Mileage, Snooze }
public enum AlertState { Sent, Covered }

/// <summary>One handled alert moment. The key identifies the reminder deadline, the period it
/// belongs to and the offset, so renames or price edits never reset it.</summary>
public sealed class AlertCheckpoint
{
    public DeadlineKind Deadline { get; set; }
    public DateTime DeadlineAt { get; set; }
    public int? Period { get; set; }
    /// <summary>Days before the deadline; 0 = at the deadline; negative = overdue day.</summary>
    public int Offset { get; set; }
    public AlertState State { get; set; }
    /// <summary>When Dayframe handed the alert to Windows (or covered it).</summary>
    public DateTime At { get; set; }
    public DateTime? ShownAt { get; set; }
    public DateTime? SeenAt { get; set; }
    [JsonIgnore] public string Key => AlertPlan.Key(Deadline, DeadlineAt, Period, Offset);
}

public sealed class AlertPreset
{
    public ReminderKind Kind { get; set; }
    public List<int> Days { get; set; } = [.. AlertPlan.DefaultDays];
    public bool OnDue { get; set; } = true;
    public string Time { get; set; } = AlertPlan.DefaultTimeText;
    public bool RepeatOverdue { get; set; } = true;
}

public sealed record AlertDeadline(DeadlineKind Kind, DateTime At, int? Period);
public sealed record AlertMoment(AlertDeadline Deadline, int Offset, DateTime At)
{
    public string Key => AlertPlan.Key(Deadline.Kind, Deadline.At, Deadline.Period, Offset);
}
public sealed record ReminderAlert(ReminderItem Item, string Message, IReadOnlyList<AlertMoment> Moments);

/// <summary>Pure alert schedule shared by delivery, previews, cards, Today and Calendar.
/// Nothing here mutates a reminder; only <see cref="AlertDispatcher"/> records checkpoints.</summary>
public static class AlertPlan
{
    public static readonly int[] DefaultDays = [7, 3, 1];
    public const string DefaultTimeText = "09:00";
    public const int MaxCheckpoints = 64;

    // Keyed by deadline date, so moving only the deadline's time never replays a sent moment.
    // A snooze can end several times a day, so it keeps its exact time.
    public static string Key(DeadlineKind kind, DateTime at, int? period, int offset) =>
        kind == DeadlineKind.Snooze ? $"{kind}|{at:yyyy-MM-ddTHH:mm:ss}|{period}|{offset}" : $"{kind}|{at:yyyy-MM-dd}|{period}|{offset}";

    public static bool IsSmart(ReminderItem item) => item.AlertDays != null;

    public static TimeOnly AlertTimeOf(ReminderItem item) =>
        TryParseTime(item.AlertTime, out var time) ? time : new TimeOnly(9, 0);

    public static bool TryParseTime(string? text, out TimeOnly time) =>
        TimeOnly.TryParseExact((text ?? "").Trim(), ["HH:mm", "H:mm"], CultureInfo.InvariantCulture, DateTimeStyles.None, out time);

    public static List<int> CleanDays(IEnumerable<int>? days) =>
        (days ?? []).Where(d => d is >= 1 and <= 365).Distinct().OrderByDescending(d => d).ToList();

    public static AlertPreset PresetFor(IEnumerable<AlertPreset>? presets, ReminderKind kind) =>
        presets?.FirstOrDefault(p => p.Kind == kind) is { } saved
            ? new AlertPreset { Kind = kind, Days = CleanDays(saved.Days), OnDue = saved.OnDue, Time = TryParseTime(saved.Time, out var t) ? t.ToString("HH:mm", CultureInfo.InvariantCulture) : DefaultTimeText, RepeatOverdue = saved.RepeatOverdue }
            : new AlertPreset { Kind = kind };

    public static void Apply(ReminderItem item, AlertPreset preset)
    {
        item.AlertDays = CleanDays(preset.Days);
        item.AlertOnDue = preset.OnDue;
        item.AlertTime = TryParseTime(preset.Time, out var t) ? t.ToString("HH:mm", CultureInfo.InvariantCulture) : DefaultTimeText;
        item.RepeatOverdue = preset.RepeatOverdue;
    }

    public static string Summary(ReminderItem item)
    {
        if (!IsSmart(item)) return $"Classic · daily from {item.LeadDays} day{(item.LeadDays == 1 ? "" : "s")} before, at due time";
        var parts = item.AlertDays!.Select(d => $"{d}d").ToList();
        if (item.AlertOnDue) parts.Add("Due");
        return parts.Count == 0 ? "No alerts" : string.Join(" · ", parts);
    }

    /// <summary>Largest advance window in days, used by Calendar colours.</summary>
    public static int LeadWindowDays(ReminderItem item) =>
        !IsSmart(item) ? item.LeadDays : item.AlertDays!.Count > 0 ? item.AlertDays.Max() : 0;

    /// <summary>When a deadline starts needing attention. Classic keeps the Phase 6 rule.</summary>
    public static DateTime AttentionStart(ReminderItem item, DateTime deadline)
    {
        if (!IsSmart(item)) return SafeAddDays(deadline, -item.LeadDays);
        if (item.AlertDays!.Count == 0) return deadline;
        var first = SafeAddDays(deadline.Date, -item.AlertDays.Max()) + AlertTimeOf(item).ToTimeSpan();
        return first < deadline ? first : deadline;
    }

    public static bool BillingStopped(ReminderItem item, DateTime at) =>
        item.Kind == ReminderKind.Subscription && item.BillingStatus is BillingStatus.Cancelled or BillingStatus.Paused &&
        (item.BillingStatusFrom is not { } from || at >= from.Date);

    /// <summary>Deadlines of the current period that can still alert.</summary>
    public static List<AlertDeadline> Deadlines(ReminderItem item, DateTime now)
    {
        var list = new List<AlertDeadline>();
        if (!item.Enabled || item.Completed) return list;
        if (item.MileageDue) list.Add(new(DeadlineKind.Mileage, DateTime.MinValue, item.NextServiceKm));
        var due = item.DueAt;
        if (due != DateTime.MaxValue && !BillingStopped(item, due)) list.Add(new(DeadlineKind.Due, due, item.OccurrenceIndex));
        // A cancellation deadline stays actionable until the end of its local day.
        if (item.FixedCancelAt is { } fixedAt)
        {
            if (now < fixedAt.Date.AddDays(1) && !BillingStopped(item, fixedAt.AddDays(-1))) list.Add(new(DeadlineKind.CancelBy, fixedAt, null));
        }
        else if (item.CancelBeforeDays is { } days && due != DateTime.MaxValue)
        {
            var cancel = due.AddDays(-days);
            if (now < cancel.Date.AddDays(1) && !BillingStopped(item, cancel)) list.Add(new(DeadlineKind.CancelBefore, cancel, item.OccurrenceIndex));
        }
        return list;
    }

    /// <summary>Advance and due moments of a deadline, in time order.</summary>
    public static IEnumerable<AlertMoment> Moments(ReminderItem item, AlertDeadline deadline)
    {
        if (deadline.Kind == DeadlineKind.Mileage) yield break;
        var time = AlertTimeOf(item).ToTimeSpan();
        foreach (var days in CleanDays(item.AlertDays))
        {
            var at = SafeAddDays(deadline.At.Date, -days) + time;
            if (at < deadline.At) yield return new(deadline, days, at);
        }
        if (item.AlertOnDue) yield return new(deadline, 0, deadline.At);
    }

    /// <summary>The newest moment that is due at <paramref name="now"/>; earlier ones are covered by it.</summary>
    public static AlertMoment? LatestEligible(ReminderItem item, AlertDeadline deadline, DateTime now)
    {
        if (deadline.Kind == DeadlineKind.Mileage)
            return new(deadline with { At = item.RepeatOverdue ? now.Date : DateTime.MinValue }, 0, now);
        AlertMoment? latest = null;
        foreach (var moment in Moments(item, deadline))
            if (moment.At <= now) latest = moment;
        if (deadline.Kind == DeadlineKind.Due && item.RepeatOverdue && now.Date > deadline.At.Date)
        {
            var time = AlertTimeOf(item).ToTimeSpan();
            var day = (now.Date - deadline.At.Date).Days;
            if (deadline.At.Date.AddDays(day) + time > now) day--;
            if (day >= 1) latest = new(deadline, -day, deadline.At.Date.AddDays(day) + time);
        }
        return latest;
    }

    public static bool IsLogged(ReminderItem item, string key) => item.AlertLog.Any(c => c.Key == key);

    /// <summary>Alert moments that delivery would send now. Read-only.</summary>
    public static List<AlertMoment> Pending(ReminderItem item, DateTime now)
    {
        var pending = new List<AlertMoment>();
        if (!IsSmart(item) || item.SnoozeUntil > now) return pending;
        foreach (var deadline in Deadlines(item, now))
            if (LatestEligible(item, deadline, now) is { } moment && !IsLogged(item, moment.Key))
                pending.Add(moment);
        // A snooze postpones the current alert; when it ends, one alert covers whatever came due meanwhile.
        if (item.SnoozeUntil is { } until && until <= now)
        {
            var snooze = new AlertMoment(new(DeadlineKind.Snooze, until, null), 0, until);
            if (!IsLogged(item, snooze.Key) && (pending.Count > 0 || ReminderSchedule.NeedsAttention(item, now)))
                pending.Add(snooze);
        }
        return pending.OrderBy(m => m.Deadline.Kind == DeadlineKind.Snooze).ThenBy(m => m.Deadline.At).ToList();
    }

    /// <summary>Upcoming moments after <paramref name="now"/>, across the next periods, for previews and cards.</summary>
    public static List<AlertMoment> Upcoming(ReminderItem item, DateTime now, int count)
    {
        var result = new List<AlertMoment>();
        if (!IsSmart(item) || !item.Enabled || item.Completed) return result;
        var probe = item.Copy();
        probe.AlertLog = [];
        for (var period = 0; period < 4 && result.Count < count + 1; period++)
        {
            foreach (var deadline in Deadlines(probe, now).Where(d => d.Kind != DeadlineKind.Mileage))
            {
                result.AddRange(Moments(probe, deadline).Where(m => m.At > now && (item.SnoozeUntil is not { } s || m.At >= s)));
                if (deadline.Kind == DeadlineKind.Due && probe.RepeatOverdue && deadline.At <= now)
                {
                    var next = now.Date.AddDays(now.Date == deadline.At.Date ? 1 : 0) + AlertTimeOf(probe).ToTimeSpan();
                    if (next <= now) next = next.AddDays(1);
                    result.Add(new(deadline, -(next.Date - deadline.At.Date).Days, next));
                }
            }
            if (probe.Repeat == RepeatUnit.None || probe.DueAt <= now) break;
            probe.OccurrenceIndex++;
        }
        return result.DistinctBy(m => m.Key).OrderBy(m => m.At).Take(count).ToList();
    }

    public static string Describe(ReminderItem item, AlertMoment moment, DateTime now)
    {
        var at = moment.Deadline.At;
        var renewal = item.Kind == ReminderKind.Subscription;
        string When(int days) => days == 0 ? $"today {at:HH:mm}" : days == 1 ? "tomorrow" : $"in {days} days";
        return moment.Deadline.Kind switch
        {
            DeadlineKind.Mileage => "Service mileage reached",
            DeadlineKind.Snooze => ReminderSchedule.Status(item, now),
            DeadlineKind.CancelBy or DeadlineKind.CancelBefore => moment.Offset == 0
                ? $"Cancel by {at:dd MMM HH:mm} — deadline now"
                : $"Cancel by {at:ddd dd MMM} ({When((at.Date - now.Date).Days)})",
            _ when moment.Offset < 0 => $"Overdue since {at:dd MMM}",
            _ when moment.Offset == 0 => renewal ? $"Renews now ({at:HH:mm})" : $"Due now ({at:HH:mm})",
            _ => (renewal ? "Renews " : "Due ") + When((at.Date - now.Date).Days) + $" · {at:ddd dd MMM HH:mm}"
        };
    }

    public static DateTime SafeAddDays(DateTime value, int days)
    {
        try { return value.AddDays(days); }
        catch (ArgumentOutOfRangeException) { return days < 0 ? DateTime.MinValue : DateTime.MaxValue; }
    }
}

/// <summary>The only place that records alert checkpoints. Called from the reminder tick and wake.</summary>
public static class AlertDispatcher
{
    public static List<ReminderAlert> Take(IEnumerable<ReminderItem> items, DateTime now)
    {
        var alerts = new List<ReminderAlert>();
        var list = items.ToList();
        foreach (var classic in ReminderSchedule.TakeNotifications(list.Where(i => !AlertPlan.IsSmart(i)), now))
            alerts.Add(new(classic, ReminderSchedule.Status(classic, now), []));
        foreach (var item in list.Where(i => i.Notify && AlertPlan.IsSmart(i)))
        {
            var pending = AlertPlan.Pending(item, now);
            if (pending.Count > 0)
            {
                foreach (var moment in pending) Record(item, moment, AlertState.Sent, now);
                // Older unhandled moments of the same deadlines are covered, never sent late.
                foreach (var deadline in AlertPlan.Deadlines(item, now))
                    foreach (var older in AlertPlan.Moments(item, deadline).Where(m => m.At <= now && !AlertPlan.IsLogged(item, m.Key)))
                        Record(item, older, AlertState.Covered, now);
                var parts = pending.Where(m => m.Deadline.Kind != DeadlineKind.Snooze).Select(m => AlertPlan.Describe(item, m, now)).ToList();
                if (parts.Count == 0) parts.Add(AlertPlan.Describe(item, pending[0], now));
                alerts.Add(new(item, string.Join(" · ", parts), pending));
            }
            Prune(item, now);
        }
        return alerts;
    }

    /// <summary>Marks what is currently due as handled without alerting, e.g. after resuming or switching modes.</summary>
    public static void CoverCurrent(ReminderItem item, DateTime now)
    {
        if (!AlertPlan.IsSmart(item)) return;
        foreach (var deadline in AlertPlan.Deadlines(item, now))
        {
            foreach (var moment in AlertPlan.Moments(item, deadline).Where(m => m.At <= now && !AlertPlan.IsLogged(item, m.Key)))
                Record(item, moment, AlertState.Covered, now);
            if (AlertPlan.LatestEligible(item, deadline, now) is { } latest && !AlertPlan.IsLogged(item, latest.Key))
                Record(item, latest, AlertState.Covered, now);
        }
        Prune(item, now);
    }

    public static void MarkShown(IEnumerable<ReminderAlert> alerts, DateTime at, bool seen)
    {
        foreach (var alert in alerts)
            foreach (var moment in alert.Moments)
                if (alert.Item.AlertLog.FirstOrDefault(c => c.Key == moment.Key) is { } checkpoint)
                {
                    checkpoint.ShownAt ??= at;
                    if (seen) checkpoint.SeenAt ??= at;
                }
    }

    private static void Record(ReminderItem item, AlertMoment moment, AlertState state, DateTime now) =>
        item.AlertLog.Add(new AlertCheckpoint
        {
            Deadline = moment.Deadline.Kind, DeadlineAt = moment.Deadline.At, Period = moment.Deadline.Period,
            Offset = moment.Offset, State = state, At = now
        });

    /// <summary>Drops checkpoints of deadlines that no longer apply, keeping a bounded recent history.</summary>
    public static void Prune(ReminderItem item, DateTime now)
    {
        var live = AlertPlan.Deadlines(item, now).Select(d => (d.Kind, d.At.Date)).ToHashSet();
        item.AlertLog = item.AlertLog
            .Where(c => live.Contains((c.Deadline, c.DeadlineAt.Date)) || (c.Deadline == DeadlineKind.Snooze && c.DeadlineAt == item.SnoozeUntil)
                || c.Deadline == DeadlineKind.Mileage || c.At >= now.AddDays(-45))
            .OrderByDescending(c => c.At).Take(AlertPlan.MaxCheckpoints).OrderBy(c => c.At).ToList();
    }
}
