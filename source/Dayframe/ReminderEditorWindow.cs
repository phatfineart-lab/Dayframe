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
    public ReminderItem Result { get; private set; }
    public ReminderEditorWindow(ReminderItem? item, ReminderKind kind, DateTime selectedDate, bool service = false, ReminderItem? draft = null)
    {
        _original = item;
        _service = service;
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
        _dueLabel.Text = "Due date"; Field(_form, _dueLabel, _due); _due.SelectedDate = Result.DueAt.Date;
        Field(_form, "Time (24-hour, HH:mm)", _time); _time.Text = Result.DueAt.ToString("HH:mm"); _time.MaxLength = 5;
        SetupCombo(_repeat, Enum.GetValues<RepeatUnit>().Select(u => new Choice<RepeatUnit>(u, u == RepeatUnit.None ? "One time" : u.ToString())).ToList());
        _repeat.SelectedValue = Result.Repeat; Field(_form, "Repeat", _repeat);
        Field(_form, "Repeat every (e.g. 3 months)", _every); _every.Text = Result.RepeatEvery.ToString(); _every.MaxLength = 3;
        _repeat.SelectionChanged += (_, _) => _every.IsEnabled = SelectedRepeat != RepeatUnit.None;
        _every.IsEnabled = SelectedRepeat != RepeatUnit.None;
        Field(_form, "Remind me this many days before", _lead); _lead.Text = Result.LeadDays.ToString(); _lead.MaxLength = 3;
        Hint(_form, "The alert time is the same as the due time. Unfinished entries stay overdue; Done advances one scheduled period.");
        Section(_moneyGroup, "AMOUNT"); Field(_moneyGroup, "Amount (optional)", _amount); _amount.Text = Result.Amount?.ToString("0.##", CultureInfo.CurrentCulture) ?? "";
        Field(_moneyGroup, "Currency code", _currency); _currency.Text = Result.Currency; _currency.MaxLength = 3; _form.Children.Add(_moneyGroup);
        Section(_subscriptionGroup, "SUBSCRIPTION");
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
        _notify.Content = "Windows notification"; _notify.IsChecked = Result.Notify; _notify.Margin = new Thickness(0, 6, 0, 8); _form.Children.Add(_notify);
        _blink.Content = "Red reminder light in Dayframe"; _blink.IsChecked = Result.Blink; _blink.Margin = new Thickness(0, 0, 0, 10); _form.Children.Add(_blink);
        Hint(_form, "Keep Dayframe open or in the tray to receive alerts. Windows may silence notifications; the in-app indicator remains available.");
        _kind.SelectionChanged += (_, _) => { if (_original == null) ApplyReminderTemplate(); UpdateFields(); };
        if (item == null && draft == null) ApplyReminderTemplate();
        if (service)
        {
            _tracking.SelectedDate = DateTime.Today;
            _due.SelectedDate = DateTime.Today.AddMonths(Result.Repeat == RepeatUnit.Monthly ? Result.RepeatEvery : 6);
            if (Result.ServiceIntervalKm is { } distance && Result.CurrentKm is { } km) _nextKm.Text = ((long)km + distance).ToString();
        }
        UpdateFields();
        Loaded += (_, _) => { if (item != null) _notes.Focus(); else _title.Focus(); };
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
        if (!int.TryParse(_lead.Text, out var lead) || lead < 0 || lead > 365) { Error("Reminder lead time must be 0 to 365 days.", _lead); return; }
        decimal? amount = null;
        if (_moneyGroup.Visibility == Visibility.Visible && !string.IsNullOrWhiteSpace(_amount.Text))
        {
            if (!decimal.TryParse(_amount.Text, NumberStyles.Number, CultureInfo.CurrentCulture, out var parsed) || parsed < 0) { Error("Enter a non-negative amount using your Windows number format.", _amount); return; }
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
        if (scheduleChanged || fixedCancelAt != _original?.FixedCancelAt || next.LeadDays != _original?.LeadDays || next.CancelBeforeDays != _original?.CancelBeforeDays || next.CurrentKm != _original?.CurrentKm || next.NextServiceKm != _original?.NextServiceKm)
        { next.SnoozeUntil = null; next.LastNotificationKey = ""; }
        Result = next; DialogResult = true;
    }
}
