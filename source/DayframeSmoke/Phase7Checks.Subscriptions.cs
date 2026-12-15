using Dayframe;
using System;
using System.Linq;
using System.Text.Json;

// Phase 7B subscription figures. Pure and clock-free: every date is passed in.
internal static partial class Phase7Checks
{
    private static ReminderItem Plan(string title, decimal? price, string currency, RepeatUnit repeat, int every, DateTime next) =>
        new() { Title = title, Kind = ReminderKind.Subscription, Amount = price, Currency = currency, Repeat = repeat, RepeatEvery = every, ScheduleStart = next.AddHours(9), Notify = false };

    private static CurrencyTotal Total(SubscriptionSummary s, string currency) => s.Totals.Single(t => t.Currency == currency);

    public static void SubscriptionLogic()
    {
        var now = new DateTime(2026, 12, 15, 10, 30, 0);
        var studio = Plan("Studio", 300_000m, "VND", RepeatUnit.Monthly, 1, new DateTime(2026, 12, 20));
        var storage = Plan("Storage", 1_200_000m, "VND", RepeatUnit.Yearly, 1, new DateTime(2026, 12, 25));
        var tools = Plan("Tools", 900_000m, "VND", RepeatUnit.Monthly, 3, new DateTime(2027, 2, 15));
        var audio = Plan("Audio", 10m, "USD", RepeatUnit.Monthly, 1, new DateTime(2026, 12, 22));
        var plans = new[] { studio, storage, tools, audio };

        // Required sample: VND 700.000 / 8.400.000 / 1.500.000; USD 10 / 120 / 10.
        var s = SubscriptionLedger.Build(plans, now);
        var vnd = Total(s, "VND"); var usd = Total(s, "USD");
        Check(vnd.Monthly == 700_000m && vnd.Yearly == 8_400_000m && vnd.DueSoon == 1_500_000m && vnd.DueSoonCount == 2, $"VND sample mismatch: {vnd}.");
        Check(usd.Monthly == 10m && usd.Yearly == 120m && usd.DueSoon == 10m && !usd.Estimated, $"USD sample mismatch: {usd}.");
        Check(s.WindowEnd == new DateTime(2027, 1, 14) && s.Later.Any(e => e.Item == tools && e.At.Date == new DateTime(2027, 2, 15)), "30-day window or later list wrong.");

        // A cancellation deadline is a date, never money.
        studio.FixedCancelAt = new DateTime(2026, 12, 18, 9, 0, 0);
        s = SubscriptionLedger.Build(plans, now);
        vnd = Total(s, "VND");
        Check(vnd.Monthly == 700_000m && vnd.DueSoon == 1_500_000m, "Cancel-by deadline changed the totals.");
        Check(s.Upcoming.Count(e => e.Kind == SubscriptionEntryKind.CancelBy && e.Item == studio && e.Amount == null) == 1, "Cancel-by row missing from Upcoming.");
        Check(s.Upcoming.Where(e => e.Kind == SubscriptionEntryKind.Renew).Select(e => e.Item.Title).SequenceEqual(["Studio", "Audio", "Storage"]), "Upcoming order wrong.");

        // Paying Storage early on 16 Dec keeps its anchor and the running cost; 30-day VND drops to 300.000.
        var paidOn = new DateTime(2026, 12, 16, 11, 0, 0);
        SubscriptionLedger.MarkPaid(storage, paidOn, 1_200_000m, "VND");
        s = SubscriptionLedger.Build(plans, paidOn);
        vnd = Total(s, "VND");
        Check(storage.DueAt == new DateTime(2027, 12, 25, 9, 0, 0) && vnd.DueSoon == 300_000m && vnd.Monthly == 700_000m && vnd.Yearly == 8_400_000m,
            $"Mark paid result wrong: next {storage.DueAt:d}, {vnd}.");
        var december = SubscriptionLedger.History(plans).Single(m => m.Month == new DateTime(2026, 12, 1));
        Check(december.Totals.Single() == ("VND", 1_200_000m) && december.Rows.Single().Record.DueAt == new DateTime(2026, 12, 25, 9, 0, 0), "History did not record the confirmed payment.");

        // Price change applies forward only; History keeps what was paid.
        storage.Amount = 1_500_000m;
        Check(SubscriptionLedger.History(plans)[0].Totals.Single().Total == 1_200_000m && Total(SubscriptionLedger.Build(plans, paidOn), "VND").Yearly == 8_700_000m,
            "Price change rewrote history or did not change the forecast.");
        storage.Amount = 1_200_000m;

        // History survives restart (JSON) unchanged.
        var reloaded = JsonSerializer.Deserialize<ReminderItem[]>(JsonSerializer.Serialize(plans))!;
        Check(SubscriptionLedger.History(reloaded).Single().Totals.Single() == ("VND", 1_200_000m), "History lost after reload.");

        // Missing amount is flagged, never treated as free.
        var stock = Plan("Stock photos", null, "VND", RepeatUnit.Monthly, 1, new DateTime(2026, 12, 28));
        s = SubscriptionLedger.Build([.. plans, stock], paidOn);
        Check(s.MissingAmount.Single() == stock && Total(s, "VND").Monthly == 700_000m && Total(s, "VND").DueSoon == 300_000m, "Missing amount counted as zero or lost.");

        // Trial: not in the running cost or 30 days; listed with its projected first charge.
        var trial = Plan("Color grading", 199_000m, "VND", RepeatUnit.Monthly, 1, new DateTime(2026, 12, 28));
        trial.BillingStatus = BillingStatus.Trial; trial.TrialEndsAt = new DateTime(2026, 12, 28);
        s = SubscriptionLedger.Build([.. plans, trial], paidOn);
        Check(s.Trials.Single() == trial && Total(s, "VND").Monthly == 700_000m && Total(s, "VND").DueSoon == 300_000m, "Trial counted in running totals.");

        // Cancelled from 18 Dec: leaves totals and every renewal from that date, keeps history.
        SubscriptionLedger.SetBilling(studio, BillingStatus.Cancelled, new DateTime(2026, 12, 18));
        s = SubscriptionLedger.Build(plans, now);
        vnd = Total(s, "VND");
        Check(vnd.Monthly == 400_000m && vnd.Yearly == 4_800_000m && s.Upcoming.All(e => e.Item != studio) && s.Cancelled.Single() == studio, $"Cancelled plan still counted: {vnd}.");
        Check(ReminderSchedule.InRange(studio, new DateTime(2026, 12, 1), new DateTime(2027, 3, 1)).All(e => e.IsCancellation || e.At < new DateTime(2026, 12, 18)), "Calendar kept renewals after cancellation.");
        // Cancelled from a later date still bills the periods before it (Storage is already paid, so only Studio's 20 Dec is due).
        SubscriptionLedger.SetBilling(studio, BillingStatus.Cancelled, new DateTime(2027, 1, 1));
        s = SubscriptionLedger.Build(plans, now);
        Check(Total(s, "VND").DueSoon == 300_000m && s.Upcoming.Any(e => e.Item == studio && e.Kind == SubscriptionEntryKind.Renew && e.At.Date == new DateTime(2026, 12, 20)),
            "Periods before the cancellation date were dropped.");
        SubscriptionLedger.SetBilling(studio, BillingStatus.Paused, now);
        Check(Total(SubscriptionLedger.Build(plans, now), "VND").Monthly == 400_000m, "Paused billing still counted.");
        SubscriptionLedger.SetBilling(studio, BillingStatus.Active, null);
        studio.FixedCancelAt = null;

        // Phase 6 data with reminders paused: excluded until confirmed, never auto-cancelled.
        var vpn = Plan("Old VPN", 120_000m, "VND", RepeatUnit.Monthly, 1, new DateTime(2026, 12, 21));
        vpn.Enabled = false;
        s = SubscriptionLedger.Build([.. plans, vpn], now);
        Check(s.NeedsConfirmation.Single() == vpn && vpn.BillingStatus == null && Total(s, "VND").Monthly == 700_000m, "Unconfirmed legacy plan was counted or changed.");

        // One-time charges are due money but not recurring cost.
        var once = Plan("Lifetime licence", 500_000m, "VND", RepeatUnit.None, 1, new DateTime(2026, 12, 19));
        s = SubscriptionLedger.Build([.. plans, once], now);
        Check(Total(s, "VND").Monthly == 700_000m && Total(s, "VND").DueSoon == 800_000m, "One-time charge handled wrongly (Storage is already paid).");

        // Weekly is estimated (52 weeks), each period counted once; overdue is separate.
        var weekly = Plan("Weekly box", 100_000m, "EUR", RepeatUnit.Weekly, 1, new DateTime(2026, 12, 8));
        s = SubscriptionLedger.Build([weekly], now);
        var eur = Total(s, "EUR");
        Check(eur.Estimated && eur.Yearly == 5_200_000m && eur.OverdueCount == 1 && eur.Overdue == 100_000m && eur.DueSoonCount == 5 && eur.DueSoon == 500_000m, $"Weekly/overdue mismatch: {eur}.");

        // Window edges: today 00:00 counts, day 30 00:00 does not.
        var edgeIn = Plan("Edge in", 1m, "JPY", RepeatUnit.Yearly, 1, now.Date); edgeIn.ScheduleStart = now.Date;
        var edgeLast = Plan("Edge last", 2m, "JPY", RepeatUnit.Yearly, 1, now.Date); edgeLast.ScheduleStart = now.Date.AddDays(30).AddMinutes(-1);
        var edgeOut = Plan("Edge out", 4m, "JPY", RepeatUnit.Yearly, 1, now.Date); edgeOut.ScheduleStart = now.Date.AddDays(30);
        Check(Total(SubscriptionLedger.Build([edgeIn, edgeLast, edgeOut], now), "JPY").DueSoon == 3m, "30-day window boundaries wrong.");

        // Top 3 + Other by monthly cost, per currency.
        var shares = SubscriptionLedger.TopShares([.. plans, Plan("A", 50_000m, "VND", RepeatUnit.Monthly, 1, now), Plan("B", 49_000m, "VND", RepeatUnit.Monthly, 1, now)], "VND", now);
        Check(shares.Count == 4 && shares[3].Title == "Other (2)" && shares[3].Monthly == 99_000m && shares.Sum(x => x.Monthly) == 799_000m, "Top 3 + Other mismatch.");

        Console.WriteLine("Phase 7B logic: sample totals, cancel-by, early payment, history, price change, missing amount, trial, cancel/pause, legacy, one-time, weekly, window edges and top shares passed.");
    }
}
