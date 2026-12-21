using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Brushes = System.Windows.Media.Brushes;
using Button = System.Windows.Controls.Button;

namespace Dayframe;

public partial class ReminderWorkspace : System.Windows.Controls.UserControl
{
    private readonly AppState _state;
    private readonly Action _save;
    private string _filter = "Upcoming";
    private bool _calendarMode;
    private bool _compactLayout = true;
    private DateTime _month = new(DateTime.Today.Year, DateTime.Today.Month, 1);
    private DateTime _selectedDate = DateTime.Today;
    public event Action? Changed;
    internal event Action<DateTime, ActivityEntry?, bool>? ActivityRequested;

    internal void SelectDay(DateTime day)
    {
        _selectedDate = day.Date;
        _month = ActivityLog.MonthStart(day);
    }

    public ReminderWorkspace(AppState state, Action save)
    {
        _state = state;
        _save = save;
        InitializeComponent();
        LogActivity.Click += (_, _) => ActivityRequested?.Invoke(_selectedDate, null, false);
        ActivityStats.Click += (_, _) => ActivityRequested?.Invoke(_month, null, true);
        SizeChanged += (_, _) =>
        {
            var compact = ActualHeight < 520;
            if (_compactLayout != compact) { _compactLayout = compact; Refresh(); }
            else if (CalendarPage.Visibility == Visibility.Visible) RenderCalendar();
        };
        Refresh();
    }

    private Brush Color(string resource) => (Brush)FindResource(resource);
    private TextBlock Text(string text, double size = 12, string color = "Cream") => new()
    { Text = text, FontSize = size, Foreground = Color(color), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) };
    private Button ActionButton(string title, Action action, string style = "FlatButton")
    {
        var button = new Button { Content = title, Style = (Style)FindResource(style), MinHeight = 30, Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 6, 6) };
        button.Click += (_, _) => action();
        return button;
    }

    public void ShowCalendar(bool calendar)
    {
        _calendarMode = calendar;
        ActivityActions.Visibility = calendar ? Visibility.Visible : Visibility.Collapsed;
        AddButton.Content = calendar ? "+ Reminder" : "+ Add";
        AddButton.Padding = calendar ? new Thickness(9, 2, 9, 2) : new Thickness(12, 5, 12, 5);
        var subscriptions = !calendar && _state.ReminderPage == "Subscriptions";
        SearchToggle.Visibility = calendar || subscriptions ? Visibility.Collapsed : Visibility.Visible;
        PageTitle.Foreground = Color(calendar ? "HeadingWhite" : "Cream");
        PageTitle.Visibility = calendar ? Visibility.Visible : Visibility.Collapsed;
        PageSwitch.Visibility = calendar ? Visibility.Collapsed : Visibility.Visible;
        _switching = true;
        (subscriptions ? SubscriptionsSwitch : RemindersSwitch).IsChecked = true;
        _switching = false;
        ReminderPage.Visibility = calendar || subscriptions ? Visibility.Collapsed : Visibility.Visible;
        SubscriptionPage.Visibility = subscriptions ? Visibility.Visible : Visibility.Collapsed;
        if (!subscriptions) CloseSubscriptionDialog();
        AddButton.ToolTip = subscriptions ? "Add a subscription" : "Add a reminder";
        CalendarPage.Visibility = calendar ? Visibility.Visible : Visibility.Collapsed;
        PageTitle.Text = calendar ? "Calendar" : "Reminders";
        Refresh();
    }

    public void Refresh()
    {
        if (ReminderCards == null) return;
        var now = DateTime.Now;
        var active = _state.Reminders.Where(i => i.Enabled && !i.Completed).ToList();
        var attention = active.Count(i => ReminderSchedule.NeedsAttention(i, now));
        var soon = active.Count(i => i.DueAt >= now && i.DueAt < now.AddDays(7));
        AttentionCount.Text = attention.ToString();
        AttentionBadge.Visibility = attention == 0 ? Visibility.Collapsed : Visibility.Visible;
        AttentionFilter.ToolTip = $"{attention} need attention · {soon} due within 7 days";
        AutomationProperties.SetName(AttentionFilter, $"Attention, {attention} reminders");
        UpcomingFilter.ToolTip = $"{soon} due within 7 days. Reminders stay active in the tray.";
        foreach (var (button, key) in new[] { (UpcomingFilter, "Upcoming"), (AttentionFilter, "Attention"), (AllFilter, "All") })
        {
            button.BorderBrush = Color("GlassEdge");
            button.Background = Color(key == _filter ? "IrisSelection" : "GlassFill");
            button.FontWeight = key == _filter ? FontWeights.SemiBold : FontWeights.Medium;
            button.Foreground = Color("Cream");
        }
        ReminderCards.Children.Clear();
        if (SubscriptionPage.Visibility == Visibility.Visible) RenderSubscriptions();
        var query = SearchBox.Text.Trim();
        var items = _state.Reminders.Where(i => (query.Length == 0 || (i.Title + " " + i.KindLabel + " " + i.Notes).Contains(query, StringComparison.CurrentCultureIgnoreCase)) &&
            (_filter == "All" || (_filter == "Attention" ? ReminderSchedule.NeedsAttention(i, now) : i.Enabled && !i.Completed)))
            .OrderBy(i => i.Completed || !i.Enabled).ThenByDescending(i => ReminderSchedule.NeedsAttention(i, now)).ThenBy(i => i.DueAt).ToList();
        if (items.Count > 0)
        {
            var tiles = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2 };
            foreach (var item in items) tiles.Children.Add(Card(item));
            ReminderCards.Children.Add(tiles);
        }
        if (items.Count == 0)
        {
            var empty = new StackPanel { Margin = new Thickness(0, 2, 3, 4) };
            if (_state.Reminders.Count == 0 && !_compactLayout) empty.Children.Add(new ReminderIllustration { Height = 56, Margin = new Thickness(0, 0, 0, 4) });
            var title = Text(_state.Reminders.Count == 0 ? "Keep the little things in view." : "Nothing here right now.", 17);
            title.TextAlignment = TextAlignment.Center; title.FontWeight = FontWeights.Medium; title.Margin = new Thickness(0, 0, 0, 8); empty.Children.Add(title);
            var detail = Text(_state.Reminders.Count == 0 ? "Choose a template to get started." : "Try another filter or add a reminder.", 12, "SoftCream");
            detail.TextAlignment = TextAlignment.Center; detail.LineHeight = 17; detail.Margin = new Thickness(2, 0, 2, 10); empty.Children.Add(detail);
            if (_state.Reminders.Count == 0)
            {
                var templates = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2 };
                foreach (var (kind, label) in new[] { (ReminderKind.Subscription, "Subscription renewal"), (ReminderKind.OilChange, "Oil change / service"), (ReminderKind.CreditCard, "Credit card payment"), (ReminderKind.Invoice, "Submit an invoice"), (ReminderKind.Birthday, "Birthday / anniversary"), (ReminderKind.Bill, "Bill / waste fee") })
                {
                    var choice = ActionButton(label, () => Edit(null, kind)); choice.Height = 44; choice.Padding = new Thickness(7, 4, 7, 4); choice.Margin = new Thickness(2, 0, 2, 6);
                    choice.Content = new TextBlock { Text = "+  " + label, FontSize = 12, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap };
                    templates.Children.Add(choice);
                }
                empty.Children.Add(templates);
            }
            ReminderCards.Children.Add(empty);
        }
        RenderCalendar();
    }

    private Border Card(ReminderItem item)
    {
        var now = DateTime.Now;
        var urgent = ReminderSchedule.NeedsAttention(item, now);
        var content = new StackPanel();
        TextBlock Line(string value, double size, string color = "Cream")
        {
            var text = Text(value, size, color);
            text.TextWrapping = TextWrapping.NoWrap; text.TextTrimming = TextTrimming.CharacterEllipsis;
            text.Margin = new Thickness(0); text.ToolTip = value;
            return text;
        }
        var (path, ink) = item.Kind switch
        {
            ReminderKind.CreditCard or ReminderKind.Bill => ("M2,4 H20 Q22,4 22,6 V17 Q22,19 20,19 H3 Q1,19 1,17 V6 Q1,4 2,4 Z M1,9 H22 M5,15 H10", "#7733AD"),
            ReminderKind.Subscription => ("M4,15 V4 Q4,3 5,3 H19 Q20,3 20,4 V15 M3,15 H21 L23,19 H1 Z", "#AA4C12"),
            ReminderKind.OilChange => ("M2,17 V11 L5,5 H19 L22,11 V17 H2 Z M3,11 H21 M5,14 H7 M17,14 H19 M5,17 V20 M19,17 V20", "#225ACA"),
            ReminderKind.Invoice => ("M5,2 H16 L20,6 V21 H5 Z M9,9 H16 M9,13 H16 M9,17 H13", "#6353B0"),
            ReminderKind.Birthday or ReminderKind.Anniversary or ReminderKind.Ceremony => ("M2,8 H22 V12 H2 Z M4,12 V21 H20 V12 M12,8 V21 M12,8 C1,8 3,-4 12,8 C21,-4 23,8 12,8", "#18795C"),
            _ => ("M3,17 Q6,15 6,10 A6,6 0 1 1 18,10 Q18,15 21,17 Z M10,20 Q12,23 14,20 M12,2 V4", "#5942A2")
        };
        content.Children.Add(new System.Windows.Shapes.Path { Data = Geometry.Parse(path), Width = 22, Height = 19,
            Stroke = (Brush)new BrushConverter().ConvertFromString(ink)!, StrokeThickness = 1.65, Stretch = Stretch.Uniform,
            StrokeLineJoin = PenLineJoin.Round, StrokeEndLineCap = PenLineCap.Round, StrokeStartLineCap = PenLineCap.Round,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Left, Margin = new Thickness(0,1,0,4), ToolTip = item.KindLabel });
        var title = Line(item.Title, 14); title.FontWeight = FontWeights.SemiBold; title.Margin = new Thickness(0, 0, 0, 1); content.Children.Add(title);
        // One rule for every surface: a passed or already-cancelled deadline is not shown, and nothing
        // from a billing stop onward is presented as a renewal.
        var activeCancel = ReminderSchedule.ActiveCancelAt(item, now);
        var stopped = ReminderSchedule.RenewalsStopped(item);
        bool showCancel = !stopped && activeCancel != null && item.Enabled && !item.Completed && !(item.SnoozeUntil > now) &&
            (activeCancel > now || activeCancel >= item.DueAt || item.DueAt > now);
        bool overdue = !stopped && item.Enabled && !item.Completed && !(item.SnoozeUntil > now) && item.DueAt < now;
        var fullStatus = ReminderSchedule.Status(item, now);
        var shortStatus = fullStatus switch
        {
            "Coming up · reminder active" => $"Due in {(item.DueAt.Date - now.Date).Days} days",
            "Cancellation deadline reached" => "Cancel deadline due",
            "Service mileage reached" => "Service mileage due",
            _ when fullStatus.StartsWith("Snoozed until", StringComparison.Ordinal) => $"Snoozed · {item.SnoozeUntil:dd MMM}",
            _ => fullStatus
        };
        if (showCancel && activeCancel > now)
            shortStatus = $"Cancel by {activeCancel:dd MMM}" + (activeCancel.Value.Year == now.Year ? "" : $" {activeCancel:yy}");
        // Before its first alert, a smart reminder shows when it will next alert rather than each moment.
        else if (!urgent && !stopped && item.Enabled && !item.Completed && !(item.SnoozeUntil > now) && AlertPlan.IsSmart(item) &&
                 AlertPlan.Upcoming(item, now, 1).FirstOrDefault() is { } next)
            shortStatus = $"Next alert {next.At:dd MMM}";
        var status = Line(shortStatus, 12, urgent ? "ErrorText" : "Gold");
        if (showCancel && activeCancel > now) status.Foreground = Brushes.SaddleBrown;
        status.ToolTip = fullStatus;
        if (showCancel) content.Children.Add(status);
        var date = item.DueAt.ToString(item.DueAt.Year == now.Year ? "dd MMM · HH:mm" : "dd MMM yy · HH:mm");
        if (stopped) content.Children.Add(Line("No more renewals", 12, "Muted"));
        else content.Children.Add(Line(showCancel ? (overdue ? "Overdue " : "Renews ") + item.DueAt.ToString("dd MMM yy") : date, 12, overdue && showCancel ? "ErrorText" : "Cream"));
        if (!showCancel) content.Children.Add(status);
        if (item.Kind == ReminderKind.OilChange && item.NextServiceKm.HasValue)
            content.Children.Add(Line($"{item.NextServiceKm:N0} km", 12));
        else if (item.Amount.HasValue) content.Children.Add(Line(item.AmountLabel, 11.5));
        else if (item.Repeat != RepeatUnit.None) content.Children.Add(Line(item.RepeatLabel, 11.5, "Muted"));
        var description = stopped ? item.KindLabel : $"{item.KindLabel} · {item.DueAt:dd MMM yyyy, HH:mm}";
        var body = new Button { Content = content, Style = (Style)FindResource("ReminderTileButton"), Background = Color("IrisCard"), BorderBrush = overdue ? Brushes.IndianRed : Color("GlassEdge"), ToolTip = $"{item.Title}\n{description}\n{fullStatus}\nClick to view or edit details." };
        AutomationProperties.SetName(body, $"View or edit {item.Title}, {fullStatus}" + (stopped ? "" : $", due {item.DueAt:D}"));
        body.Click += (_, _) => Edit(item);
        var more = new Button { Content = "⋯", Style = (Style)FindResource("FlatButton"), Width = 26, Height = 24, Padding = new Thickness(0), FontSize = 16, HorizontalAlignment = System.Windows.HorizontalAlignment.Right, VerticalAlignment = System.Windows.VerticalAlignment.Top, Margin = new Thickness(0, 3, 4, 0), ToolTip = "Reminder actions" };
        AutomationProperties.SetName(more, $"Actions for {item.Title}");
        var menu = CreateActionsMenu(item); body.ContextMenu = menu;
        more.Click += (_, _) => { menu.PlacementTarget = more; menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom; menu.IsOpen = true; };
        var grid = new Grid(); grid.Children.Add(body); grid.Children.Add(more);
        if (urgent && item.Kind is ReminderKind.CreditCard or ReminderKind.Bill or ReminderKind.Invoice)
        {
            var quick = new Button { Content = item.Kind == ReminderKind.Invoice ? "Submitted" : "Mark paid",
                Style = (Style)FindResource("GoldButton"), Background = Color("IrisSelection"), FontSize = 11.5,
                Height = 24, Padding = new Thickness(0), Margin = new Thickness(8,0,8,7), VerticalAlignment = VerticalAlignment.Bottom };
            AutomationProperties.SetName(quick, $"{quick.Content} · {item.Title}");
            quick.Click += (_, _) => Complete(item);
            grid.Children.Add(quick);
        }
        return new Border { Child = grid, Height = _state.Comfortable ? 156 : 136, Margin = new Thickness(0, 0, 6, 7) };
    }

    public void ToggleSearch(bool open)
    {
        if (open && SubscriptionPage.Visibility == Visibility.Visible) return;
        SearchBar.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        SearchToggle.Background = Color(open ? "IrisSelection" : "GlassFill");
        if (open) { SearchBox.Focus(); SearchBox.SelectAll(); }
        else { SearchBox.Clear(); SearchToggle.Focus(); }
    }
    private void SearchToggle_Click(object sender, RoutedEventArgs e) => ToggleSearch(!SearchBar.IsVisible);
    protected override void OnPreviewKeyDown(System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Escape && SubscriptionDialogOpen)
        { CloseSubscriptionDialog(); e.Handled = true; return; }
        if (e.Key == System.Windows.Input.Key.Escape && SearchBar.IsVisible)
        { ToggleSearch(false); e.Handled = true; return; }
        base.OnPreviewKeyDown(e);
    }

    public void Edit(ReminderItem? item, ReminderKind kind = ReminderKind.Other, bool service = false)
    {
        var editor = new ReminderEditorWindow(item, kind, _calendarMode ? _selectedDate : DateTime.Today, service,
            presets: _state.AlertPresets, savePreset: SavePreset) { Owner = Window.GetWindow(this) };
        if (editor.ShowDialog() != true) return;
        var index = item == null ? -1 : _state.Reminders.IndexOf(item);
        if (index < 0) { SubscriptionLedger.PrepareNew(editor.Result); _state.Reminders.Add(editor.Result); } else _state.Reminders[index] = editor.Result;
        Persist(() =>
        {
            if (index < 0) _state.Reminders.Remove(editor.Result);
            else _state.Reminders[index] = item!;
        });
    }

    private bool SavePreset(AlertPreset preset)
    {
        var index = _state.AlertPresets.FindIndex(p => p.Kind == preset.Kind);
        var previous = index >= 0 ? _state.AlertPresets[index] : null;
        if (index >= 0) _state.AlertPresets[index] = preset; else _state.AlertPresets.Add(preset);
        try { _save(); return true; }
        catch
        {
            if (previous != null) _state.AlertPresets[index] = previous; else _state.AlertPresets.Remove(preset);
            return false;
        }
    }

    private void Complete(ReminderItem item)
    {
        if (!ReminderSchedule.CanComplete(item)) return;
        if (item.Kind == ReminderKind.OilChange) { Edit(item, service: true); return; }
        if (item.Kind == ReminderKind.Subscription && item.Amount is { } price && !SubscriptionLedger.ValidAmount(price))
        {
            Edit(item);
            return;
        }
        Change(item, copy => ReminderSchedule.Complete(copy, DateTime.Now));
    }

    private ContextMenu CreateActionsMenu(ReminderItem item)
    {
        var menu = new ContextMenu();
        void Add(string label, Action action) { var option = new MenuItem { Header = label }; option.Click += (_, _) => action(); menu.Items.Add(option); }
        if (ReminderSchedule.CanComplete(item))
        {
            Add(item.Kind == ReminderKind.OilChange ? "Log oil change" : item.Kind is ReminderKind.CreditCard or ReminderKind.Bill ? "Mark paid" : item.Kind == ReminderKind.Invoice ? "Submitted" : "Done", () => Complete(item));
            var snooze = new MenuItem { Header = "Snooze" };
            foreach (var (label, days) in new[] { ("In 1 hour", 0), ("Tomorrow at 09:00", 1), ("In 3 days at 09:00", 3) })
            {
                var option = new MenuItem { Header = label };
                option.Click += (_, _) => Change(item, copy => copy.SnoozeUntil = days == 0 ? DateTime.Now.AddHours(1) : DateTime.Today.AddDays(days).AddHours(9));
                snooze.Items.Add(option);
            }
            menu.Items.Add(snooze);
        }
        Add("View / edit details", () => Edit(item));
        menu.Items.Add(new Separator());
        Add(item.Enabled ? "Pause reminders" : "Resume reminders", () => Change(item, copy => ReminderSchedule.SetEnabled(copy, !copy.Enabled, DateTime.Now)));
        if (item.Completed) Add("Reopen", () => Change(item, copy => { copy.Completed = false; copy.LastNotificationKey = ""; }));
        if (item.SnoozeUntil != null) Add("Clear snooze", () => Change(item, copy => copy.SnoozeUntil = null));
        Add($"History ({item.History.Count})", () => ShowHistory(item));
        Add("Delete…", () =>
        {
            if (MessageBox.Show(Window.GetWindow(this), $"Delete ‘{item.Title}’ and its completion history?", "Delete reminder", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            {
                int index = _state.Reminders.IndexOf(item);
                if (index < 0) return;
                _state.Reminders.RemoveAt(index);
                Persist(() => _state.Reminders.Insert(index, item));
            }
        });
        return menu;
    }

    private void ShowHistory(ReminderItem item)
    {
        var list = new StackPanel { Margin = new Thickness(18) };
        list.Children.Add(Text(item.Title, 21));
        list.Children.Add(Text("COMPLETION HISTORY", 10.5, "Gold"));
        if (item.History.Count == 0) list.Children.Add(Text("No completed entries yet.", 13, "Muted"));
        foreach (var record in item.History.OrderByDescending(h => h.CompletedAt))
            list.Children.Add(Text($"Completed {record.CompletedAt:dd MMM yyyy, HH:mm}\nScheduled {record.DueAt:dd MMM yyyy, HH:mm}" + (record.Amount is { } amount ? $" · {amount:N0} {record.Currency}" : "") + (record.OdometerKm is { } km ? $" · {km:N0} km" : ""), 13));
        new Window { Owner = Window.GetWindow(this), Title = "Reminder history", Content = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, Width = 420, Height = 460, Background = Color("DialogBackdrop"), ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.CenterOwner }.ShowDialog();
    }

    private void Change(ReminderItem item, Action<ReminderItem> edit)
    {
        int index = _state.Reminders.IndexOf(item);
        if (index < 0) return;
        var copy = item.Copy();
        edit(copy);
        _state.Reminders[index] = copy;
        Persist(() => _state.Reminders[index] = item);
    }

    private void Persist(Action rollback)
    {
        try { _save(); }
        catch (Exception ex)
        {
            rollback();
            Refresh();
            MessageBox.Show(Window.GetWindow(this), "Could not save this change. The previous reminder was kept.\n\n" + ex.Message,
                "Dayframe save failed", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        Refresh(); Changed?.Invoke();
    }
    private void Add_Click(object sender, RoutedEventArgs e) => Edit(null, SubscriptionPage.Visibility == Visibility.Visible ? ReminderKind.Subscription : ReminderKind.Other);
    private void Filter_Click(object sender, RoutedEventArgs e) { _filter = (string)((Button)sender).Tag; Refresh(); }
    private void Search_Changed(object sender, TextChangedEventArgs e) { if (IsInitialized) Refresh(); }
    private void PreviousMonth_Click(object sender, RoutedEventArgs e) { if (_month.Year > 1900) SelectDay(_month.AddMonths(-1)); RenderCalendar(); }
    private void NextMonth_Click(object sender, RoutedEventArgs e) { if (_month.Year < 9998) SelectDay(_month.AddMonths(1)); RenderCalendar(); }
    private void Today_Click(object sender, RoutedEventArgs e) { _selectedDate = DateTime.Today; _month = new(_selectedDate.Year, _selectedDate.Month, 1); RenderCalendar(); }

    private void RenderCalendar()
    {
        if (!_calendarMode) return;
        MonthTitle.Text = _month.ToString("MMMM yyyy", CultureInfo.CurrentCulture);
        CalendarDays.Children.Clear();
        var start = _month.AddDays(-(((int)_month.DayOfWeek + 6) % 7));
        var events = _state.Reminders.SelectMany(i => ReminderSchedule.InRange(i, start, start.AddDays(42))).ToList();
        var activities = _state.Activities.Where(x => x.Intersects(start, start.AddDays(42))).ToArray();
        var compact = ActualHeight < 630;
        var today = DateTime.Today;
        for (var i = 0; i < 42; i++)
        {
            var day = start.AddDays(i);
            var entries = events.Where(e => e.At.Date == day.Date).ToList();
            var text = new StackPanel();
            text.Children.Add(new TextBlock { Text = day.Day.ToString(), HorizontalAlignment = System.Windows.HorizontalAlignment.Center, FontSize = 13 });
            if (compact)
                text.Children.Add(new Border { Height = 6, Child = new System.Windows.Shapes.Ellipse { Width = 4, Height = 4, Fill = null, Visibility = entries.Count > 0 ? Visibility.Visible : Visibility.Hidden } });
            else
                text.Children.Add(new TextBlock { Text = entries.Count > 0 ? entries.Count + (entries.Count == 1 ? " item" : " items") : " ", HorizontalAlignment = System.Windows.HorizontalAlignment.Center, FontSize = 9.5 });
            var button = new Button { Content = text, Style = (Style)FindResource("CalendarGlassButton"), Padding = new Thickness(0, compact ? 1 : 2, 0, compact ? 1 : 2), Margin = new Thickness(1), Height = compact ? 28 : 43,
                Background = Color(day == _selectedDate.Date ? "SelectedGlass" : "CalendarLens"), BorderBrush = Color(day == _selectedDate.Date ? "Gold" : day == DateTime.Today ? "Muted" : "CalendarEdge"),
                Foreground = Color(day.Month == _month.Month ? "Cream" : "Muted"), ToolTip = $"{day:dddd, dd MMMM yyyy}" + (entries.Count > 0 ? "\n" + string.Join("\n", entries.Select(e => e.Label)) : "\nNo reminders") };
            var stage = entries.Select(entry => ReminderSchedule.CalendarRenewalStage(entry, today)).DefaultIfEmpty(RenewalStage.None).Max();
            var label = ApplyRenewalColor(button, stage);
            if (compact && text.Children[1] is Border { Child: System.Windows.Shapes.Ellipse dot })
                dot.Fill = stage >= RenewalStage.Due ? Brushes.White : Color("Gold");
            if (label.Length > 0)
            {
                button.ToolTip = $"{label}\n{button.ToolTip}";
                if (day == _selectedDate.Date) button.BorderThickness = new Thickness(2);
            }
            var logs = activities.Where(x => x.Intersects(day, day.AddDays(1))).ToArray();
            var accessible = $"{day:D}, {entries.Count} reminders {label}".TrimEnd();
            if (logs.Length > 0)
            {
                var markers = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, HorizontalAlignment = System.Windows.HorizontalAlignment.Center };
                var existing = text.Children[1];
                text.Children.RemoveAt(1);
                if (entries.Count > 0) markers.Children.Add(existing);
                markers.Children.Add(new Border { Width = 11, Height = 4, CornerRadius = new CornerRadius(2),
                    Margin = new Thickness(2, 1, 2, 1), Background = stage >= RenewalStage.Due ? Brushes.White : Brushes.Teal });
                text.Children.Add(markers);
                accessible += $", {logs.Length} logged";
                button.ToolTip += "\n" + string.Join("\n", logs.Select(x => $"{x.Name} · {ActivityLog.Duration(x.MinutesIn(day, day.AddDays(1)))}"));
            }
            AutomationProperties.SetName(button, accessible);
            button.Click += (_, _) => { _selectedDate = day; RenderCalendar(); };
            CalendarDays.Children.Add(button);
        }
        DayAgenda.Children.Clear();
        DayAgenda.Children.Add(Text(_selectedDate.ToString("dddd, dd MMMM"), 16));
        var agenda = _state.Reminders.SelectMany(i => ReminderSchedule.InRange(i, _selectedDate.Date, _selectedDate.Date.AddDays(1))).OrderBy(e => e.At).ToList();
        var logged = _state.Activities.Where(x => x.Intersects(_selectedDate, _selectedDate.AddDays(1))).OrderBy(x => x.Start).ToArray();
        foreach (var item in logged)
        {
            var duration = ActivityLog.Duration(item.MinutesIn(_selectedDate, _selectedDate.AddDays(1)));
            var from = item.Start.Date < _selectedDate ? "00:00" : item.Start.ToString("HH:mm");
            var to = item.End.Date > _selectedDate ? "24:00" : item.End.ToString("HH:mm");
            var caption = $"{from}–{to}  ·  {item.Name}  ·  {duration}";
            var action = ActionButton(caption, () => ActivityRequested?.Invoke(_selectedDate, item, false));
            action.Background = Brushes.PaleTurquoise;
            action.Content = new TextBlock { Text = caption, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis };
            action.ToolTip = $"Edit activity · {caption}" + (item.Feeling == null ? "" : $" · {item.Feeling}");
            AutomationProperties.SetName(action, action.ToolTip.ToString());
            DayAgenda.Children.Add(action);
        }
        if (agenda.Count == 0 && logged.Length == 0) DayAgenda.Children.Add(Text("A little breathing room. No reminders scheduled.", 12, "Muted"));
        foreach (var entry in agenda)
        {
            var caption = $"{entry.At:HH:mm}  ·  {entry.Label}";
            var stage = ReminderSchedule.CalendarRenewalStage(entry, today);
            if (stage != RenewalStage.None) caption += $"  ·  {RenewalAppearance(stage).Label}";
            var action = ActionButton(caption, () => Edit(entry.Item));
            action.Content = new TextBlock { Text = caption, TextWrapping = TextWrapping.Wrap };
            action.HorizontalContentAlignment = System.Windows.HorizontalAlignment.Left;
            DayAgenda.Children.Add(action);
        }
        DayAgenda.Children.Add(ActionButton("+ Reminder for this day", () => Edit(null), "GoldButton"));
    }

    private static (string Label, string Fill) RenewalAppearance(RenewalStage stage) => stage switch
    {
        RenewalStage.Scheduled => ("Renewal scheduled", "#AEE6BA"),
        RenewalStage.Reminder => ("Renewal reminder", "#FFE98A"),
        RenewalStage.Approaching => ("Renewal approaching", "#FFCA59"),
        RenewalStage.Imminent => ("Renewal soon", "#FFA45E"),
        RenewalStage.Due => ("Renewal due today", "#B01D38"),
        RenewalStage.Overdue => ("Renewal overdue", "#920C28"),
        _ => ("", "")
    };

    private string ApplyRenewalColor(Button button, RenewalStage stage)
    {
        if (stage == RenewalStage.None) return "";
        var (label, fill) = RenewalAppearance(stage);
        var brush = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(fill));
        button.Background = brush;
        button.Foreground = stage >= RenewalStage.Due ? Brushes.White : Color("Cream");
        if (stage == RenewalStage.Overdue && !_state.ReduceMotion && SystemParameters.ClientAreaAnimation)
        {
            var pulse = new ColorAnimation { To = System.Windows.Media.Color.FromRgb(198, 34, 58),
                Duration = TimeSpan.FromMilliseconds(850), AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever };
            brush.BeginAnimation(SolidColorBrush.ColorProperty, pulse);
        }
        return label;
    }
}
