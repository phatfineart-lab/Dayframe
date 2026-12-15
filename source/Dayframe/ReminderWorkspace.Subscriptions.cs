using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Brushes = System.Windows.Media.Brushes;
using Button = System.Windows.Controls.Button;
using TextBox = System.Windows.Controls.TextBox;
using Orientation = System.Windows.Controls.Orientation;
using HorizontalAlignment = System.Windows.HorizontalAlignment;

namespace Dayframe;

// Subscription dashboard inside the Reminder tab. Everything is read from Subscription reminders;
// actions go through the same Change/Edit paths as reminder cards.
public partial class ReminderWorkspace
{
    private string _subTab = "Overview";
    private bool _switching;
    private readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromSeconds(4) };
    internal string SubscriptionTab => _subTab;

    private static Brush Hex(string hex) { var b = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex)); b.Freeze(); return b; }

    private void PageSwitch_Checked(object sender, RoutedEventArgs e)
    {
        if (_switching || !IsInitialized) return;
        _state.ReminderPage = (string)((FrameworkElement)sender).Tag;
        try { _save(); } catch { /* The page choice is a preference; a failed save keeps it for this session. */ }
        ShowCalendar(false);
    }

    internal void ShowSubscriptions(string tab = "Overview")
    {
        _subTab = tab;
        _state.ReminderPage = "Subscriptions";
        ShowCalendar(false);
    }

    private void SubTab_Click(object sender, RoutedEventArgs e)
    {
        _subTab = (string)((Button)sender).Tag;
        SubscriptionScroller.ScrollToTop();
        RenderSubscriptions();
    }

    private void RenderSubscriptions()
    {
        var now = DateTime.Now;
        var summary = SubscriptionLedger.Build(_state.Reminders, now);
        foreach (var (button, key) in new[] { (OverviewTab, "Overview"), (UpcomingTab, "Upcoming"), (HistoryTab, "History") })
        {
            button.Background = Color(key == _subTab ? "IrisSelection" : "GlassFill");
            button.FontWeight = key == _subTab ? FontWeights.SemiBold : FontWeights.Medium;
        }
        var dueRows = summary.Upcoming.Count + summary.Overdue.Count;
        UpcomingCount.Text = dueRows.ToString(CultureInfo.CurrentCulture);
        UpcomingBadge.Visibility = dueRows == 0 ? Visibility.Collapsed : Visibility.Visible;
        AutomationProperties.SetName(UpcomingTab, $"Upcoming, {dueRows} items");
        SubscriptionContent.Children.Clear();
        if (summary.IsEmpty) { SubscriptionContent.Children.Add(EmptySubscriptions()); return; }
        switch (_subTab)
        {
            case "Upcoming": RenderUpcoming(summary); break;
            case "History": RenderHistory(); break;
            default: RenderOverview(summary, now); break;
        }
    }

    private UIElement EmptySubscriptions()
    {
        var panel = new StackPanel { Margin = new Thickness(6, _compactLayout ? 14 : 30, 6, 0), HorizontalAlignment = HorizontalAlignment.Center };
        var orb = new Border { Width = 58, Height = 58, CornerRadius = new CornerRadius(29), Background = Color("IrisCard"), BorderBrush = Color("GlassEdge"), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 0, 10) };
        orb.Child = KindIcon(ReminderKind.Subscription, 28);
        panel.Children.Add(orb);
        panel.Children.Add(Centered(Text("No subscriptions yet", 17)));
        panel.Children.Add(Centered(Text("See what renews, what it costs each month and when to cancel.", 12, "SoftCream")));
        var add = ActionButton("+ Add subscription", () => Edit(null, ReminderKind.Subscription), "GoldButton");
        add.HorizontalAlignment = HorizontalAlignment.Center; add.Margin = new Thickness(0, 4, 0, 10);
        panel.Children.Add(add);
        panel.Children.Add(Centered(Text("Reminders with the Subscription type appear here automatically. Amounts stay on this PC.", 11, "Muted")));
        return panel;
    }

    private static TextBlock Centered(TextBlock text) { text.TextAlignment = TextAlignment.Center; return text; }

    private void RenderOverview(SubscriptionSummary summary, DateTime now)
    {
        var tall = ActualHeight >= 560;
        var primary = summary.Totals.FirstOrDefault();
        if (primary != null)
        {
            var panel = new StackPanel();
            var two = new Grid();
            two.ColumnDefinitions.Add(new ColumnDefinition()); two.ColumnDefinitions.Add(new ColumnDefinition());
            two.Children.Add(Figure("Monthly", primary.Monthly, primary.Currency, primary.Estimated));
            var yearly = Figure("Yearly", primary.Yearly, primary.Currency, primary.Estimated); Grid.SetColumn(yearly, 1); two.Children.Add(yearly);
            panel.Children.Add(two);
            var shares = SubscriptionLedger.TopShares(_state.Reminders, primary.Currency, now);
            if (shares.Count > 0)
            {
                if (tall) panel.Children.Add(ShareBars(shares, primary.Currency));
                else panel.Children.Add(ShareStrip(shares, primary.Currency));
            }
            panel.Children.Add(DueLine("Due in the next 30 days", primary.DueSoon, primary.Currency, primary.DueSoonCount, false, true));
            if (primary.OverdueCount > 0) panel.Children.Add(DueLine("Overdue", primary.Overdue, primary.Currency, primary.OverdueCount, true, false));
            SubscriptionContent.Children.Add(Panel(panel, new Thickness(10, 7, 10, 7)));
        }
        foreach (var other in summary.Totals.Skip(1))
        {
            var line = new DockPanel();
            var right = new StackPanel { Orientation = Orientation.Horizontal };
            DockPanel.SetDock(right, Dock.Right);
            right.Children.Add(Small("Next 30 days ", 11, "Muted"));
            right.Children.Add(Small($"{SubscriptionLedger.Money(other.DueSoon, other.Currency)} {other.Currency}", 11.5, "Cream", FontWeights.SemiBold));
            line.Children.Add(right);
            var left = new StackPanel { Orientation = Orientation.Horizontal };
            left.Children.Add(Pill(other.Currency, "#B3FFFFFF", "#514D91", "#AA514D91"));
            left.Children.Add(Small($"  {SubscriptionLedger.Money(other.Monthly, other.Currency)}/mo · {SubscriptionLedger.Money(other.Yearly, other.Currency)}/yr" + (other.Estimated ? " · estimated" : ""), 11.5));
            line.Children.Add(left);
            SubscriptionContent.Children.Add(Panel(line, new Thickness(10, 5, 10, 5), top: 6));
        }
        var notes = new StackPanel();
        foreach (var trial in summary.Trials)
            notes.Children.Add(Note(Pill("Trial", "#EAF0FB", "#3B4A78", "#B2C4E6"),
                $"{trial.Title} · " + (trial.Amount is { } a ? $"{SubscriptionLedger.Money(a, trial.Currency)} {trial.Currency}" : "amount missing") + (trial.TrialEndsAt is { } end ? $" from {end:dd MMM}" : ""),
                "projected", null));
        if (summary.MissingAmount.Count > 0)
            notes.Children.Add(Note(Dot("#D69354"), $"Check price · {summary.MissingAmount.Count} plan{(summary.MissingAmount.Count == 1 ? "" : "s")} excluded from totals ({summary.MissingAmount[0].Title})", null,
                ("Add price", () => Edit(summary.MissingAmount[0]))));
        foreach (var unconfirmed in summary.NeedsConfirmation)
            notes.Children.Add(Note(Dot("#B67D98"), $"Needs confirmation · {unconfirmed.Title}" + (unconfirmed.Amount is { } a ? $" · {SubscriptionLedger.Money(a, unconfirmed.Currency)} {unconfirmed.Currency}" : "") + " · not counted", null,
                ("Confirm", () => Edit(unconfirmed))));
        if (notes.Children.Count > 0) SubscriptionContent.Children.Add(Panel(notes, new Thickness(10, 3, 10, 3), top: 6));

        // One row per plan, ordered by its next deadline; cancel-by and renewal share a row.
        var rows = summary.Overdue.Concat(summary.Upcoming).Concat(summary.Later)
            .GroupBy(e => e.Item).Select(g => (Item: g.Key, First: g.OrderBy(e => e.At).First(), Renew: g.Where(e => e.Kind == SubscriptionEntryKind.Renew).OrderBy(e => e.At).FirstOrDefault()))
            .OrderBy(r => r.First.At).ToList();
        var maxRows = tall ? 6 : 3;
        var header = new DockPanel { Margin = new Thickness(2, 7, 2, 4) };
        if (rows.Count > maxRows)
        {
            var all = Link($"View all (+{rows.Count - maxRows}) ›", () => { _subTab = "Upcoming"; RenderSubscriptions(); });
            DockPanel.SetDock(all, Dock.Right); header.Children.Add(all);
        }
        header.Children.Add(Small("Renewals", 11.5, "Cream", FontWeights.SemiBold));
        SubscriptionContent.Children.Add(header);
        foreach (var row in rows.Take(maxRows)) SubscriptionContent.Children.Add(PlanRow(row.Item, row.Renew, now));
        if (summary.Cancelled.Count > 0)
        {
            var stopped = Small($"Cancelled or paused: {string.Join(", ", summary.Cancelled.Select(c => c.Title))}", 10.5, "Muted");
            stopped.TextWrapping = TextWrapping.Wrap;
            SubscriptionContent.Children.Add(stopped);
        }
    }

    private UIElement Figure(string label, decimal value, string currency, bool estimated)
    {
        var stack = new StackPanel();
        stack.Children.Add(Small(label + (estimated ? " · estimated" : ""), 10.5, "Muted", FontWeights.SemiBold));
        var number = new TextBlock { FontSize = 19, FontWeight = FontWeights.SemiBold, Foreground = Color("Cream"), TextTrimming = TextTrimming.CharacterEllipsis };
        number.Inlines.Add(new System.Windows.Documents.Run(SubscriptionLedger.Money(value, currency) + " "));
        number.Inlines.Add(new System.Windows.Documents.Run(currency) { FontSize = 10.5, Foreground = Color("Muted") });
        System.Windows.Documents.Typography.SetNumeralAlignment(number, FontNumeralAlignment.Tabular);
        stack.Children.Add(number);
        AutomationProperties.SetName(stack, $"{label}: {SubscriptionLedger.Money(value, currency)} {currency}");
        return stack;
    }

    private static readonly string[] ShareColors = ["#AB58E1", "#8A7BE8", "#6E9FE6", "#AEB5D3"];

    private UIElement ShareStrip(List<CostShare> shares, string currency)
    {
        var total = shares.Sum(s => s.Monthly);
        var stack = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
        var strip = new Grid { Height = 6, ClipToBounds = true };
        for (var i = 0; i < shares.Count; i++)
        {
            strip.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength((double)(shares[i].Monthly / total), GridUnitType.Star) });
            var part = new Border { Background = Hex(ShareColors[Math.Min(i, 3)]) };
            Grid.SetColumn(part, i); strip.Children.Add(part);
        }
        stack.Children.Add(new Border { CornerRadius = new CornerRadius(3), ClipToBounds = true, Child = strip, Background = Hex("#44838CB5") });
        var legend = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        for (var i = 0; i < shares.Count; i++)
        {
            var item = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 9, 0) };
            item.Children.Add(new Border { Width = 7, Height = 7, CornerRadius = new CornerRadius(2), Background = Hex(ShareColors[Math.Min(i, 3)]), Margin = new Thickness(0, 0, 3, 0), VerticalAlignment = VerticalAlignment.Center });
            item.Children.Add(Small($"{shares[i].Title} {SubscriptionLedger.Money(shares[i].Monthly, currency)}", 9.8, "SoftCream"));
            legend.Children.Add(item);
        }
        stack.Children.Add(legend);
        AutomationProperties.SetName(stack, "Monthly cost by plan: " + string.Join(", ", shares.Select(s => $"{s.Title} {SubscriptionLedger.Money(s.Monthly, currency)} {currency}")));
        return stack;
    }

    private UIElement ShareBars(List<CostShare> shares, string currency)
    {
        var max = shares.Max(s => s.Monthly);
        var stack = new StackPanel { Margin = new Thickness(0, 7, 0, 0) };
        var head = new DockPanel();
        var hint = Small("Top 3 + Other", 10.5, "Muted"); DockPanel.SetDock(hint, Dock.Right); head.Children.Add(hint);
        head.Children.Add(Small($"Monthly cost · {currency}", 10.5, "Cream", FontWeights.SemiBold));
        stack.Children.Add(head);
        for (var i = 0; i < shares.Count; i++)
        {
            var row = new Grid { Height = 20 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(80) });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(68) });
            var name = Small(shares[i].Title, 10.5); name.TextTrimming = TextTrimming.CharacterEllipsis; name.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(name);
            var track = new Grid { Height = 8, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 6, 0) };
            track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength((double)(shares[i].Monthly / max), GridUnitType.Star) });
            track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength((double)(1 - shares[i].Monthly / max), GridUnitType.Star) });
            track.Children.Add(new Border { Background = Hex(ShareColors[Math.Min(i, 3)]), CornerRadius = new CornerRadius(4) });
            var bg = new Border { Background = Hex("#33838CB5"), CornerRadius = new CornerRadius(4) }; Grid.SetColumnSpan(bg, 2); track.Children.Insert(0, bg);
            Grid.SetColumn(track, 1); row.Children.Add(track);
            var value = Small(SubscriptionLedger.Money(shares[i].Monthly, currency), 10.5, "Cream", FontWeights.SemiBold); value.TextAlignment = TextAlignment.Right; value.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(value, 2); row.Children.Add(value);
            stack.Children.Add(row);
        }
        return stack;
    }

    private UIElement DueLine(string label, decimal amount, string currency, int count, bool danger, bool separator)
    {
        // With a separator the border carries the spacing above the line.
        var line = new DockPanel { Margin = new Thickness(0, separator ? 0 : 2, 0, 0) };
        var right = new StackPanel { Orientation = Orientation.Horizontal };
        DockPanel.SetDock(right, Dock.Right);
        right.Children.Add(Small($"{SubscriptionLedger.Money(amount, currency)} {currency}", 12.5, danger ? "ErrorText" : "Cream", FontWeights.Bold));
        right.Children.Add(Small($" · {count}", 11.5, "Muted"));
        line.Children.Add(right);
        line.Children.Add(Small(label, 11.5, danger ? "ErrorText" : "Cream", danger ? FontWeights.SemiBold : FontWeights.Normal));
        AutomationProperties.SetName(line, $"{label}: {SubscriptionLedger.Money(amount, currency)} {currency}, {count} renewals");
        if (!separator) return line;
        return new Border { BorderBrush = Hex("#BFFFFFFF"), BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 4, 0, 0), Margin = new Thickness(0, 6, 0, 0), Child = line };
    }

    private UIElement Note(UIElement marker, string text, string? tail, (string Label, Action Action)? action)
    {
        var line = new DockPanel { MinHeight = 22 };
        if (action is { } a) { var link = Link(a.Label, a.Action); DockPanel.SetDock(link, Dock.Right); line.Children.Add(link); }
        if (tail != null) { var t = Small(tail, 9.8, "Muted"); t.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(t, Dock.Right); line.Children.Add(t); }
        DockPanel.SetDock(marker, Dock.Left); line.Children.Add(marker);
        // Wraps instead of trimming: the end of a note ("not counted", "projected") is the part that matters.
        var body = Small(text, 10.5); body.TextWrapping = TextWrapping.Wrap; body.VerticalAlignment = VerticalAlignment.Center; body.Margin = new Thickness(6, 2, 6, 2); body.ToolTip = text;
        line.Children.Add(body);
        return line;
    }

    private Button PlanRow(ReminderItem item, SubscriptionEntry? renew, DateTime now)
    {
        var grid = new Grid { MinHeight = 31, Margin = new Thickness(6, 2, 6, 2) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var icon = KindIcon(item.Kind, 16); icon.Margin = new Thickness(0, 0, 7, 0); grid.Children.Add(icon);
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var title = Small(item.Title, 11.5, "Cream", FontWeights.SemiBold); title.TextTrimming = TextTrimming.CharacterEllipsis; text.Children.Add(title);
        var activeCancel = ReminderSchedule.ActiveCancelAt(item, now);
        var cancelSoon = activeCancel is { } cancel && (renew == null || cancel <= renew.At) && SubscriptionLedger.StateOf(item, now) is SubscriptionState.Active or SubscriptionState.Trial;
        var renewText = renew == null ? "" : (renew.At < now.Date ? $"Overdue since {renew.At:dd MMM}" + (renew.Count > 1 ? $" · {renew.Count} periods" : "") : $"Renews {renew.At:ddd dd MMM}");
        var detail = cancelSoon ? $"Cancel by {activeCancel:ddd dd MMM}" + (renew != null ? $" · renews {renew.At:dd MMM}" : "")
            : renewText + (renew == null ? "" : $" · {RepeatShort(item)}");
        var second = Small(detail, 10, cancelSoon ? "Cream" : renew != null && renew.At < now.Date ? "ErrorText" : "Muted", cancelSoon ? FontWeights.SemiBold : FontWeights.Normal);
        if (cancelSoon) second.Foreground = Hex("#8E410C");
        second.TextTrimming = TextTrimming.CharacterEllipsis; text.Children.Add(second);
        Grid.SetColumn(text, 1); grid.Children.Add(text);
        var amount = Small(item.Amount is { } a ? $"{SubscriptionLedger.Money(a, item.Currency)} {item.Currency}" : "Amount missing", 11.5, item.Amount == null ? "Muted" : "Cream", FontWeights.SemiBold);
        amount.VerticalAlignment = VerticalAlignment.Center; amount.Margin = new Thickness(6, 0, 0, 0);
        Grid.SetColumn(amount, 2); grid.Children.Add(amount);
        var button = new Button { Style = (Style)FindResource("TodayRowButton"), Content = grid, Margin = new Thickness(0, 0, 0, 3), ToolTip = $"{item.Title}\n{ReminderSchedule.Status(item, now)}\nClick to edit · right-click for actions" };
        AutomationProperties.SetName(button, $"{item.Title}, {detail}, {amount.Text}");
        button.Click += (_, _) => Edit(item);
        button.ContextMenu = SubscriptionMenu(item);
        return button;
    }

    private static string RepeatShort(ReminderItem item) => item.Repeat switch
    {
        RepeatUnit.Monthly when item.RepeatEvery == 1 => "monthly",
        RepeatUnit.Yearly when item.RepeatEvery == 1 => "yearly",
        RepeatUnit.Weekly when item.RepeatEvery == 1 => "weekly",
        RepeatUnit.Daily when item.RepeatEvery == 1 => "daily",
        RepeatUnit.None => "one time",
        _ => item.RepeatLabel.ToLowerInvariant()
    };

    private ContextMenu SubscriptionMenu(ReminderItem item)
    {
        var menu = new ContextMenu();
        void Add(string label, Action action) { var option = new MenuItem { Header = label }; option.Click += (_, _) => action(); menu.Items.Add(option); }
        var state = SubscriptionLedger.StateOf(item, DateTime.Now);
        if (ReminderSchedule.CanComplete(item)) Add("Mark paid…", () => OpenMarkPaid(item));
        Add("Edit / change price", () => Edit(item));
        if (state is SubscriptionState.Cancelled or SubscriptionState.Paused)
            Add("Resume billing", () => ChangeSubscription(item, copy => SubscriptionLedger.SetBilling(copy, BillingStatus.Active, null), $"{item.Title} is active again."));
        else Add("Mark cancelled…", () => OpenMarkCancelled(item));
        Add($"History ({item.History.Count})", () => ShowHistory(item));
        return menu;
    }

    private void RenderUpcoming(SubscriptionSummary summary)
    {
        var line = new WrapPanel { Margin = new Thickness(2, 0, 2, 6) };
        line.Children.Add(Small("Next 30 days ", 11.5, "Muted"));
        var byCurrency = summary.Totals.Where(t => t.DueSoonCount > 0).Select(t => $"{SubscriptionLedger.Money(t.DueSoon, t.Currency)} {t.Currency}").ToList();
        line.Children.Add(Small(byCurrency.Count == 0 ? "Nothing due" : string.Join(" · ", byCurrency), 11.5, "Cream", FontWeights.Bold));
        line.Children.Add(Small($"   to {summary.WindowEnd.AddDays(-1):ddd dd MMM}", 10, "Muted"));
        SubscriptionContent.Children.Add(line);
        void Group(string label, IEnumerable<SubscriptionEntry> entries)
        {
            var list = entries.ToList();
            if (list.Count == 0) return;
            SubscriptionContent.Children.Add(Small(label, 10, "Gold", FontWeights.Bold));
            foreach (var entry in list) SubscriptionContent.Children.Add(UpcomingRow(entry));
        }
        var weekEnd = summary.Today.AddDays(7);
        Group("OVERDUE", summary.Overdue);
        Group("THIS WEEK", summary.Upcoming.Where(e => e.At < weekEnd));
        Group("LATER", summary.Upcoming.Where(e => e.At >= weekEnd));
        if (summary.Upcoming.Count + summary.Overdue.Count == 0)
            SubscriptionContent.Children.Add(Small("Nothing renews in the next 30 days.", 12, "Muted"));
        if (summary.Later.FirstOrDefault() is { } next)
            SubscriptionContent.Children.Add(Small($"After {summary.WindowEnd.AddDays(-1):dd MMM}: {next.Item.Title} · {next.At:ddd dd MMM}" + (next.Amount is { } a ? $" · {SubscriptionLedger.Money(a, next.Currency)} {next.Currency}" : ""), 10.5, "Muted"));
    }

    private UIElement UpcomingRow(SubscriptionEntry entry)
    {
        var item = entry.Item;
        var overdue = entry.At < DateTime.Today;
        var border = new Border { Background = Hex("#82FFFFFF"), BorderBrush = Hex("#B8FFFFFF"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 0, 0, 3), Padding = new Thickness(4, 3, 5, 3), MinHeight = 40 };
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var date = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        date.Children.Add(Centered(Small(entry.At.Day.ToString(CultureInfo.CurrentCulture), 15, overdue ? "ErrorText" : "Cream", FontWeights.Bold)));
        date.Children.Add(Centered(Small(entry.At.ToString("ddd", CultureInfo.CurrentCulture).ToUpperInvariant(), 8.8, "Muted", FontWeights.SemiBold)));
        grid.Children.Add(date);
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 4, 0) };
        var top = new DockPanel();
        if (entry.Kind == SubscriptionEntryKind.Renew)
        {
            var amount = Small(entry.Amount is { } a ? $"{SubscriptionLedger.Money(SafeTimes(a, entry.Count), entry.Currency)} {entry.Currency}" : "Amount missing", 11, entry.Amount == null ? "Muted" : "Cream", FontWeights.SemiBold);
            DockPanel.SetDock(amount, Dock.Right); top.Children.Add(amount);
        }
        var title = Small(item.Title, 11.5, "Cream", FontWeights.SemiBold); title.TextTrimming = TextTrimming.CharacterEllipsis; top.Children.Add(title);
        text.Children.Add(top);
        var second = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 0) };
        second.Children.Add(entry.Kind == SubscriptionEntryKind.CancelBy
            ? Pill("Cancel by", "#FEE8CE", "#8E410C", "#D69354")
            : overdue ? Pill("Overdue", "#F5D5E5", "#8F3155", "#B67D98") : Pill("Renew", "#EDE6FC", "#514D91", "#BEB2E6"));
        var detail = entry.Kind == SubscriptionEntryKind.CancelBy
            ? $"{entry.At:HH:mm} · before the {ReminderSchedule.Occurrence(item, entry.Period):dd MMM} renewal"
            : entry.Count > 1 ? $"{entry.Count} unpaid periods from {entry.At:dd MMM yy}"
            : $"{entry.At:HH:mm}" + (item.Repeat is RepeatUnit.Yearly ? " · yearly" : "");
        var d = Small("  " + detail, 10, "Muted"); d.TextTrimming = TextTrimming.CharacterEllipsis; second.Children.Add(d);
        text.Children.Add(second);
        Grid.SetColumn(text, 1); grid.Children.Add(text);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var edit = new Button { Style = (Style)FindResource("FlatButton"), Width = 24, Height = 24, Padding = new Thickness(0), Margin = new Thickness(0, 0, 4, 0), ToolTip = "Edit",
            Content = new System.Windows.Shapes.Path { Data = Geometry.Parse("M3,17 L3,13.5 L13,3.5 L16.5,7 L6.5,17 Z M11,5.5 L14.5,9"), Width = 12, Height = 12, Stretch = Stretch.Uniform, Stroke = Color("Cream"), StrokeThickness = 1.5, StrokeLineJoin = PenLineJoin.Round } };
        AutomationProperties.SetName(edit, $"Edit {item.Title}");
        edit.Click += (_, _) => Edit(item);
        actions.Children.Add(edit);
        // Paying a renewal is a confirmed record; a cancellation deadline has nothing to pay.
        if (entry.Kind == SubscriptionEntryKind.Renew && entry.Period == item.OccurrenceIndex)
        {
            var pay = new Button { Content = "Mark paid", Style = (Style)FindResource("GoldButton"), Height = 24, Padding = new Thickness(8, 0, 8, 0), FontSize = 11 };
            AutomationProperties.SetName(pay, $"Mark paid · {item.Title}");
            pay.Click += (_, _) => OpenMarkPaid(item);
            actions.Children.Add(pay);
        }
        Grid.SetColumn(actions, 2); grid.Children.Add(actions);
        border.Child = grid;
        border.ContextMenu = SubscriptionMenu(item);
        return border;
    }

    private void RenderHistory()
    {
        var months = SubscriptionLedger.History(_state.Reminders);
        if (months.Count == 0) SubscriptionContent.Children.Add(Small("No payments yet. Choose Mark paid on a renewal to record one.", 12, "Muted"));
        foreach (var month in months)
        {
            var head = new DockPanel { Margin = new Thickness(2, 2, 2, 4) };
            var total = Small(month.Totals.Count == 0 ? "—" : string.Join(" · ", month.Totals.Select(t => $"{SubscriptionLedger.Money(t.Total, t.Currency)} {t.Currency}")), 10.5, "Gold", FontWeights.SemiBold);
            DockPanel.SetDock(total, Dock.Right); head.Children.Add(total);
            head.Children.Add(Small(month.Month.ToString("MMMM yyyy", CultureInfo.CurrentCulture), 11.5, "Cream", FontWeights.Bold));
            SubscriptionContent.Children.Add(head);
            foreach (var row in month.Rows)
            {
                var grid = new Grid { MinHeight = 32, Margin = new Thickness(7, 2, 7, 2) };
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                grid.ColumnDefinitions.Add(new ColumnDefinition());
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var icon = KindIcon(row.Item.Kind, 16); icon.Margin = new Thickness(0, 0, 7, 0); grid.Children.Add(icon);
                var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                var t = Small(row.Item.Title, 11.5, "Cream", FontWeights.SemiBold); t.TextTrimming = TextTrimming.CharacterEllipsis; text.Children.Add(t);
                var s = Small($"Paid {row.Record.CompletedAt:ddd dd MMM}" + (row.Record.DueAt.Date != row.Record.CompletedAt.Date ? $" · for {row.Record.DueAt:dd MMM} renewal" : ""), 10, "Muted");
                s.TextTrimming = TextTrimming.CharacterEllipsis; text.Children.Add(s);
                Grid.SetColumn(text, 1); grid.Children.Add(text);
                var amount = Small(row.Record.Amount is { } a ? (SubscriptionLedger.ValidAmount(a) ? $"{SubscriptionLedger.Money(a, row.Record.Currency)} {row.Record.Currency}" : "Not counted") : "No amount", 11.5, "Cream", FontWeights.SemiBold);
                amount.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(amount, 2); grid.Children.Add(amount);
                SubscriptionContent.Children.Add(new Border { Background = Hex("#82FFFFFF"), BorderBrush = Hex("#B8FFFFFF"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 0, 0, 3), Child = grid });
            }
        }
        if (months.Count > 0)
        {
            var footer = Small("Only payments you confirm appear here. Projected charges stay in Upcoming.", 10.5, "Muted");
            footer.TextWrapping = TextWrapping.Wrap; footer.Margin = new Thickness(2, 2, 2, 0);
            SubscriptionContent.Children.Add(footer);
        }
    }

    // ---- Inline confirmations ----

    internal void OpenMarkPaid(ReminderItem item)
    {
        if (!ReminderSchedule.CanComplete(item)) return;
        var body = DialogBody($"Mark paid · {item.Title}", $"Renewal {item.DueAt:ddd dd MMM yyyy} · {RepeatShort(item)}");
        var amount = new TextBox { Style = (Style)FindResource("InputBox"), MinHeight = 30, Text = item.Amount?.ToString("0.##", CultureInfo.CurrentCulture) ?? "" };
        var currency = new TextBox { Style = (Style)FindResource("InputBox"), MinHeight = 30, Width = 54, MaxLength = 3, Margin = new Thickness(6, 0, 0, 0), Text = item.Currency };
        AutomationProperties.SetName(amount, "Amount paid"); AutomationProperties.SetName(currency, "Currency");
        var amountRow = new DockPanel(); DockPanel.SetDock(currency, Dock.Right); amountRow.Children.Add(currency); amountRow.Children.Add(amount);
        body.Children.Add(DialogField("Amount paid", amountRow));
        var date = new DatePicker { Style = (Style)FindResource("GlassDatePicker"), Height = 30, SelectedDate = DateTime.Today, SelectedDateFormat = DatePickerFormat.Short, DisplayDateStart = new DateTime(1900, 1, 1), DisplayDateEnd = DateTime.Today };
        AutomationProperties.SetName(date, "Paid on"); DateEntryGuard.Attach(date);
        body.Children.Add(DialogField("Paid on", date));
        var nextDate = ReminderSchedule.Occurrence(item, item.OccurrenceIndex + 1);
        var next = item.Repeat == RepeatUnit.None ? "This one-time charge will be marked done."
            : AlertPlan.BillingStopped(item, nextDate) ? "This is the last unpaid renewal."
            : $"Next renewal stays {nextDate:ddd dd MMM yyyy}.";
        body.Children.Add(Hint($"{next} The plan price doesn’t change. Recorded in History as confirmed."));
        var error = Small("", 11, "ErrorText"); error.TextWrapping = TextWrapping.Wrap; body.Children.Add(error);
        amount.TextChanged += (_, _) => error.Text = "";
        body.Children.Add(DialogActions("Cancel", "Mark paid", "GoldButton", () =>
        {
            error.Text = "";
            decimal? paid = null;
            if (!string.IsNullOrWhiteSpace(amount.Text))
            {
                if (!decimal.TryParse(amount.Text, NumberStyles.Number, CultureInfo.CurrentCulture, out var value) || value < 0) { error.Text = "Enter a non-negative amount."; amount.Focus(); return false; }
                if (!SubscriptionLedger.ValidAmount(value)) { error.Text = "Amount too large. Check the price."; amount.Focus(); return false; }
                paid = value;
            }
            var code = currency.Text.Trim().ToUpperInvariant();
            if (code.Length != 3 || !code.All(c => c is >= 'A' and <= 'Z')) { error.Text = "Use a three-letter currency code."; currency.Focus(); return false; }
            if (!QuickAddWindow.TryReadPickerDate(date, out var day) || day is not { } paidDay || paidDay > DateTime.Today) { error.Text = "Choose the payment date, up to today."; date.Focus(); return false; }
            var at = paidDay.Date == DateTime.Today ? DateTime.Now : paidDay.Date.AddHours(12);
            return ChangeSubscription(item, copy => SubscriptionLedger.MarkPaid(copy, at, paid, code), null);
        }));
        ShowSubscriptionDialog(body, amount);
    }

    internal void OpenMarkCancelled(ReminderItem item)
    {
        var body = DialogBody($"Mark {item.Title} as cancelled", "");
        var from = item.CancelAt is { } cancel && cancel.Date >= DateTime.Today ? cancel.Date : DateTime.Today;
        var date = new DatePicker { Style = (Style)FindResource("GlassDatePicker"), Height = 30, SelectedDate = from, SelectedDateFormat = DatePickerFormat.Short, DisplayDateStart = new DateTime(1900, 1, 1), DisplayDateEnd = new DateTime(2099, 12, 31) };
        AutomationProperties.SetName(date, "Billing stops on"); DateEntryGuard.Attach(date);
        body.Children.Add(DialogField("Billing stops on", date));
        body.Children.Add(Hint("Renewals from this date leave totals and Upcoming, and their alerts stop. Payment history stays. Dayframe doesn’t contact the provider."));
        var error = Small("", 11, "ErrorText"); body.Children.Add(error);
        body.Children.Add(DialogActions("Keep active", "Mark cancelled", "DangerButton", () =>
        {
            error.Text = "";
            if (!QuickAddWindow.TryReadPickerDate(date, out var day) || day is not { } stop) { error.Text = "Choose a valid date."; date.Focus(); return false; }
            return ChangeSubscription(item, copy => SubscriptionLedger.SetBilling(copy, BillingStatus.Cancelled, stop), $"{item.Title} marked cancelled from {stop:dd MMM}.");
        }));
        ShowSubscriptionDialog(body, date);
    }

    private StackPanel DialogBody(string title, string subtitle)
    {
        var body = new StackPanel();
        body.Children.Add(Small(title, 13, "Cream", FontWeights.SemiBold));
        if (subtitle.Length > 0) body.Children.Add(Small(subtitle, 10.5, "Muted"));
        return body;
    }

    private UIElement DialogField(string label, UIElement control)
    {
        var grid = new Grid { Margin = new Thickness(0, 7, 0, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(92) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        var l = Small(label, 11, "SoftCream"); l.VerticalAlignment = VerticalAlignment.Center; grid.Children.Add(l);
        Grid.SetColumn(control, 1); grid.Children.Add(control);
        return grid;
    }

    private TextBlock Hint(string text) { var t = Small(text, 10.3, "Muted"); t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(0, 7, 0, 4); return t; }

    private UIElement DialogActions(string cancel, string confirm, string confirmStyle, Func<bool> onConfirm)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 4, 0, 0) };
        var no = new Button { Content = cancel, Style = (Style)FindResource("FlatButton"), Height = 30, Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(0, 0, 6, 0), IsCancel = true };
        no.Click += (_, _) => CloseSubscriptionDialog();
        var yes = new Button { Content = confirm, Style = (Style)FindResource(confirmStyle), Height = 30, Padding = new Thickness(12, 0, 12, 0), IsDefault = true };
        yes.Click += (_, _) =>
        {
            HideToast(null, EventArgs.Empty);
            if (onConfirm()) CloseSubscriptionDialog();
        };
        row.Children.Add(no); row.Children.Add(yes);
        return row;
    }

    private void ShowSubscriptionDialog(StackPanel body, UIElement focus)
    {
        HideToast(null, EventArgs.Empty);
        SubscriptionDialog.Child = body;
        SubscriptionOverlay.Visibility = Visibility.Visible;
        Dispatcher.BeginInvoke(() => focus.Focus(), DispatcherPriority.Input);
    }

    internal bool SubscriptionDialogOpen => SubscriptionOverlay.Visibility == Visibility.Visible;

    internal void CloseSubscriptionDialog()
    {
        SubscriptionOverlay.Visibility = Visibility.Collapsed;
        SubscriptionDialog.Child = null;
    }

    /// <summary>Applies a change through the same save-or-rollback path as reminder cards.</summary>
    private bool ChangeSubscription(ReminderItem item, Action<ReminderItem> edit, string? toast)
    {
        var index = _state.Reminders.IndexOf(item);
        if (index < 0) return false;
        var copy = item.Copy();
        edit(copy);
        _state.Reminders[index] = copy;
        try { _save(); }
        catch (Exception ex)
        {
            _state.Reminders[index] = item;
            ShowToast("Couldn’t save. Nothing changed. Try again.", failed: true);
            SubscriptionToastText.ToolTip = ex.Message;
            return false;
        }
        Refresh(); Changed?.Invoke();
        if (toast != null) ShowToast(toast);
        else
        {
            var summary = SubscriptionLedger.Build(_state.Reminders, DateTime.Now);
            var due = summary.Totals.Where(t => t.DueSoonCount > 0).Select(t => $"{SubscriptionLedger.Money(t.DueSoon, t.Currency)} {t.Currency}");
            ShowToast($"{copy.Title} marked paid. Next 30 days: {string.Join(" · ", due.DefaultIfEmpty("nothing due"))}");
        }
        return true;
    }

    private void ShowToast(string text, bool failed = false)
    {
        SubscriptionToastText.Text = (failed ? "⚠  " : "✓  ") + text;
        SubscriptionToastText.Foreground = Color(failed ? "ErrorText" : "Cream");
        SubscriptionToastText.ToolTip = text;
        SubscriptionToast.Visibility = Visibility.Visible;
        _toastTimer.Stop();
        _toastTimer.Tick -= HideToast; _toastTimer.Tick += HideToast;
        _toastTimer.Start();
    }

    private void HideToast(object? sender, EventArgs e) { _toastTimer.Stop(); SubscriptionToast.Visibility = Visibility.Collapsed; }

    // ---- Small building blocks ----

    private static decimal SafeTimes(decimal amount, int count) { try { return amount * count; } catch (OverflowException) { return decimal.MaxValue; } }

    private TextBlock Small(string text, double size, string color = "Cream", FontWeight? weight = null) =>
        new() { Text = text, FontSize = size, Foreground = Color(color), FontWeight = weight ?? FontWeights.Normal, TextWrapping = TextWrapping.NoWrap };

    private Border Panel(UIElement child, Thickness padding, double top = 0) =>
        new() { Style = (Style)FindResource("IrisPanel"), CornerRadius = new CornerRadius(12), Padding = padding, Margin = new Thickness(0, top, 0, 0), Child = child };

    private Border Pill(string text, string bg, string fg, string edge) => new()
    {
        Background = Hex(bg), BorderBrush = Hex(edge), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6),
        Padding = new Thickness(5, 0, 5, 1), VerticalAlignment = VerticalAlignment.Center,
        Child = new TextBlock { Text = text, FontSize = 9.8, FontWeight = FontWeights.SemiBold, Foreground = Hex(fg) }
    };

    private static Border Dot(string color) => new() { Width = 8, Height = 8, CornerRadius = new CornerRadius(4), Background = Hex(color), VerticalAlignment = VerticalAlignment.Center };

    private Button Link(string text, Action action)
    {
        var link = new Button { Content = text, Style = (Style)FindResource("TodayLinkButton"), VerticalAlignment = VerticalAlignment.Center };
        link.Click += (_, _) => action();
        return link;
    }

    private System.Windows.Shapes.Path KindIcon(ReminderKind kind, double size) => new()
    {
        Data = Geometry.Parse("M4,15 V4 Q4,3 5,3 H19 Q20,3 20,4 V15 M3,15 H21 L23,19 H1 Z"),
        Width = size + 1, Height = size, Stretch = Stretch.Uniform, Stroke = Hex("#AA4C12"), StrokeThickness = 1.65,
        StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
        VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center
    };
}
