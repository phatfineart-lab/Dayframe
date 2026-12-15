using System.Globalization;

namespace Dayframe;

public enum SubscriptionState { Active, Trial, Paused, Cancelled, NeedsConfirmation }
public enum SubscriptionEntryKind { Renew, CancelBy }

public sealed record CurrencyTotal(string Currency, decimal Monthly, decimal Yearly, decimal DueSoon, int DueSoonCount, decimal Overdue, int OverdueCount, bool Estimated);
public sealed record CostShare(string Title, decimal Monthly);
public sealed record SubscriptionEntry(ReminderItem Item, SubscriptionEntryKind Kind, DateTime At, decimal? Amount, string Currency, int Period, int Count = 1);
public sealed record PaymentRow(ReminderItem Item, ReminderRecord Record);
public sealed record PaymentMonth(DateTime Month, IReadOnlyList<PaymentRow> Rows, IReadOnlyList<(string Currency, decimal Total)> Totals);

public sealed record SubscriptionSummary(
    DateTime Today,
    DateTime WindowEnd,
    IReadOnlyList<CurrencyTotal> Totals,
    IReadOnlyList<SubscriptionEntry> Upcoming,
    IReadOnlyList<SubscriptionEntry> Overdue,
    IReadOnlyList<SubscriptionEntry> Later,
    IReadOnlyList<ReminderItem> Trials,
    IReadOnlyList<ReminderItem> MissingAmount,
    IReadOnlyList<ReminderItem> NeedsConfirmation,
    IReadOnlyList<ReminderItem> Cancelled,
    int Count)
{
    public bool IsEmpty => Count == 0;
}

/// <summary>Read-only subscription figures derived from Subscription reminders and their History.
/// Decimal throughout; rounding happens only when formatting.</summary>
public static class SubscriptionLedger
{
    public const int WindowDays = 30;

    // Leave room to annualize daily prices and sum a full list of plans in decimal.
    // Old libraries can contain any decimal. Exclude unusable prices without rewriting them.
    public static readonly decimal MaxAmount = decimal.Floor(decimal.MaxValue / int.MaxValue / 365m);
    public static bool ValidAmount(decimal amount) => amount >= 0 && amount <= MaxAmount;

    public static SubscriptionState StateOf(ReminderItem item, DateTime now) => item.BillingStatus switch
    {
        BillingStatus.Trial => SubscriptionState.Trial,
        BillingStatus.Paused => SubscriptionState.Paused,
        BillingStatus.Cancelled => SubscriptionState.Cancelled,
        BillingStatus.Active => SubscriptionState.Active,
        // Phase 6 "Pause reminders" only silenced alerts; whether billing continues is unknown.
        _ => item.Enabled ? SubscriptionState.Active : SubscriptionState.NeedsConfirmation
    };

    /// <summary>Recurring cost of an active plan per year, and whether it is an estimate (weekly/daily).</summary>
    public static (decimal Yearly, bool Estimated)? YearlyCost(ReminderItem item)
    {
        if (item.Amount is not { } price || !ValidAmount(price) || item.Repeat == RepeatUnit.None) return null;
        var every = Math.Clamp(item.RepeatEvery, 1, 999);
        return item.Repeat switch
        {
            RepeatUnit.Monthly => (12m * price / every, false),
            RepeatUnit.Yearly => (price / every, false),
            RepeatUnit.Weekly => (52m * price / every, true),
            RepeatUnit.Daily => (365m * price / every, true),
            _ => null
        };
    }

    public static decimal MonthlyCost(ReminderItem item) => item.Repeat == RepeatUnit.Monthly && item.Amount is { } price && ValidAmount(price)
        ? price / Math.Clamp(item.RepeatEvery, 1, 999)
        : (YearlyCost(item)?.Yearly ?? 0m) / 12m;

    private static string CurrencyOf(ReminderItem item) => string.IsNullOrWhiteSpace(item.Currency) ? "VND" : item.Currency.ToUpperInvariant();

    public static SubscriptionSummary Build(IEnumerable<ReminderItem> reminders, DateTime now)
    {
        var today = now.Date;
        var end = today.AddDays(WindowDays);
        var subs = reminders.Where(r => r is { Kind: ReminderKind.Subscription }).ToList();
        var upcoming = new List<SubscriptionEntry>();
        var overdue = new List<SubscriptionEntry>();
        var later = new List<SubscriptionEntry>();
        var trials = new List<ReminderItem>();
        var missing = new List<ReminderItem>();
        var unconfirmed = new List<ReminderItem>();
        var cancelled = new List<ReminderItem>();
        var totals = new Dictionary<string, (decimal M, decimal Y, decimal Due, int DueN, decimal Over, int OverN, bool Est)>(StringComparer.Ordinal);

        foreach (var item in subs)
        {
            var state = StateOf(item, now);
            if (state == SubscriptionState.NeedsConfirmation) { unconfirmed.Add(item); continue; }
            if (state is SubscriptionState.Cancelled or SubscriptionState.Paused) cancelled.Add(item);
            if (state == SubscriptionState.Trial) trials.Add(item);
            if (item.Completed) continue;
            var currency = CurrencyOf(item);
            if (!totals.ContainsKey(currency)) totals[currency] = default;
            var t = totals[currency];
            decimal? amount = item.Amount is { } price && ValidAmount(price) ? price : null;

            if (state == SubscriptionState.Active)
            {
                // A plan with no price is never treated as free, one-time charges included.
                if (amount == null) missing.Add(item);
                else if (YearlyCost(item) is { } cost)
                {
                    t.Y += cost.Yearly;
                    t.M += MonthlyCost(item);
                    t.Est |= cost.Estimated;
                }
            }

            // Periods are found by search, not by stepping, so long-unpaid plans are counted in full.
            // Before today is overdue (one summarized row per plan); [today, today + 30) is due soon.
            // A trial is shown separately as a projected first charge and never counted here.
            var first = item.OccurrenceIndex;
            var stop = FirstPeriod(item, at => AlertPlan.BillingStopped(item, at));
            if (state != SubscriptionState.Trial)
            {
                var fromToday = Math.Min(FirstPeriod(item, at => at >= today), stop);
                var fromEnd = Math.Min(FirstPeriod(item, at => at >= end), stop);
                var owed = fromToday - first;
                if (owed > 0)
                {
                    overdue.Add(new SubscriptionEntry(item, SubscriptionEntryKind.Renew, ReminderSchedule.Occurrence(item, first), amount, currency, first, owed));
                    t.OverN += owed;
                    if (amount is { } a) try { t.Over += a * owed; } catch (OverflowException) { }
                }
                for (var period = Math.Max(fromToday, first); period < fromEnd; period++)
                {
                    upcoming.Add(new SubscriptionEntry(item, SubscriptionEntryKind.Renew, ReminderSchedule.Occurrence(item, period), amount, currency, period));
                    t.DueN++;
                    if (amount is { } a) t.Due += a;
                }
                if (fromEnd < stop && ReminderSchedule.Occurrence(item, fromEnd) is var next && next != DateTime.MaxValue)
                    later.Add(new SubscriptionEntry(item, SubscriptionEntryKind.Renew, next, amount, currency, fromEnd));
            }
            // Cancellation deadlines are dates to act on, never money, and match Calendar: a rolling deadline
            // is listed for every period whose deadline falls in the window, even when its renewal falls after it.
            if (state is SubscriptionState.Active or SubscriptionState.Trial)
            {
                if (item.FixedCancelAt != null)
                {
                    if (ReminderSchedule.ActiveCancelAt(item, now) is { } cancel && cancel >= today && cancel < end)
                        upcoming.Add(new SubscriptionEntry(item, SubscriptionEntryKind.CancelBy, cancel, null, currency, first));
                }
                else if (item.CancelBeforeDays is { } days)
                {
                    for (var period = Math.Max(first, FirstPeriod(item, at => at.AddDays(-days) >= today)); period < stop; period++)
                    {
                        var at = ReminderSchedule.Occurrence(item, period);
                        if (at == DateTime.MaxValue || at.AddDays(-days) >= end) break;
                        upcoming.Add(new SubscriptionEntry(item, SubscriptionEntryKind.CancelBy, at.AddDays(-days), null, currency, period));
                        if (item.Repeat == RepeatUnit.None) break;
                    }
                }
            }
            totals[currency] = t;
        }

        var currencyTotals = totals
            .Where(kv => kv.Value.Y != 0 || kv.Value.Due != 0 || kv.Value.Over != 0 || kv.Value.DueN + kv.Value.OverN > 0)
            .Select(kv => new CurrencyTotal(kv.Key, kv.Value.M, kv.Value.Y, kv.Value.Due, kv.Value.DueN, kv.Value.Over, kv.Value.OverN, kv.Value.Est))
            .OrderByDescending(c => c.Currency == "VND").ThenBy(c => c.Currency, StringComparer.Ordinal).ToList();

        return new SubscriptionSummary(today, end, currencyTotals,
            upcoming.OrderBy(e => e.At).ThenByDescending(e => e.Kind).ToList(),
            overdue.OrderBy(e => e.At).ToList(),
            later.OrderBy(e => e.At).ToList(),
            trials, missing, unconfirmed, cancelled, subs.Count);
    }

    /// <summary>Monthly cost shares in one currency: the top three plans plus everything else.</summary>
    public static List<CostShare> TopShares(IEnumerable<ReminderItem> reminders, string currency, DateTime now)
    {
        var shares = reminders
            .Where(r => r.Kind == ReminderKind.Subscription && !r.Completed && r.Repeat != RepeatUnit.None && r.Amount != null &&
                        StateOf(r, now) == SubscriptionState.Active && CurrencyOf(r) == currency)
            .Select(r => new CostShare(r.Title, MonthlyCost(r)))
            .Where(s => s.Monthly > 0)
            .OrderByDescending(s => s.Monthly).ThenBy(s => s.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
        if (shares.Count <= 4) return shares;
        var top = shares.Take(3).ToList();
        top.Add(new CostShare($"Other ({shares.Count - 3})", shares.Skip(3).Sum(s => s.Monthly)));
        return top;
    }

    /// <summary>Confirmed payments grouped by the month they were paid, newest first, totals per currency.</summary>
    public static List<PaymentMonth> History(IEnumerable<ReminderItem> reminders)
    {
        return reminders.Where(r => r.Kind == ReminderKind.Subscription)
            .SelectMany(r => r.History.Select(h => new PaymentRow(r, h)))
            .GroupBy(p => new DateTime(p.Record.CompletedAt.Year, p.Record.CompletedAt.Month, 1))
            .OrderByDescending(g => g.Key)
            .Select(g => new PaymentMonth(g.Key,
                g.OrderByDescending(p => p.Record.CompletedAt).ToList(),
                g.Where(p => p.Record.Amount is { } value && ValidAmount(value))
                    .GroupBy(p => string.IsNullOrWhiteSpace(p.Record.Currency) ? "VND" : p.Record.Currency.ToUpperInvariant())
                    .OrderByDescending(c => c.Key == "VND").ThenBy(c => c.Key, StringComparer.Ordinal)
                    .Select(c => (c.Key, c.Sum(p => p.Record.Amount!.Value))).ToList()))
            .ToList();
    }

    /// <summary>Records a confirmed payment for the current period and moves to the next one on its original anchor.</summary>
    public static void MarkPaid(ReminderItem item, DateTime paidAt, decimal? amount, string currency)
    {
        if (!ReminderSchedule.CanComplete(item) || (amount is { } value && !ValidAmount(value))) return;
        item.History.Add(new ReminderRecord { DueAt = item.DueAt, CompletedAt = paidAt, Amount = amount, Currency = string.IsNullOrWhiteSpace(currency) ? item.Currency : currency.ToUpperInvariant(), OdometerKm = item.CurrentKm });
        item.SnoozeUntil = null;
        item.LastNotificationKey = "";
        if (item.Repeat == RepeatUnit.None) item.Completed = true;
        else item.OccurrenceIndex++;
    }

    /// <summary>First unpaid period whose date satisfies a condition that, once true, stays true for later periods.
    /// Returns the end of the searchable range when none does.</summary>
    private static int FirstPeriod(ReminderItem item, Func<DateTime, bool> reached)
    {
        var low = item.OccurrenceIndex;
        var high = item.Repeat == RepeatUnit.None ? low + 1 : low + 4_000_000;
        while (low < high)
        {
            var middle = low + (high - low) / 2;
            if (reached(ReminderSchedule.Occurrence(item, middle))) high = middle; else low = middle + 1;
        }
        return low;
    }

    /// <summary>New subscriptions record their billing explicitly, so pausing reminders later never changes totals.</summary>
    public static void PrepareNew(ReminderItem item)
    {
        if (item.Kind == ReminderKind.Subscription && item.BillingStatus == null) item.BillingStatus = BillingStatus.Active;
    }

    public static void SetBilling(ReminderItem item, BillingStatus status, DateTime? from)
    {
        item.BillingStatus = status;
        item.BillingStatusFrom = status is BillingStatus.Cancelled or BillingStatus.Paused ? from?.Date : null;
    }

    public static string Money(decimal value, string currency)
    {
        var rounded = currency == "VND" ? Math.Round(value, 0, MidpointRounding.AwayFromZero) : Math.Round(value, 2, MidpointRounding.AwayFromZero);
        return rounded.ToString(rounded == decimal.Truncate(rounded) ? "N0" : "N2", CultureInfo.CurrentCulture);
    }
}
