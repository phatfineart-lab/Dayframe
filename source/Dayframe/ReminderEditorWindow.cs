using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Button = System.Windows.Controls.Button;
using CheckBox = System.Windows.Controls.CheckBox;
using ComboBox = System.Windows.Controls.ComboBox;
using TextBox = System.Windows.Controls.TextBox;
using Control = System.Windows.Controls.Control;
using ScrollBar = System.Windows.Controls.Primitives.ScrollBar;

namespace Dayframe;

public sealed class ReminderEditorWindow : Window
{
    private readonly ReminderItem? _original;
    private readonly bool _service;
    private readonly StackPanel _form = new();
    private readonly ComboBox _kind = new(), _repeat = new();
    private readonly TextBox _title = new(), _time = new(), _every = new(), _lead = new(), _amount = new(), _currency = new(), _currentKm = new(), _nextKm = new(), _intervalKm = new(), _notes = new();
    private readonly DatePicker _due = new(), _tracking = new(), _cancel = new();
    private readonly CheckBox _notify = new(), _blink = new();
    private readonly CheckBox _relativeCancel = new() { Content = "Move cancellation deadline with each renewal" };
    private readonly StackPanel _moneyGroup = new(), _subscriptionGroup = new(), _oilGroup = new();
    private readonly TextBlock _error = new(), _dueLabel = new(), _trackingLabel = new();
    // Alerts: Classic keeps the Phase 6 lead window; smart alerts use separate day moments.
    private readonly IReadOnlyList<AlertPreset>? _presets;
    private readonly Func<AlertPreset, bool>? _savePreset;
    private bool _smart;
    private List<int> _days = [];
    private readonly StackPanel _alertsBody = new() { Visibility = Visibility.Collapsed }, _classicPanel = new(), _smartPanel = new(), _preview = new();
    private readonly WrapPanel _chips = new() { Margin = new Thickness(0, 2, 0, 2) };
    private readonly TextBox _addDay = new(), _alertTime = new();
    private readonly CheckBox _onDue = new() { Content = "On the due date, at the deadline time" }, _repeatOverdue = new() { Content = "Remind once a day while overdue" };
    private readonly TextBlock _alertsSummary = new(), _alertsChevron = new(), _presetFeedback = new();
    private readonly Button _presetLink = new(), _useSmart = new();
    private readonly ComboBox _billing = new();
    private readonly DatePicker _billingDate = new();
    private readonly TextBlock _billingHint = new(), _billingDateLabel = new() { Text = "Billing stops on" };

    private BillingStatus? SelectedBilling => _billing.SelectedValue is BillingStatus status ? status : null;

    private void UpdateBilling()
    {
        var status = SelectedBilling;
        _billingHint.Visibility = status == null ? Visibility.Visible : Visibility.Collapsed;
        var dated = status is BillingStatus.Trial or BillingStatus.Paused or BillingStatus.Cancelled;
        _billingDate.Visibility = _billingDateLabel.Visibility = dated ? Visibility.Visible : Visibility.Collapsed;
        _billingDateLabel.Text = status == BillingStatus.Trial ? "Trial ends on" : "Billing stops on";
        AutomationProperties.SetName(_billingDate, _billingDateLabel.Text);
        if (dated && _billingDate.SelectedDate == null) _billingDate.SelectedDate = status == BillingStatus.Trial ? _due.SelectedDate : DateTime.Today;
    }
    public ReminderItem Result { get; private set; }
    public ReminderEditorWindow(ReminderItem? item, ReminderKind kind, DateTime selectedDate, bool service = false, ReminderItem? draft = null,
        IReadOnlyList<AlertPreset>? presets = null, Func<AlertPreset, bool>? savePreset = null)
    {
        _original = item;
        _service = service;
        _presets = presets;
        _savePreset = savePreset;
        Result = item?.Copy() ?? draft?.Copy() ?? new ReminderItem { Kind = kind, ScheduleStart = selectedDate.Date.AddHours(9) };
        Title = service ? "Log oil change" : item == null ? "Add reminder" : "Edit reminder";
        Width = 500; Height = 780; MinWidth = 420; MinHeight = 420;
        MaxHeight = Math.Max(420, SystemParameters.WorkArea.Height - 40);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Background = Resource("DialogBackdrop"); Foreground = Resource("Cream"); FontFamily = new System.Windows.Media.FontFamily("Segoe UI");
        var layout = new Grid { Margin = new Thickness(24, 22, 24, 22) };
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition());
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.Children.Add(new TextBlock { Text = Title, FontFamily = new System.Windows.Media.FontFamily("Georgia"), FontSize = 30, Margin = new Thickness(0, 0, 0, 16) });
        var scroll = new ScrollViewer { Content = _form, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        scroll.Resources.Add(typeof(ScrollBar), FindResource("DarkScrollBar"));
        Grid.SetRow(scroll, 1); layout.Children.Add(scroll);
        var footer = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
        _error.Foreground = Resource("ErrorText"); _error.TextWrapping = TextWrapping.Wrap; _error.Margin = new Thickness(0, 0, 0, 8);
        AutomationProperties.SetLiveSetting(_error, AutomationLiveSetting.Assertive);
        footer.Children.Add(_error);
        var actions = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, HorizontalAlignment = System.Windows.HorizontalAlignment.Right };
        var cancelButton = new Button { Content = "Cancel", IsCancel = true, Style = (Style)FindResource("FlatButton"), Margin = new Thickness(0, 0, 8, 0), MinHeight = 38 };
        var saveButton = new Button { Content = service ? "Save oil change" : "Save reminder", Style = (Style)FindResource("GoldButton"), MinHeight = 38 };
        saveButton.Click += (_, _) => Save(); actions.Children.Add(cancelButton); actions.Children.Add(saveButton); footer.Children.Add(actions);
        Grid.SetRow(footer, 2); layout.Children.Add(footer); Content = layout;

        Field(_form, "Notes (optional)", _notes); _notes.Text = Result.Notes; _notes.AcceptsReturn = true; _notes.TextWrapping = TextWrapping.Wrap; _notes.Height = 78; _notes.MaxLength = 2000;

        var kinds = Enum.GetValues<ReminderKind>().Select(k => new Choice<ReminderKind>(k, new ReminderItem { Kind = k }.KindLabel)).ToList();
        SetupCombo(_kind, kinds); _kind.SelectedValue = Result.Kind; _kind.IsEnabled = !service;
        Field(_form, "Type", _kind);
        Field(_form, "Name", _title); _title.MaxLength = 100; _title.Text = Result.Title;
        _dueLabel.Text = "Due date"; _due.SelectedDate = Result.DueAt.Date;
        _time.Text = Result.DueAt.ToString("HH:mm", CultureInfo.InvariantCulture); _time.MaxLength = 5;
        Pair(_form, (_dueLabel, _due), (new TextBlock { Text = "Time (24-hour)" }, _time), 128);
        SetupCombo(_repeat, Enum.GetValues<RepeatUnit>().Select(u => new Choice<RepeatUnit>(u, u == RepeatUnit.None ? "One time" : u.ToString())).ToList());
        _repeat.SelectedValue = Result.Repeat;
        _every.Text = Result.RepeatEvery.ToString(); _every.MaxLength = 3;
        Pair(_form, (new TextBlock { Text = "Repeat" }, _repeat), (new TextBlock { Text = "Every" }, _every), 128);
        _repeat.SelectionChanged += (_, _) => { _every.IsEnabled = SelectedRepeat != RepeatUnit.None; UpdateAlerts(); };
        _every.IsEnabled = SelectedRepeat != RepeatUnit.None;
        _lead.Text = Result.LeadDays.ToString(); _lead.MaxLength = 3;
        Hint(_form, "Unfinished entries stay overdue; Done advances one scheduled period.");
        Section(_moneyGroup, "AMOUNT"); Field(_moneyGroup, "Amount (optional)", _amount); _amount.Text = Result.Amount?.ToString("0.##", CultureInfo.CurrentCulture) ?? "";
        Field(_moneyGroup, "Currency code", _currency); _currency.Text = Result.Currency; _currency.MaxLength = 3; _form.Children.Add(_moneyGroup);
        Section(_subscriptionGroup, "SUBSCRIPTION");
        // Billing is separate from "Pause reminders": stopping alerts never means the plan was cancelled.
        SetupCombo(_billing, Enum.GetValues<BillingStatus>().Select(s => new Choice<BillingStatus>(s, s.ToString())).ToList());
        Field(_subscriptionGroup, "Billing status", _billing);
        if (Result.BillingStatus is { } billing) _billing.SelectedValue = billing;
        else if (Result.Enabled || item == null) _billing.SelectedValue = BillingStatus.Active;
        _billingHint.Text = "Billing not confirmed. Reminders were paused before Dayframe tracked billing; choose a status to include or exclude it from totals.";
        _billingHint.Foreground = Resource("ErrorText"); _billingHint.FontSize = 12; _billingHint.TextWrapping = TextWrapping.Wrap; _billingHint.Margin = new Thickness(0, 6, 6, 0);
        _subscriptionGroup.Children.Add(_billingHint);
        Field(_subscriptionGroup, _billingDateLabel, _billingDate);
        _billingDate.SelectedDate = Result.BillingStatus == BillingStatus.Trial ? Result.TrialEndsAt : Result.BillingStatusFrom;
        _billing.SelectionChanged += (_, _) => UpdateBilling();
        // The shared tracking picker is placed separately for either a start date or last oil change.
        _trackingLabel.Text = "Started on (optional)"; Field(_form, _trackingLabel, _tracking); _tracking.SelectedDate = Result.TrackingDate;
        Field(_subscriptionGroup, "Cancellation date (optional)", _cancel); _cancel.SelectedDate = Result.CancelAt?.Date;
        _relativeCancel.IsChecked = Result.CancelBeforeDays.HasValue;
        _subscriptionGroup.Children.Add(_relativeCancel);
        Hint(_subscriptionGroup, "Leave unchecked for a fixed date. Dayframe reminds you to cancel with the provider."); _form.Children.Add(_subscriptionGroup);
        Section(_oilGroup, service ? "SERVICE LOG" : "MILEAGE TRACKER");
        Field(_oilGroup, "Current odometer (km)", _currentKm); _currentKm.Text = Result.CurrentKm?.ToString() ?? "";
        Field(_oilGroup, "Next oil change at (km)", _nextKm); _nextKm.Text = Result.NextServiceKm?.ToString() ?? "";
        Field(_oilGroup, "Distance between changes (km, optional)", _intervalKm); _intervalKm.Text = Result.ServiceIntervalKm?.ToString() ?? "";
        Hint(_oilGroup, "Update the odometer here as you drive. Dayframe reminds you when the date OR mileage is reached."); _form.Children.Add(_oilGroup);
        Section(_form, "ALERTS");
        BuildAlerts();
        _kind.SelectionChanged += (_, _) => { if (_original == null) ApplyReminderTemplate(); UpdateFields(); UpdateAlerts(); };
        if (item == null && draft == null) ApplyReminderTemplate();
        if (service)
        {
            _tracking.SelectedDate = DateTime.Today;
            _due.SelectedDate = DateTime.Today.AddMonths(Result.Repeat == RepeatUnit.Monthly ? Result.RepeatEvery : 6);
            if (Result.ServiceIntervalKm is { } distance && Result.CurrentKm is { } km) _nextKm.Text = ((long)km + distance).ToString();
        }
        UpdateFields();
        UpdateBilling();
        UpdateAlerts();
        foreach (var box in new[] { _time, _every, _alertTime }) box.TextChanged += (_, _) => UpdateAlerts();
        foreach (var picker in new[] { _due, _cancel }) picker.SelectedDateChanged += (_, _) => UpdateAlerts();
        // Pickers whose typed text is validated on Save keep a rejected entry rejected.
        foreach (var picker in new[] { _due, _cancel, _billingDate }) DateEntryGuard.Attach(picker);
        foreach (var check in new[] { _onDue, _repeatOverdue, _notify, _blink, _relativeCancel }) check.Click += (_, _) => UpdateAlerts();
        Loaded += (_, _) => { if (item != null) _notes.Focus(); else _title.Focus(); };
    }

    private void BuildAlerts()
    {
        _smart = AlertPlan.IsSmart(Result);
        _days = AlertPlan.CleanDays(Result.AlertDays ?? [.. AlertPlan.DefaultDays]);
        var toggle = new Button { Style = (Style)FindResource("FlatButton"), MinHeight = 42, HorizontalContentAlignment = System.Windows.HorizontalAlignment.Stretch, Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 6, 6, 4) };
        var head = new DockPanel { LastChildFill = true };
        _alertsChevron.Text = "▾"; _alertsChevron.Foreground = Resource("Gold"); DockPanel.SetDock(_alertsChevron, Dock.Right);
        head.Children.Add(_alertsChevron);
        _alertsSummary.FontSize = 13; _alertsSummary.TextTrimming = TextTrimming.CharacterEllipsis; _alertsSummary.HorizontalAlignment = System.Windows.HorizontalAlignment.Left;
        head.Children.Add(_alertsSummary);
        toggle.Content = head;
        toggle.Click += (_, _) => SetAlertsOpen(_alertsBody.Visibility != Visibility.Visible);
        AutomationProperties.SetName(toggle, "Alerts");
        _form.Children.Add(toggle);

        Hint(_classicPanel, "Classic alerts: once a day from this many days before, at the due time.");
        Field(_classicPanel, "Remind me this many days before", _lead);
        _useSmart.Style = (Style)FindResource("TodayLinkButton"); _useSmart.HorizontalAlignment = System.Windows.HorizontalAlignment.Left; _useSmart.Margin = new Thickness(0, 8, 0, 0); _useSmart.FontSize = 12;
        _useSmart.Click += (_, _) => { _smart = true; Apply(AlertPlan.PresetFor(_presets, SelectedKind)); UpdateAlerts(); };
        _classicPanel.Children.Add(_useSmart);
        _alertsBody.Children.Add(_classicPanel);

        _smartPanel.Children.Add(Label("Before the deadline"));
        _smartPanel.Children.Add(_chips);
        var addRow = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 2) };
        _addDay.Style = (Style)FindResource("InputBox"); _addDay.Width = 64; _addDay.MinHeight = 32; _addDay.MaxLength = 3;
        AutomationProperties.SetName(_addDay, "Days before the deadline");
        var add = new Button { Content = "+ Add day", Style = (Style)FindResource("FlatButton"), MinHeight = 32, Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(6, 0, 0, 0) };
        add.Click += (_, _) => AddDay();
        _addDay.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) { AddDay(); e.Handled = true; } };
        addRow.Children.Add(_addDay); addRow.Children.Add(add);
        addRow.Children.Add(new TextBlock { Text = "1–365 days", Foreground = Resource("Muted"), FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) });
        _smartPanel.Children.Add(addRow);
        _onDue.Margin = new Thickness(0, 8, 0, 4); _onDue.IsChecked = Result.AlertOnDue; _smartPanel.Children.Add(_onDue);
        var timeRow = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 4) };
        timeRow.Children.Add(new TextBlock { Text = "Advance alerts at", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
        _alertTime.Style = (Style)FindResource("InputBox"); _alertTime.Width = 78; _alertTime.MinHeight = 32; _alertTime.MaxLength = 5;
        _alertTime.Text = AlertPlan.AlertTimeOf(Result).ToString("HH:mm", CultureInfo.InvariantCulture);
        AutomationProperties.SetName(_alertTime, "Advance alert time");
        timeRow.Children.Add(_alertTime);
        timeRow.Children.Add(new TextBlock { Text = "Windows time", Foreground = Resource("Muted"), FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) });
        _smartPanel.Children.Add(timeRow);
        _repeatOverdue.Margin = new Thickness(0, 4, 0, 4); _repeatOverdue.IsChecked = Result.RepeatOverdue; _smartPanel.Children.Add(_repeatOverdue);
        _alertsBody.Children.Add(_smartPanel);

        _notify.Content = "Windows notification"; _notify.IsChecked = Result.Notify; _notify.Margin = new Thickness(0, 8, 0, 6); _alertsBody.Children.Add(_notify);
        _blink.Content = "Red reminder light in Dayframe"; _blink.IsChecked = Result.Blink; _blink.Margin = new Thickness(0, 0, 0, 6); _alertsBody.Children.Add(_blink);
        _preview.Margin = new Thickness(0, 6, 6, 0);
        _alertsBody.Children.Add(new Border { Child = _preview, Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x9E, 0xFF, 0xFF, 0xFF)), BorderBrush = System.Windows.Media.Brushes.White, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(11, 8, 11, 8), Margin = new Thickness(0, 6, 6, 0) });
        var presetRow = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        _presetLink.Style = (Style)FindResource("TodayLinkButton"); _presetLink.FontSize = 12;
        _presetLink.Click += (_, _) => SavePreset();
        presetRow.Children.Add(_presetLink);
        _presetFeedback.Foreground = Resource("Muted"); _presetFeedback.FontSize = 11.5; _presetFeedback.VerticalAlignment = VerticalAlignment.Center; _presetFeedback.Margin = new Thickness(8, 0, 0, 0);
        _presetFeedback.Text = "New reminders only";
        presetRow.Children.Add(_presetFeedback);
        _smartPanel.Children.Add(presetRow);
        _form.Children.Add(_alertsBody);
        Hint(_form, "Keep Dayframe open or in the tray to receive alerts. Windows may silence notifications; the in-app indicator remains available.");
    }

    private TextBlock Label(string text) => new() { Text = text, Foreground = Resource("SoftCream"), FontSize = 12.5, Margin = new Thickness(0, 9, 0, 5) };

    internal void SetAlertsOpen(bool open)
    {
        _alertsBody.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        _alertsChevron.Text = open ? "▴" : "▾";
    }

    private void Apply(AlertPreset preset)
    {
        _days = AlertPlan.CleanDays(preset.Days);
        _onDue.IsChecked = preset.OnDue;
        _alertTime.Text = preset.Time;
        _repeatOverdue.IsChecked = preset.RepeatOverdue;
    }

    private static ReminderItem PresetItem(AlertPreset preset)
    {
        var item = new ReminderItem();
        AlertPlan.Apply(item, preset);
        return item;
    }

    private void AddDay()
    {
        if (!int.TryParse(_addDay.Text.Trim(), out var days) || days is < 1 or > 365) { Error("Enter a number of days from 1 to 365.", _addDay); return; }
        if (_days.Contains(days)) { Error($"{days} days before is already set.", _addDay); return; }
        _error.Text = "";
        _days = AlertPlan.CleanDays(_days.Append(days));
        _addDay.Clear();
        UpdateAlerts();
    }

    private void SavePreset()
    {
        if (_savePreset == null) return;
        if (!AlertPlan.TryParseTime(_alertTime.Text, out var time)) { Error("Enter an alert time such as 09:00.", _alertTime); return; }
        var ok = _savePreset(new AlertPreset { Kind = SelectedKind, Days = [.. _days], OnDue = _onDue.IsChecked == true, Time = time.ToString("HH:mm", CultureInfo.InvariantCulture), RepeatOverdue = _repeatOverdue.IsChecked == true });
        _presetFeedback.Text = ok ? "Saved for new reminders" : "Couldn’t save the default. Try again.";
    }

    /// <summary>Builds a throwaway reminder from the form for the summary and preview. Never validates.</summary>
    private ReminderItem PreviewItem()
    {
        var item = Result.Copy();
        item.AlertLog = [];
        item.Kind = SelectedKind;
        item.Repeat = SelectedRepeat;
        item.RepeatEvery = int.TryParse(_every.Text, out var every) && every is >= 1 and <= 999 ? every : 1;
        item.OccurrenceIndex = 0;
        if (QuickAddWindow.TryReadPickerDate(_due, out var due) && due is { } day &&
            TimeSpan.TryParseExact(_time.Text.Trim(), @"hh\:mm", CultureInfo.InvariantCulture, out var time) && time.TotalHours < 24)
            item.ScheduleStart = day.Date + time;
        else if (_original != null) item.ScheduleStart = _original.DueAt;
        if (SelectedKind == ReminderKind.Subscription && _cancel.SelectedDate is { } cancel)
        {
            item.FixedCancelAt = _relativeCancel.IsChecked == true ? null : cancel.Date + item.ScheduleStart.TimeOfDay;
            item.CancelBeforeDays = _relativeCancel.IsChecked == true ? Math.Clamp((item.ScheduleStart.Date - cancel.Date).Days, 0, 365) : null;
        }
        else { item.FixedCancelAt = null; item.CancelBeforeDays = null; }
        item.AlertDays = _smart ? [.. _days] : null;
        item.AlertOnDue = _onDue.IsChecked == true;
        item.AlertTime = AlertPlan.TryParseTime(_alertTime.Text, out var at) ? at.ToString("HH:mm", CultureInfo.InvariantCulture) : null;
        item.RepeatOverdue = _repeatOverdue.IsChecked == true;
        item.SnoozeUntil = null;
        return item;
    }

    private void UpdateAlerts()
    {
        if (_alertsSummary.Parent == null) return;
        _useSmart.Content = $"Use {AlertPlan.Summary(PresetItem(AlertPlan.PresetFor(_presets, SelectedKind)))} instead";
        _classicPanel.Visibility = _smart ? Visibility.Collapsed : Visibility.Visible;
        _smartPanel.Visibility = _smart ? Visibility.Visible : Visibility.Collapsed;
        var item = PreviewItem();
        var extras = new List<string>();
        if (_smart) extras.Add(AlertPlan.AlertTimeOf(item).ToString("HH:mm", CultureInfo.InvariantCulture));
        if (_notify.IsChecked == true) extras.Add("Notification");
        if (_blink.IsChecked == true) extras.Add("Light");
        _alertsSummary.Inlines.Clear();
        _alertsSummary.Inlines.Add(new System.Windows.Documents.Run(AlertPlan.Summary(item)) { FontWeight = FontWeights.SemiBold });
        if (extras.Count > 0) _alertsSummary.Inlines.Add(new System.Windows.Documents.Run("  · " + string.Join(" · ", extras)) { Foreground = Resource("Muted"), FontSize = 12 });
        _presetLink.Content = $"Save as default for {new ReminderItem { Kind = SelectedKind }.KindLabel}";
        _presetLink.Visibility = _savePreset == null ? Visibility.Collapsed : Visibility.Visible;
        _presetFeedback.Visibility = _presetLink.Visibility;

        _chips.Children.Clear();
        foreach (var days in _days)
        {
            var chip = new Button { Style = (Style)FindResource("GoldButton"), MinHeight = 30, Padding = new Thickness(11, 0, 9, 0), Margin = new Thickness(0, 0, 6, 6), ToolTip = "Remove" };
            chip.Content = new TextBlock { Text = $"{days} day{(days == 1 ? "" : "s")}  ×", FontSize = 12.5 };
            AutomationProperties.SetName(chip, $"Remove alert {days} days before");
            var value = days;
            chip.Click += (_, _) => { _days.Remove(value); UpdateAlerts(); };
            _chips.Children.Add(chip);
        }
        if (_days.Count == 0) _chips.Children.Add(new TextBlock { Text = "No advance alerts", Foreground = Resource("Muted"), FontSize = 12, Margin = new Thickness(0, 4, 0, 6) });

        _preview.Children.Clear();
        _preview.Children.Add(new TextBlock { Text = "NEXT 3 ALERTS", FontSize = 10, FontWeight = FontWeights.Bold, Foreground = Resource("Gold"), Margin = new Thickness(0, 0, 0, 4) });
        if (!_smart)
        {
            _preview.Children.Add(new TextBlock { Text = $"Daily at {item.DueAt:HH:mm} from {AlertPlan.SafeAddDays(item.DueAt, -item.LeadDays):ddd dd MMM}.", FontSize = 12.5, TextWrapping = TextWrapping.Wrap });
            return;
        }
        var now = DateTime.Now;
        var moments = AlertPlan.Upcoming(item, now, 4);
        if (moments.Count == 0) _preview.Children.Add(new TextBlock { Text = "No upcoming alerts.", FontSize = 12.5, Foreground = Resource("Muted") });
        foreach (var moment in moments.Take(3))
        {
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(140) });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.Children.Add(new TextBlock { Text = moment.At.ToString("ddd dd MMM · HH:mm", CultureInfo.CurrentCulture), FontWeight = FontWeights.SemiBold, FontSize = 12.5 });
            var what = new TextBlock { Text = MomentLabel(item, moment), FontSize = 12.5, TextWrapping = TextWrapping.Wrap };
            Grid.SetColumn(what, 1); row.Children.Add(what);
            _preview.Children.Add(row);
        }
        if (moments.Count > 3)
            _preview.Children.Add(new TextBlock { Text = $"Then {moments[3].At:ddd dd MMM · HH:mm}, {MomentLabel(item, moments[3]).ToLowerInvariant()}. No alerts on the days in between.", FontSize = 11.5, Foreground = Resource("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
    }

    private static string MomentLabel(ReminderItem item, AlertMoment moment)
    {
        var target = moment.Deadline.Kind is DeadlineKind.CancelBy or DeadlineKind.CancelBefore ? "cancellation deadline"
            : item.Kind == ReminderKind.Subscription ? "renewal" : "due date";
        return moment.Offset switch
        {
            0 => target == "renewal" ? "Renewal due" : target == "due date" ? "Due" : "Cancellation deadline",
            < 0 => "Overdue reminder",
            1 => $"1 day before {target}",
            var days => $"{days} days before {target}"
        };
    }

    private void Pair(StackPanel parent, (TextBlock Label, Control Control) left, (TextBlock Label, Control Control) right, double rightWidth)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(rightWidth) });
        var a = new StackPanel(); var b = new StackPanel();
        Field(a, left.Label, left.Control); Field(b, right.Label, right.Control);
        Grid.SetColumn(b, 1);
        grid.Children.Add(a); grid.Children.Add(b);
        parent.Children.Add(grid);
    }

    private record Choice<T>(T Value, string Label)
    {
        public override string ToString() => Label;
    }
    private ReminderKind SelectedKind => _kind.SelectedValue is ReminderKind kind ? kind : ReminderKind.Other;
    private RepeatUnit SelectedRepeat => _repeat.SelectedValue is RepeatUnit repeat ? repeat : RepeatUnit.None;
    private Brush Resource(string key) => (Brush)FindResource(key);
    private void SetupCombo<T>(ComboBox box, List<Choice<T>> items)
    {
        box.ItemsSource = items; box.DisplayMemberPath = "Label"; box.SelectedValuePath = "Value";
        box.Style = (Style)FindResource("ReminderCombo");
    }
    private void Field(StackPanel parent, string label, Control control) => Field(parent, new TextBlock { Text = label }, control);
    private void Field(StackPanel parent, TextBlock label, Control control)
    {
        label.Foreground = Resource("SoftCream"); label.FontSize = 12.5; label.Margin = new Thickness(0, 9, 0, 5);
        control.Margin = new Thickness(0, 0, 6, 0); control.MinHeight = 38;
        AutomationProperties.SetName(control, label.Text);
        if (control is TextBox box) box.Style = (Style)FindResource("InputBox");
        if (control is DatePicker picker)
        {
            picker.SelectedDateFormat = DatePickerFormat.Short; picker.DisplayDateStart = new DateTime(1900, 1, 1); picker.DisplayDateEnd = new DateTime(2099, 12, 31);
            picker.Style = (Style)FindResource("GlassDatePicker");
        }
        parent.Children.Add(label); parent.Children.Add(control);
    }
    private void Section(StackPanel parent, string title) => parent.Children.Add(new TextBlock { Text = title, FontSize = 10, Foreground = Resource("Gold"), FontWeight = FontWeights.Bold, Margin = new Thickness(0, 18, 0, 3) });
    private void Hint(StackPanel parent, string text) => parent.Children.Add(new TextBlock { Text = text, Foreground = Resource("Muted"), FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 7, 6, 0) });
    public static (RepeatUnit Repeat, int Every, int LeadDays) DefaultTemplateFor(ReminderKind kind) =>
        (kind switch
        {
            ReminderKind.Subscription or ReminderKind.CreditCard or ReminderKind.Invoice or ReminderKind.Bill => RepeatUnit.Monthly,
            ReminderKind.Birthday or ReminderKind.Anniversary => RepeatUnit.Yearly,
            ReminderKind.OilChange => RepeatUnit.Monthly,
            _ => RepeatUnit.None
        },
        kind == ReminderKind.OilChange ? 6 : 1,
        kind is ReminderKind.Birthday or ReminderKind.Anniversary ? 7 : 3);

    private void ApplyReminderTemplate()
    {
        var (repeat, every, lead) = DefaultTemplateFor(SelectedKind);
        _repeat.SelectedValue = repeat;
        _every.Text = every.ToString(CultureInfo.InvariantCulture);
        _lead.Text = lead.ToString(CultureInfo.InvariantCulture);
        // New reminders always start with the type's saved alert preset.
        _smart = true;
        Apply(AlertPlan.PresetFor(_presets, SelectedKind));
        UpdateAlerts();
    }
    private void UpdateFields()
    {
        var oil = SelectedKind == ReminderKind.OilChange;
        var subscription = SelectedKind == ReminderKind.Subscription;
        _moneyGroup.Visibility = SelectedKind is ReminderKind.Subscription or ReminderKind.CreditCard or ReminderKind.Invoice or ReminderKind.Bill or ReminderKind.OilChange ? Visibility.Visible : Visibility.Collapsed;
        _subscriptionGroup.Visibility = subscription ? Visibility.Visible : Visibility.Collapsed;
        _oilGroup.Visibility = oil ? Visibility.Visible : Visibility.Collapsed;
        _tracking.Visibility = _trackingLabel.Visibility = oil || subscription ? Visibility.Visible : Visibility.Collapsed;
        _trackingLabel.Text = oil ? (_service ? "Date of this oil change" : "Last oil change (optional)") : "Subscription started on (optional)";
        _dueLabel.Text = subscription ? "Next renewal date" : oil ? "Next oil change date" : "Due / event date";
        AutomationProperties.SetName(_tracking, _trackingLabel.Text); AutomationProperties.SetName(_due, _dueLabel.Text);
    }
    private bool Error(string text, Control field) { _error.Text = text; field.Focus(); field.BringIntoView(); return false; }
    private bool OptionalKm(TextBox input, string label, out int? value)
    {
        value = null;
        if (string.IsNullOrWhiteSpace(input.Text)) return true;
        if (!int.TryParse(input.Text, out var number) || number < 0 || number > 9999999) return Error(label + " must be a whole number from 0 to 9,999,999.", input);
        value = number; return true;
    }
    private void Save()
    {
        if (string.IsNullOrWhiteSpace(_title.Text)) { Error("Enter a name for this reminder.", _title); return; }
        if (!QuickAddWindow.TryReadPickerDate(_due, out var typedDue) || typedDue is not { Year: >= 1900 and <= 2099 } date) { Error("Choose a valid due date (1900–2099).", _due); return; }
        if (!TimeSpan.TryParseExact(_time.Text.Trim(), @"hh\:mm", CultureInfo.InvariantCulture, out var time) || time.TotalHours >= 24) { Error("Enter a time such as 09:00 or 18:30.", _time); return; }
        var every = 1;
        if (SelectedRepeat != RepeatUnit.None && (!int.TryParse(_every.Text, out every) || every < 1 || every > 999)) { Error("Repeat every must be between 1 and 999.", _every); return; }
        if (!int.TryParse(_lead.Text, out var lead) || lead < 0 || lead > 365) { SetAlertsOpen(true); Error("Reminder lead time must be 0 to 365 days.", _lead); return; }
        var alertTime = new TimeOnly(9, 0);
        if (_smart && !AlertPlan.TryParseTime(_alertTime.Text, out alertTime)) { SetAlertsOpen(true); Error("Enter an alert time such as 09:00.", _alertTime); return; }
        DateTime? billingDate = null;
        if (SelectedKind == ReminderKind.Subscription && SelectedBilling is BillingStatus.Trial or BillingStatus.Paused or BillingStatus.Cancelled &&
            (!QuickAddWindow.TryReadPickerDate(_billingDate, out billingDate) || billingDate == null)) { Error("Choose a valid date for the billing status.", _billingDate); return; }
        decimal? amount = null;
        if (_moneyGroup.Visibility == Visibility.Visible && !string.IsNullOrWhiteSpace(_amount.Text))
        {
            if (!decimal.TryParse(_amount.Text, NumberStyles.Number, CultureInfo.CurrentCulture, out var parsed) || parsed < 0) { Error("Enter a non-negative amount using your Windows number format.", _amount); return; }
            if (SelectedKind == ReminderKind.Subscription && !SubscriptionLedger.ValidAmount(parsed)) { Error("Amount too large. Check the price.", _amount); return; }
            amount = parsed;
        }
        var currency = _currency.Text.Trim().ToUpperInvariant();
        if (amount.HasValue && (currency.Length != 3 || !currency.All(c => c >= 'A' && c <= 'Z'))) { Error("Use a three-letter currency code, such as VND or USD.", _currency); return; }
        var dueAt = date.Date.Add(time);
        int? cancelDays = null;
        DateTime? fixedCancelAt = null;
        DateTime? typedCancel = null;
        if (SelectedKind == ReminderKind.Subscription && !QuickAddWindow.TryReadPickerDate(_cancel, out typedCancel)) { Error("Enter a valid cancellation date, or clear it.", _cancel); return; }
        if (SelectedKind == ReminderKind.Subscription && typedCancel is { } cancel)
        {
            if (_relativeCancel.IsChecked == true)
            {
                var days = (dueAt.Date - cancel.Date).Days;
                if (days < 0 || days > 365) { Error("Choose a date within 365 days before renewal, or uncheck the renewal option for a fixed date.", _cancel); return; }
                cancelDays = days;
            }
            else fixedCancelAt = cancel.Date.Add(time);
        }
        int? currentKm = null, nextKm = null, intervalKm = null;
        if (SelectedKind == ReminderKind.OilChange)
        {
            if (!OptionalKm(_currentKm, "Odometer", out currentKm) || !OptionalKm(_nextKm, "Next service mileage", out nextKm) || !OptionalKm(_intervalKm, "Service distance", out intervalKm)) return;
            if (intervalKm == 0) { Error("Service distance must be greater than zero, or left blank.", _intervalKm); return; }
            if (_service && (_tracking.SelectedDate == null || _tracking.SelectedDate > DateTime.Today)) { Error("Choose the date of the oil change, up to today.", _tracking); return; }
            if (_service && (dueAt.Date <= _tracking.SelectedDate || (nextKm.HasValue && (!currentKm.HasValue || nextKm <= currentKm)))) { Error("Set the next service date after this change, and next mileage above the current odometer.", _due); return; }
        }
        var next = Result.Copy();
        if (_service && _original != null)
            next.History.Add(new ReminderRecord { DueAt = _original.DueAt, CompletedAt = _tracking.SelectedDate!.Value.Add(DateTime.Now.TimeOfDay), Amount = amount, Currency = currency, OdometerKm = currentKm });
        var scheduleChanged = _original == null || dueAt != _original.DueAt || SelectedRepeat != _original.Repeat || every != _original.RepeatEvery || _service;
        if (scheduleChanged) { next.ScheduleStart = dueAt; next.OccurrenceIndex = 0; next.Completed = false; }
        next.Title = _title.Text.Trim(); next.Kind = SelectedKind; next.Repeat = SelectedRepeat; next.RepeatEvery = every;
        next.LeadDays = lead; next.Amount = amount; next.Currency = currency.Length == 0 ? "VND" : currency;
        next.FixedCancelAt = fixedCancelAt;
        next.CancelBeforeDays = cancelDays; next.TrackingDate = SelectedKind is ReminderKind.Subscription or ReminderKind.OilChange ? _tracking.SelectedDate : null;
        next.CurrentKm = currentKm; next.NextServiceKm = nextKm; next.ServiceIntervalKm = intervalKm;
        next.Notify = _notify.IsChecked == true; next.Blink = _blink.IsChecked == true; next.Notes = _notes.Text.Trim();
        next.AlertDays = _smart ? AlertPlan.CleanDays(_days) : null;
        next.AlertOnDue = _onDue.IsChecked == true;
        next.AlertTime = _smart ? alertTime.ToString("HH:mm", CultureInfo.InvariantCulture) : next.AlertTime;
        next.RepeatOverdue = _repeatOverdue.IsChecked == true;
        if (SelectedKind == ReminderKind.Subscription)
        {
            next.BillingStatus = SelectedBilling;
            next.BillingStatusFrom = SelectedBilling is BillingStatus.Paused or BillingStatus.Cancelled ? billingDate : null;
            next.TrialEndsAt = SelectedBilling == BillingStatus.Trial ? billingDate : null;
        }
        else { next.BillingStatus = null; next.BillingStatusFrom = null; next.TrialEndsAt = null; }
        // Switching an existing reminder from Classic must not replay moments that already passed.
        if (_original != null && !AlertPlan.IsSmart(_original) && _smart) AlertDispatcher.CoverCurrent(next, DateTime.Now);
        if (scheduleChanged || fixedCancelAt != _original?.FixedCancelAt || next.LeadDays != _original?.LeadDays || next.CancelBeforeDays != _original?.CancelBeforeDays || next.CurrentKm != _original?.CurrentKm || next.NextServiceKm != _original?.NextServiceKm)
        { next.SnoozeUntil = null; next.LastNotificationKey = ""; }
        Result = next; DialogResult = true;
    }
}
