using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Forms = System.Windows.Forms;

namespace Dayframe;

public enum QuickAddKind { Task, Reminder, Daily }

public partial class QuickAddWindow : Window
{
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool IsWindow(IntPtr hWnd);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool SetForegroundWindow(IntPtr hWnd);

    private sealed record KindChoice(ReminderKind Value, string Label)
    {
        public override string ToString() => Label;
    }

    private readonly MainWindow _host;
    private readonly IntPtr _previousForeground;
    private readonly bool _restoreFocus;
    private TimeOnly? _previousTaskStart;
    private bool _loading;
    private bool _submitting;
    private bool _submitted;
    // Full More options result, kept across failed saves so both retry paths reuse every field.
    private ReminderItem? _advancedDraft;

    public QuickAddKind CurrentKind =>
        ReminderMode.IsChecked == true ? QuickAddKind.Reminder
        : DailyMode.IsChecked == true ? QuickAddKind.Daily
        : QuickAddKind.Task;

    public QuickAddWindow(MainWindow host, IntPtr previousForeground, bool restoreFocus)
    {
        _host = host;
        _previousForeground = previousForeground;
        _restoreFocus = restoreFocus;
        InitializeComponent();
        CopyAccentResources(host);
        DateEntryGuard.Attach(TaskDatePicker);
        DateEntryGuard.Attach(ReminderDatePicker);

        _loading = true;
        try
        {
            var times = Enumerable.Range(0, 48).Select(i => $"{i / 2:00}:{i % 2 * 30:00}").ToList();
            TaskStartTime.ItemsSource = TaskEndTime.ItemsSource = ReminderTimeBox.ItemsSource = times;
            TaskStartTime.LostKeyboardFocus += (_, _) => AdjustTaskEndTime();
            TaskStartTime.DropDownClosed += (_, _) => AdjustTaskEndTime();

            var kinds = Enum.GetValues<ReminderKind>()
                .Select(k => new KindChoice(k, new ReminderItem { Kind = k }.KindLabel)).ToList();
            ReminderKindBox.ItemsSource = kinds;
            ReminderKindBox.DisplayMemberPath = "Label";
            ReminderKindBox.SelectedValuePath = "Value";
            ReminderKindBox.SelectedValue = ReminderKind.Other;

            var tomorrow = DateTime.Today.AddDays(1);
            TaskDatePicker.DisplayDateStart = ReminderDatePicker.DisplayDateStart = new DateTime(1900, 1, 1);
            TaskDatePicker.DisplayDateEnd = ReminderDatePicker.DisplayDateEnd = new DateTime(2099, 12, 31);
            TaskDatePicker.SelectedDate = tomorrow;
            SetComboTime(TaskStartTime, new DateTime(tomorrow.Year, tomorrow.Month, tomorrow.Day, 9, 0, 0));
            SetComboTime(TaskEndTime, new DateTime(tomorrow.Year, tomorrow.Month, tomorrow.Day, 9, 30, 0));
            _previousTaskStart = new TimeOnly(9, 0);

            ReminderDatePicker.SelectedDate = tomorrow;
            SetComboTime(ReminderTimeBox, new DateTime(tomorrow.Year, tomorrow.Month, tomorrow.Day, 9, 0, 0));
            UpdateReminderDefaultsHint();
        }
        finally { _loading = false; }

        ApplyModeUi();
        UpdateTitlePlaceholder();
    }

    public static IntPtr CaptureExternalForeground()
    {
        var fg = GetForegroundWindow();
        if (fg == IntPtr.Zero) return IntPtr.Zero;
        _ = GetWindowThreadProcessId(fg, out var pid);
        return pid == (uint)Environment.ProcessId ? IntPtr.Zero : fg;
    }

    private void CopyAccentResources(MainWindow host)
    {
        foreach (var key in new[] { "AccentFill", "IrisSelection", "SelectedGlass" })
            if (host.Resources.Contains(key)) Resources[key] = host.Resources[key];
    }

    public void FocusDraft()
    {
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        if (ShowActivated) Activate();
        TitleBox.Focus();
        TitleBox.CaretIndex = TitleBox.Text.Length;
    }

    private void ShellRoot_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (ShellRoot.ActualWidth > 0 && ShellRoot.ActualHeight > 0)
            ShellRoot.Clip = new RectangleGeometry(new Rect(0, 0, ShellRoot.ActualWidth, ShellRoot.ActualHeight), 19, 19);
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        PositionNearBottomRight();
        if (ShowActivated) FocusDraft();
    }

    private void Window_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (IsLoaded) PositionNearBottomRight();
    }

    private void PositionNearBottomRight()
    {
        Rect work;
        var source = PresentationSource.FromVisual(this)?.CompositionTarget;
        if (source != null)
        {
            var screen = _previousForeground != IntPtr.Zero && IsWindow(_previousForeground)
                ? Forms.Screen.FromHandle(_previousForeground)
                : Forms.Screen.FromPoint(Forms.Cursor.Position);
            var area = screen.WorkingArea;
            var transform = source.TransformFromDevice;
            var origin = transform.Transform(new System.Windows.Point(area.Left, area.Top));
            var size = transform.Transform(new Vector(area.Width, area.Height));
            work = new Rect(origin, new System.Windows.Size(size.X, size.Y));
        }
        else
        {
            work = SystemParameters.WorkArea;
        }
        var width = ActualWidth > 0 ? ActualWidth : Width;
        var height = ActualHeight > 0 ? ActualHeight : 280;
        Left = Math.Max(work.Left + 8, Math.Min(work.Right - width - 16, work.Right - width - 8));
        Top = Math.Max(work.Top + 8, Math.Min(work.Bottom - height - 16, work.Bottom - height - 8));
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 1) DragMove();
    }

    private void Mode_Checked(object sender, RoutedEventArgs e)
    {
        if (!IsInitialized) return;
        ClearError();
        ApplyModeUi();
    }

    private void ApplyModeUi()
    {
        var kind = CurrentKind;
        TaskFields.Visibility = kind == QuickAddKind.Task ? Visibility.Visible : Visibility.Collapsed;
        ReminderFields.Visibility = kind == QuickAddKind.Reminder ? Visibility.Visible : Visibility.Collapsed;
        DailyFields.Visibility = kind == QuickAddKind.Daily ? Visibility.Visible : Visibility.Collapsed;
        MoreOptionsButton.Visibility = kind == QuickAddKind.Reminder ? Visibility.Visible : Visibility.Collapsed;
        KeptBanner.Visibility = kind == QuickAddKind.Reminder && _advancedDraft != null ? Visibility.Visible : Visibility.Collapsed;
        FooterHint.Visibility = kind == QuickAddKind.Reminder ? Visibility.Collapsed : Visibility.Visible;
        SaveButton.Content = kind switch
        {
            QuickAddKind.Reminder => "Add reminder",
            QuickAddKind.Daily => "Add daily",
            _ => "Add task"
        };
        TitlePlaceholder.Text = kind switch
        {
            QuickAddKind.Reminder => "Reminder name…",
            QuickAddKind.Daily => "Daily habit name…",
            _ => "Task name…"
        };
    }

    private void TitleBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!IsInitialized) return;
        UpdateTitlePlaceholder();
        if (ErrorBanner?.Visibility == Visibility.Visible) ClearError();
    }

    private void Input_ClearError(object sender, TextChangedEventArgs e)
    {
        if (ErrorBanner?.Visibility == Visibility.Visible) ClearError();
    }

    private void UpdateTitlePlaceholder() =>
        TitlePlaceholder.Visibility = string.IsNullOrEmpty(TitleBox.Text) ? Visibility.Visible : Visibility.Collapsed;

    private void TaskDateChoice_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsInitialized || _loading) return;
        ClearError();
        var scheduled = TaskNoDate.IsChecked != true;
        TaskDatePicker.Visibility = TaskPickDate.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        TaskTimeRow.Visibility = scheduled ? Visibility.Visible : Visibility.Collapsed;
        if (TaskToday.IsChecked == true)
        {
            var range = MainWindow.DefaultTaskRange(DateTime.Today);
            SetComboTime(TaskStartTime, range.Start);
            SetComboTime(TaskEndTime, range.End);
            _previousTaskStart = TimeOnly.FromDateTime(range.Start);
        }
        else if (TaskTomorrow.IsChecked == true || TaskPickDate.IsChecked == true)
        {
            var day = TaskTomorrow.IsChecked == true ? DateTime.Today.AddDays(1) : (TaskDatePicker.SelectedDate ?? DateTime.Today.AddDays(1));
            SetComboTime(TaskStartTime, day.Date.AddHours(9));
            SetComboTime(TaskEndTime, day.Date.AddHours(9.5));
            _previousTaskStart = new TimeOnly(9, 0);
        }
        UpdateTaskAllDayUi();
    }

    private void TaskAllDay_Click(object sender, RoutedEventArgs e) => UpdateTaskAllDayUi();

    private void UpdateTaskAllDayUi()
    {
        var allDay = TaskAllDay.IsChecked == true;
        TaskStartTime.Visibility = TaskEndTime.Visibility = TaskTimeDash.Visibility = allDay ? Visibility.Collapsed : Visibility.Visible;
    }

    private void AdjustTaskEndTime()
    {
        if (_loading || TaskAllDay.IsChecked == true ||
            !MainWindow.TryParseClockTime(TaskStartTime.Text, out var start) || _previousTaskStart == start) return;
        if (_previousTaskStart is { } old && MainWindow.TryParseClockTime(TaskEndTime.Text, out var end))
        {
            var day = SelectedTaskDate() ?? DateTime.Today;
            var duration = (day + end.ToTimeSpan()) - (day + old.ToTimeSpan());
            if (duration > TimeSpan.Zero && duration < TimeSpan.FromHours(24))
            {
                var next = day + start.ToTimeSpan() + duration;
                if (next.Date == day.Date) SetComboTime(TaskEndTime, next);
            }
        }
        _previousTaskStart = start;
    }

    private DateTime? SelectedTaskDate() =>
        TaskToday.IsChecked == true ? DateTime.Today
        : TaskTomorrow.IsChecked == true ? DateTime.Today.AddDays(1)
        : TaskPickDate.IsChecked == true ? TaskDatePicker.SelectedDate?.Date
        : null;

    private static void SetComboTime(System.Windows.Controls.ComboBox box, DateTime time)
    {
        var text = time.ToString("HH:mm", CultureInfo.InvariantCulture);
        box.SelectedItem = box.Items.Contains(text) ? text : null;
        box.Text = text;
    }

    private ReminderKind SelectedReminderKind =>
        ReminderKindBox.SelectedValue is ReminderKind kind ? kind : ReminderKind.Other;

    private void ReminderKind_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!IsInitialized) return;
        UpdateReminderDefaultsHint();
    }

    private void UpdateReminderDefaultsHint()
    {
        var (repeat, every, _) = ReminderEditorWindow.DefaultTemplateFor(SelectedReminderKind);
        var repeatText = repeat == RepeatUnit.None ? "one time" : every == 1 ? repeat.ToString().ToLowerInvariant() : $"every {every} {repeat.ToString().ToLowerInvariant()}";
        var preset = AlertPlan.PresetFor(_host.AlertPresets, SelectedReminderKind);
        var probe = new ReminderItem();
        AlertPlan.Apply(probe, preset);
        ReminderDefaultsHint.Text = $"Default alerts: {AlertPlan.Summary(probe)} · {preset.Time} · {repeatText}.";
    }

    private void GoalMinus_Click(object sender, RoutedEventArgs e)
    {
        var current = int.TryParse(DailyGoalBox.Text, out var v) ? v : 1;
        DailyGoalBox.Text = Math.Clamp(current - 1, 1, 999).ToString(CultureInfo.InvariantCulture);
    }

    private void GoalPlus_Click(object sender, RoutedEventArgs e)
    {
        var current = int.TryParse(DailyGoalBox.Text, out var v) ? v : 1;
        DailyGoalBox.Text = Math.Clamp(current + 1, 1, 999).ToString(CultureInfo.InvariantCulture);
    }

    private void ShowError(string message, FrameworkElement? focusTarget = null)
    {
        ErrorText.Text = message;
        ErrorBanner.Visibility = Visibility.Visible;
        focusTarget?.Focus();
    }

    private void ClearError()
    {
        ErrorText.Text = "";
        ErrorBanner.Visibility = Visibility.Collapsed;
    }

    private bool HasOpenPopup() =>
        TaskDatePicker.IsDropDownOpen || ReminderDatePicker.IsDropDownOpen
        || TaskStartTime.IsDropDownOpen || TaskEndTime.IsDropDownOpen
        || ReminderTimeBox.IsDropDownOpen || ReminderKindBox.IsDropDownOpen;

    private static bool IsInsideCalendarPopup(DependencyObject? element)
    {
        while (element != null)
        {
            if (element is System.Windows.Controls.Calendar or CalendarDayButton or CalendarButton) return true;
            element = VisualTreeHelper.GetParent(element);
        }
        return false;
    }

    private void Window_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        // Never intercept while an IME (e.g. Vietnamese Telex/VNI) is composing characters.
        if (e.Key == Key.ImeProcessed || e.Key == Key.DeadCharProcessed) return;

        if (e.Key == Key.Escape)
        {
            if (HasOpenPopup()) return;
            Cancel_Click(sender, e);
            e.Handled = true;
            return;
        }

        if (e.Key is Key.Enter or Key.Return)
        {
            if (e.IsRepeat) { e.Handled = true; return; }
            if (HasOpenPopup() || IsInsideCalendarPopup(Keyboard.FocusedElement as DependencyObject)) return;
            if (Keyboard.FocusedElement is System.Windows.Controls.Button button && button != SaveButton) return;
            e.Handled = true;
            Submit();
        }
    }

    private void Save_Click(object sender, RoutedEventArgs e) => Submit();

    private void Cancel_Click(object sender, RoutedEventArgs e) => Close();

    public bool Submit()
    {
        if (_submitting || _submitted) return false;
        _submitting = true;
        SaveButton.IsEnabled = false;
        ClearError();
        try
        {
            var ok = CurrentKind switch
            {
                QuickAddKind.Task => SubmitTask(),
                QuickAddKind.Reminder => SubmitReminder(),
                QuickAddKind.Daily => SubmitDaily(),
                _ => false
            };
            if (ok)
            {
                _submitted = true;
                Close();
                return true;
            }
            return false;
        }
        finally
        {
            if (!_submitted)
            {
                _submitting = false;
                SaveButton.IsEnabled = true;
            }
        }
    }

    private bool SubmitTask()
    {
        var title = TitleBox.Text.Trim();
        if (title.Length == 0) { ShowError("Enter a task name.", TitleBox); return false; }

        TaskTimeRange? schedule = null;
        if (TaskNoDate.IsChecked != true)
        {
            var date = SelectedTaskDate();
            if (date == null || date.Value.Year < 1900 || date.Value.Year > 2099)
            {
                ShowError("Choose a valid date.", TaskDatePicker);
                return false;
            }
            if (TaskAllDay.IsChecked == true)
            {
                if (date.Value.Date == DateTime.MaxValue.Date) { ShowError("Choose an earlier date.", TaskDatePicker); return false; }
                schedule = new TaskTimeRange { Start = date.Value.Date, End = date.Value.Date.AddDays(1), AllDay = true };
            }
            else
            {
                if (!MainWindow.TryParseClockTime(TaskStartTime.Text, out var startTime) ||
                    !MainWindow.TryParseClockTime(TaskEndTime.Text, out var endTime))
                {
                    ShowError("Enter both times in HH:mm format.", TaskStartTime);
                    return false;
                }
                var start = date.Value.Date + startTime.ToTimeSpan();
                var end = date.Value.Date + endTime.ToTimeSpan();
                if (end <= start)
                {
                    ShowError("End time must be later than start time.", TaskEndTime);
                    return false;
                }
                schedule = new TaskTimeRange { Start = start, End = end, AllDay = false };
            }
        }

        if (!_host.TryAddOneTimeTask(title, schedule, TaskPriority.None, null, out _, out var error))
        {
            ShowError(error, TitleBox);
            return false;
        }
        return true;
    }

    /// <summary>Reads what the user typed rather than SelectedDate: WPF DatePicker silently reverts
    /// unparsable text to the previous date, and Enter is handled before the picker commits.</summary>
    internal static bool TryReadPickerDate(DatePicker picker, out DateTime? date)
    {
        date = null;
        var text = picker.Text?.Trim() ?? "";
        if (text.Length == 0) return true;
        var culture = picker.Language.GetSpecificCulture();
        if (picker.SelectedDate is { } selected &&
            (string.Equals(selected.ToString("d", culture), text, StringComparison.CurrentCultureIgnoreCase) ||
             string.Equals(selected.ToString("D", culture), text, StringComparison.CurrentCultureIgnoreCase)))
        {
            date = selected.Date;
            return true;
        }
        if (!DateTime.TryParse(text, culture, DateTimeStyles.AllowWhiteSpaces, out var parsed)) return false;
        date = parsed.Date;
        return true;
    }

    /// <summary>Builds the reminder from the Quick Add fields on top of any kept More options draft.
    /// Never substitutes a fallback date or time for invalid input.</summary>
    private ReminderItem? TryBuildReminderDraft(bool requireTitle, out string error, out FrameworkElement? badField)
    {
        error = "";
        badField = null;
        var title = TitleBox.Text.Trim();
        if (requireTitle && title.Length == 0) { error = "Enter a name for this reminder."; badField = TitleBox; return null; }
        if (!TryReadPickerDate(ReminderDatePicker, out var date) || date is not { Year: >= 1900 and <= 2099 } due)
        {
            error = "Choose a valid due date (1900–2099).";
            badField = ReminderDatePicker;
            return null;
        }
        if (!MainWindow.TryParseClockTime(ReminderTimeBox.Text, out var time))
        {
            error = "Enter a time such as 09:00 or 18:30.";
            badField = ReminderTimeBox;
            return null;
        }
        var start = due.Date + time.ToTimeSpan();
        if (_advancedDraft != null)
        {
            var kept = _advancedDraft.Copy();
            kept.Title = title;
            kept.ScheduleStart = start;
            return kept;
        }
        var kind = SelectedReminderKind;
        var (repeat, every, lead) = ReminderEditorWindow.DefaultTemplateFor(kind);
        var item = new ReminderItem
        {
            Title = title,
            Kind = kind,
            ScheduleStart = start,
            Repeat = repeat,
            RepeatEvery = every,
            LeadDays = lead,
            Enabled = true,
            Completed = false,
            Notify = true,
            Blink = true
        };
        AlertPlan.Apply(item, AlertPlan.PresetFor(_host.AlertPresets, kind));
        return item;
    }

    private bool SubmitReminder()
    {
        var draft = TryBuildReminderDraft(requireTitle: true, out var error, out var badField);
        if (draft == null) { ShowError(error, badField); return false; }
        return SaveReminder(draft);
    }

    private bool SaveReminder(ReminderItem draft)
    {
        if (_host.TryAddReminder(draft, out var saveError)) return true;
        ShowError(_advancedDraft != null
            ? "Couldn’t save, so nothing was added yet. Your reminder and its More options are kept. Choose Add reminder to try again."
            : saveError, TitleBox);
        return false;
    }

    private void KeepAdvancedDraft(ReminderItem result)
    {
        _advancedDraft = result.Copy();
        _loading = true;
        try
        {
            TitleBox.Text = result.Title;
            ReminderDatePicker.SelectedDate = result.ScheduleStart.Date;
            SetComboTime(ReminderTimeBox, result.ScheduleStart);
            ReminderKindBox.SelectedValue = result.Kind;
        }
        finally { _loading = false; }
        ReminderKindBox.IsEnabled = false;
        ReminderKindBox.ToolTip = "Change the type in More options";
        var parts = new List<string>();
        if (result.Amount is { } amount) parts.Add($"{amount.ToString(amount == decimal.Truncate(amount) ? "N0" : "N2", CultureInfo.CurrentCulture)} {result.Currency}");
        if (!string.IsNullOrWhiteSpace(result.Notes)) parts.Add("Note");
        if (result.Repeat != RepeatUnit.None) parts.Add(result.RepeatLabel);
        KeptText.Text = parts.Count == 0 ? "More options kept" : "More options kept · " + string.Join(" · ", parts);
        KeptBanner.Visibility = Visibility.Visible;
        UpdateTitlePlaceholder();
    }

    internal ReminderItem? AdvancedDraft => _advancedDraft?.Copy();

    private void KeptReview_Click(object sender, RoutedEventArgs e) => MoreOptions_Click(sender, e);

    private bool SubmitDaily()
    {
        var title = TitleBox.Text.Trim();
        if (title.Length == 0) { ShowError("Enter a daily task name.", TitleBox); return false; }
        if (!int.TryParse(DailyGoalBox.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var goal) || goal is < 1 or > 999)
        {
            ShowError("Enter a daily goal from 1 to 999.", DailyGoalBox);
            return false;
        }
        if (!_host.TryAddDailyTask(title, goal, out _, out var saveError))
        {
            ShowError(saveError, TitleBox);
            return false;
        }
        return true;
    }

    private void MoreOptions_Click(object sender, RoutedEventArgs e)
    {
        if (_submitting || _submitted) return;
        ClearError();
        // Only a missing name may continue into the editor; invalid dates and times stay where they are.
        var draft = TryBuildReminderDraft(requireTitle: false, out var error, out var badField);
        if (draft == null) { ShowError(error, badField); return; }
        // Never persist before the user explicitly confirms inside ReminderEditorWindow.
        var editor = new ReminderEditorWindow(null, draft.Kind, draft.ScheduleStart.Date, service: false, draft: draft,
            presets: _host.AlertPresets, savePreset: _host.TrySaveAlertPreset)
        {
            Owner = this,
            ShowActivated = ShowActivated
        };
        if (editor.ShowDialog() != true)
        {
            FocusDraft();
            return;
        }
        KeepAdvancedDraft(editor.Result);
        _submitting = true;
        SaveButton.IsEnabled = false;
        try
        {
            if (!SaveReminder(_advancedDraft!)) return;
            _submitted = true;
            Close();
        }
        finally
        {
            if (!_submitted)
            {
                _submitting = false;
                SaveButton.IsEnabled = true;
            }
        }
    }

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        // Only hand focus back to the previous app if this popup is still active;
        // if the user already switched to another window, do not steal focus.
        if (!_restoreFocus || _previousForeground == IntPtr.Zero) return;
        try
        {
            var myHwnd = new WindowInteropHelper(this).Handle;
            if (myHwnd != IntPtr.Zero && GetForegroundWindow() == myHwnd && IsWindow(_previousForeground))
                SetForegroundWindow(_previousForeground);
        }
        catch { }
    }
}
