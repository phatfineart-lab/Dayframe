using System.Globalization;
using System.Text.Json.Serialization;

namespace Dayframe;

public enum ReminderKind { Subscription, OilChange, CreditCard, Invoice, Birthday, Anniversary, Ceremony, Bill, Other }
public enum RepeatUnit { None, Daily, Weekly, Monthly, Yearly }
public enum BillingStatus { Active, Trial, Paused, Cancelled }

public sealed class ReminderRecord
{
    public DateTime DueAt { get; set; }
    public DateTime CompletedAt { get; set; }
    public decimal? Amount { get; set; }
    public string Currency { get; set; } = "VND";
    public int? OdometerKm { get; set; }
}

public sealed class ReminderItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Title { get; set; } = "";
    public ReminderKind Kind { get; set; }
    // Local wall-clock time: reminders follow the user's Windows time zone.
    public DateTime ScheduleStart { get; set; } = DateTime.Today.AddHours(9);
    public int OccurrenceIndex { get; set; }
    public RepeatUnit Repeat { get; set; }
    public int RepeatEvery { get; set; } = 1;
    public int LeadDays { get; set; } = 3;
    public bool Enabled { get; set; } = true;
    public bool Completed { get; set; }
    public bool Notify { get; set; } = true;
    public bool Blink { get; set; } = true;
    public decimal? Amount { get; set; }
    public string Currency { get; set; } = "VND";
    public DateTime? TrackingDate { get; set; }
    public int? CancelBeforeDays { get; set; }
    public DateTime? FixedCancelAt { get; set; }
    public int? CurrentKm { get; set; }
    public int? NextServiceKm { get; set; }
    public int? ServiceIntervalKm { get; set; }
    public string Notes { get; set; } = "";
    public DateTime? SnoozeUntil { get; set; }
    public string LastNotificationKey { get; set; } = "";
    public List<ReminderRecord> History { get; set; } = [];
    /// <summary>Days-before alert moments. Null keeps the Phase 6 "Classic" daily lead window.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<int>? AlertDays { get; set; }
    public bool AlertOnDue { get; set; } = true;
    /// <summary>Local "HH:mm" for advance and overdue alerts; the due alert uses the deadline's own time.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? AlertTime { get; set; }
    public bool RepeatOverdue { get; set; } = true;
    public List<AlertCheckpoint> AlertLog { get; set; } = [];
    /// <summary>Null on Phase 6 data: billing is then inferred, never assumed cancelled.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public BillingStatus? BillingStatus { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public DateTime? BillingStatusFrom { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public DateTime? TrialEndsAt { get; set; }
    [JsonIgnore] public DateTime DueAt => ReminderSchedule.Occurrence(this, OccurrenceIndex);
    [JsonIgnore] public DateTime? CancelAt => FixedCancelAt ?? (CancelBeforeDays is { } days ? DueAt.AddDays(-days) : null);
    [JsonIgnore] public bool MileageDue => Kind == ReminderKind.OilChange && CurrentKm.HasValue && NextServiceKm.HasValue && CurrentKm >= NextServiceKm;
    [JsonIgnore] public string KindLabel => Kind switch
    {
        ReminderKind.OilChange => "Oil change", ReminderKind.CreditCard => "Credit card",
        ReminderKind.Bill => "Bill / waste fee", _ => Kind.ToString()
    };
    [JsonIgnore] public string RepeatLabel => Repeat == RepeatUnit.None ? "One time" : $"Every {RepeatEvery} {Repeat switch { RepeatUnit.Daily => "day", RepeatUnit.Weekly => "week", RepeatUnit.Monthly => "month", _ => "year" }}{(RepeatEvery == 1 ? "" : "s")}";
    [JsonIgnore] public string AmountLabel => Amount is { } amount ? $"{amount.ToString(amount == decimal.Truncate(amount) ? "N0" : "N2", CultureInfo.CurrentCulture)} {Currency}" : "";
    public ReminderItem Copy() => System.Text.Json.JsonSerializer.Deserialize<ReminderItem>(System.Text.Json.JsonSerializer.Serialize(this))!;
}

public sealed record CalendarReminder(ReminderItem Item, DateTime At, string Label, bool IsCancellation = false, bool IsCompleted = false);

public enum RenewalStage { None, Scheduled, Reminder, Approaching, Imminent, Due, Overdue }

public static class ReminderSchedule
{
    public static RenewalStage CalendarRenewalStage(CalendarReminder entry, DateTime today)
    {
        if (entry.Item.Kind != ReminderKind.Subscription || entry.IsCancellation || entry.IsCompleted || !entry.Item.Enabled || entry.Item.Completed)
            return RenewalStage.None;
        var days = (entry.At.Date - today.Date).Days;
        if (days < 0) return RenewalStage.Overdue;
        if (days == 0) return RenewalStage.Due;
        var lead = AlertPlan.LeadWindowDays(entry.Item);
        if (days > lead) return RenewalStage.Scheduled;
        if (days == lead) return RenewalStage.Reminder;
        if (days == 1 || 3 * days <= lead) return RenewalStage.Imminent;
        return 3 * days <= 2 * lead ? RenewalStage.Approaching : RenewalStage.Reminder;
    }

    // Always calculate from the original anchor, so Jan 31 -> Feb 28 -> Mar 31,
    // and Feb 29 birthdays return to Feb 29 in leap years.
    public static DateTime Occurrence(ReminderItem item, int index)
    {
        var count = (long)Math.Max(0, index) * Math.Clamp(item.RepeatEvery, 1, 999);
        try
        {
            return item.Repeat switch
            {
                RepeatUnit.Daily => item.ScheduleStart.AddDays(count),
                RepeatUnit.Weekly => item.ScheduleStart.AddDays(count * 7),
                RepeatUnit.Monthly => item.ScheduleStart.AddMonths(checked((int)count)),
                RepeatUnit.Yearly => item.ScheduleStart.AddYears(checked((int)count)),
                _ => item.ScheduleStart
            };
        }
        catch (ArgumentOutOfRangeException) { return DateTime.MaxValue; }
        catch (OverflowException) { return DateTime.MaxValue; }
    }

    /// <summary>The cancellation deadline that still matters at <paramref name="now"/>. A deadline lasts until the
    /// end of its local day; a plan already marked cancelled has none. Passing a deadline never cancels a plan.</summary>
    public static DateTime? ActiveCancelAt(ReminderItem item, DateTime now)
    {
        if (item.BillingStatus == BillingStatus.Cancelled || item.CancelAt is not { } cancel || now >= cancel.Date.AddDays(1)) return null;
        // Billing paused by the deadline itself, or before the renewal a rolling deadline guards, leaves nothing to cancel.
        if (AlertPlan.BillingStopped(item, cancel) || (item.FixedCancelAt == null && AlertPlan.BillingStopped(item, item.DueAt))) return null;
        return cancel;
    }

    /// <summary>True when the current unpaid renewal falls on or after a scheduled billing stop.</summary>
    public static bool RenewalsStopped(ReminderItem item) => AlertPlan.BillingStopped(item, item.DueAt);

    // Use the unpaid period, not the payment date. Debt from before a stop is still payable.
    public static bool CanComplete(ReminderItem item) => !item.Completed && !RenewalsStopped(item);

    public static bool NeedsAttention(ReminderItem item, DateTime now)
    {
        if (!item.Enabled || item.Completed || item.SnoozeUntil > now) return false;
        if (RenewalsStopped(item)) return false;
        return item.MileageDue || now >= AlertPlan.AttentionStart(item, item.DueAt)
            || (ActiveCancelAt(item, now) is { } cancel && now >= AlertPlan.AttentionStart(item, cancel));
    }

    public static string Status(ReminderItem item, DateTime now)
    {
        if (item.Completed) return "Completed";
        if (!item.Enabled) return "Paused";
        if (item.BillingStatus is BillingStatus.Cancelled or BillingStatus.Paused && RenewalsStopped(item))
        {
            var cancelled = item.BillingStatus == BillingStatus.Cancelled;
            if (item.BillingStatusFrom is { } from && from.Date > now)
                return (cancelled ? "Cancels " : "Billing pauses ") + from.ToString("dd MMM", CultureInfo.CurrentCulture);
            return cancelled ? "Cancelled" : "Billing paused";
        }
        if (item.SnoozeUntil > now) return $"Snoozed until {item.SnoozeUntil:dd MMM, HH:mm}";
        if (item.MileageDue) return "Service mileage reached";
        var activeCancel = ActiveCancelAt(item, now);
        if (activeCancel is { } cancel && now >= AlertPlan.AttentionStart(item, cancel))
        {
            if (now >= cancel && (item.DueAt > now || cancel >= item.DueAt))
                return "Cancellation deadline reached";
            if (cancel > now && (item.DueAt <= now || cancel < item.DueAt))
                return item.DueAt <= now ? $"Overdue · cancel by {cancel:dd MMM}" : $"Cancel by {cancel:dd MMM}";
        }
        if (item.DueAt < now) return "Overdue";
        if (activeCancel <= now) return "Cancellation deadline reached";
        if (item.DueAt.Date == now.Date) return $"Today at {item.DueAt:HH:mm}";
        if (NeedsAttention(item, now)) return "Coming up · reminder active";
        return $"In {(item.DueAt.Date - now.Date).Days} days";
    }

    public static string NotificationKey(ReminderItem item, DateTime now)
    {
        // An overdue renewal can coexist with an upcoming fixed cancellation. Each transition
        // needs its own checkpoint even if another deadline already triggered an alert today.
        var activeCancel = ActiveCancelAt(item, now);
        var phase = item.MileageDue ? "mileage" : now >= item.DueAt ? "due" : activeCancel <= now ? "cancel" : "advance";
        if (phase == "due" && item.FixedCancelAt is { } cancel && activeCancel != null && cancel > item.DueAt && now >= cancel.AddDays(-item.LeadDays))
            phase = now >= cancel ? "due+cancel" : "due+cancel-advance";
        return $"{item.DueAt:O}|{phase}|{now:yyyy-MM-dd}|{item.SnoozeUntil:O}";
    }

    // A single persisted key suppresses duplicate notifications across app restarts.
    // Overdue items repeat at most once per local day; snooze deliberately permits another alert.
    public static List<ReminderItem> TakeNotifications(IEnumerable<ReminderItem> items, DateTime now)
    {
        var result = new List<ReminderItem>();
        foreach (var item in items.Where(i => i.Notify && !AlertPlan.IsSmart(i) && NeedsAttention(i, now)))
        {
            var key = NotificationKey(item, now);
            if (item.LastNotificationKey == key) continue;
            item.LastNotificationKey = key;
            result.Add(item);
        }
        return result;
    }

    /// <summary>Changes only reminders, never billing: an active plan whose billing was never recorded is kept Active.</summary>
    public static void SetEnabled(ReminderItem item, bool enabled, DateTime now)
    {
        if (!enabled && item.Enabled && item.Kind == ReminderKind.Subscription && item.BillingStatus == null)
            item.BillingStatus = BillingStatus.Active;
        item.Enabled = enabled;
        // Resuming never replays alert moments that passed while paused.
        if (enabled) AlertDispatcher.CoverCurrent(item, now);
    }

    public static void Complete(ReminderItem item, DateTime now)
    {
        if (!CanComplete(item)) return;
        if (item.Kind == ReminderKind.Subscription)
        {
            SubscriptionLedger.MarkPaid(item, now, item.Amount, item.Currency);
            return;
        }
        item.History.Add(new ReminderRecord { DueAt = item.DueAt, CompletedAt = now, Amount = item.Amount, Currency = item.Currency, OdometerKm = item.CurrentKm });
        item.SnoozeUntil = null;
        item.LastNotificationKey = "";
        if (item.Repeat == RepeatUnit.None) item.Completed = true;
        else item.OccurrenceIndex++;
    }

    public static IEnumerable<CalendarReminder> InRange(ReminderItem item, DateTime from, DateTime to)
    {
        foreach (var done in item.History.Where(h => h.DueAt >= from && h.DueAt < to))
            yield return new(item, done.DueAt, "Completed · " + item.Title, IsCompleted: true);
        if (!item.Enabled || item.Completed) yield break;
        // A plan marked cancelled has no cancellation deadline left to act on.
        var showCancel = item.BillingStatus != BillingStatus.Cancelled;
        if (showCancel && item.FixedCancelAt is { } fixedDate && fixedDate >= from && fixedDate < to && !AlertPlan.BillingStopped(item, fixedDate))
            yield return new(item, fixedDate, "Cancel by · " + item.Title, true);
        // Binary search handles reminders anchored years ago without iterating every day.
        var low = item.OccurrenceIndex;
        var high = item.Repeat == RepeatUnit.None ? low : Math.Max(low, 4000000);
        while (low < high)
        {
            var middle = low + (high - low) / 2;
            if (Occurrence(item, middle) < from) low = middle + 1; else high = middle;
        }
        var limit = item.CancelBeforeDays is { } days ? to.AddDays(days) : to;
        for (var index = low; ; index++)
        {
            var at = Occurrence(item, index);
            if (at >= limit || at == DateTime.MaxValue) yield break;
            // Renewals after billing stopped are not shown; earlier ones and the history remain.
            if (AlertPlan.BillingStopped(item, at)) yield break;
            if (at >= from && at < to) yield return new(item, at, item.Title);
            if (showCancel && item.CancelBeforeDays is { } offset)
            {
                var cancel = at.AddDays(-offset);
                if (cancel >= from && cancel < to) yield return new(item, cancel, "Cancel before · " + item.Title, true);
            }
            if (item.Repeat == RepeatUnit.None) yield break;
        }
    }

    public static void Normalize(ReminderItem item)
    {
        item.RepeatEvery = Math.Clamp(item.RepeatEvery, 1, 999);
        item.OccurrenceIndex = Math.Clamp(item.OccurrenceIndex, 0, 4000000);
        item.LeadDays = Math.Clamp(item.LeadDays, 0, 365);
        item.CancelBeforeDays = item.CancelBeforeDays is { } days ? Math.Clamp(days, 0, 365) : null;
        if (item.ScheduleStart.Year < 1900) item.ScheduleStart = DateTime.Today.AddHours(9);
        item.History ??= [];
        item.Title ??= "Untitled reminder";
        item.Currency ??= "VND";
        item.Notes ??= "";
        if (item.AlertDays != null) item.AlertDays = AlertPlan.CleanDays(item.AlertDays);
        if (item.AlertTime != null && !AlertPlan.TryParseTime(item.AlertTime, out _)) item.AlertTime = null;
        item.AlertLog = (item.AlertLog ?? []).Where(c => c != null).OrderBy(c => c.At).TakeLast(AlertPlan.MaxCheckpoints).ToList();
        if (item.BillingStatus is { } billing && !Enum.IsDefined(billing)) item.BillingStatus = null;
    }
}
