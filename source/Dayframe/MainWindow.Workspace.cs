using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace Dayframe;

public partial class MainWindow
{
    private string _currentTab = "Image";
    private ReminderWorkspace? _reminderWorkspace;
    private readonly DispatcherTimer _reminderTick = new() { Interval = TimeSpan.FromSeconds(30) };
    private string _balloonPage = "Focus";
    private IReadOnlyList<ReminderAlert> _lastReminderAlerts = [];

    // "Sent" is recorded at dispatch; these record that Windows showed it and that the user opened it.
    private void OnReminderBalloon(bool clicked)
    {
        if (_balloonPage != "Reminder" || _lastReminderAlerts.Count == 0) return;
        AlertDispatcher.MarkShown(_lastReminderAlerts, DateTime.Now, clicked);
        SaveQuiet();
    }
    private bool _usingKeyboard;
    private int _signalCount = -1;
    private string _reminderFingerprint = "";
    private bool _pendingNotificationSave;

    private void InitializeWorkspace()
    {
        _reminderWorkspace = new ReminderWorkspace(_state, SaveOrThrow);
        _reminderWorkspace.Changed += () => { _todayFingerprint = ""; TickReminders(); };
        IntervalBox.ItemsSource = new[]
        {
            new IntervalChoice(5, "5 seconds"), new IntervalChoice(10, "10 seconds"),
            new IntervalChoice(30, "30 seconds"), new IntervalChoice(60, "1 minute"),
            new IntervalChoice(120, "2 minutes"), new IntervalChoice(300, "5 minutes"),
            new IntervalChoice(600, "10 minutes"), new IntervalChoice(1800, "30 minutes"),
            new IntervalChoice(3600, "1 hour")
        };
        InitializeTaskPlanner();
        InitializeHabits();
        InitializeMusic();
        InitializeTodayAndQuickAdd();
        SyncPreferences();
        GlassSlider.ValueChanged += (_, _) =>
        {
            if (_syncingPreferences) return;
            _state.CalendarTransparency = (int)GlassSlider.Value;
            UpdateCalendarGlass();
            SchedulePreferenceSave();
        };
        _reflectionTick.Tick += (_, _) => RefreshGlassRim();
        StateChanged += (_, _) => UpdateCalendarGlass();
        _photoResize.Tick += (_, _) => { _photoResize.Stop(); if (IsVisible && _currentTab == "Image") DisplayCurrent(); };
        SizeChanged += (_, _) =>
        {
            if (_currentTab != "Image" || !IsVisible) return;
            _photoResize.Stop();
            _photoResize.Start();
        };
        IsVisibleChanged += (_, _) =>
        {
            UpdateCalendarGlass();
            RestartTimer();
            if (!IsVisible) { ++_photoVersion; StopPhotoMotion(); }
            else
            {
                var rolledOver = NormalizeDailyForToday();
                if (_currentTab == "Image") DisplayCurrent();
                else if (_currentTab == "Today") RefreshToday(force: true);
                else if (_currentTab == "Daily" && rolledOver) RefreshDaily();
                else if (IsOneTimeList) RefreshArchiveIfDue();
            }
        };
        CalendarPage.LocalRequested += SelectPage;
        CalendarPage.Initialize(new GoogleCalendarClient(_store.Root,
            IsTestHost ? new System.Net.Http.HttpClient(new DisabledCalendarNetwork()) : null,
            IsTestHost ? _ => throw new InvalidOperationException() : null));
        if (IsTestHost) CalendarPage.LaunchTasks = () => throw new InvalidOperationException();
        ReminderHost.Content = _reminderWorkspace;
        _reminderWorkspace.ActivityRequested += (day, entry, stats) => OpenActivity(day, entry, stats);
        ActivityPage.Initialize(_state, SaveQuiet);
        ActivityPage.Closed += day =>
        {
            if (_currentTab == "LocalCalendar" && day.HasValue) _reminderWorkspace.SelectDay(day.Value);
            SelectPage(_currentTab);
        };
        _noticeTimeout.Tick += DismissTaskNotice;
        ScheduleReminderTick();
        _reminderTick.Tick += (_, _) => { TickReminders(); ScheduleReminderTick(); };
        _reminderTick.Start();
        KeepWorkspaceOnScreen();
        SelectPage(TodayBuilder.ResolveInitialTab(_state));
        TickReminders();
    }

    private void OpenActivity(DateTime day, ActivityEntry? entry, bool stats, TaskTimeRange? range = null, string? name = null)
    {
        DailyPage.Visibility = ReminderHost.Visibility = Visibility.Collapsed;
        ActivityPage.Visibility = Visibility.Visible;
        ActivityPage.Open(day, entry, stats, range, name);
    }

    public void SelectPage(string page)
    {
        if (page is not ("Today" or "Image" or "Music" or "Focus" or "Reminder" or "Calendar" or "LocalCalendar" or "Daily" or "Tasks" or "Settings" or "Library")) page = "Image";
        ActivityPage.Visibility = Visibility.Collapsed;
        var image = page == "Image";
        var previous = _currentTab;
        if (page is "Daily" or "Today") NormalizeDailyForToday();
        var checklist = page is "Daily" or "Tasks";
        if (previous != page && previous is "Daily" or "Tasks")
        {
            _dragGrip?.CancelDrag();
        }
        if (previous == "Music" && page != "Music") CloseLyrics();
        _currentTab = page;
        _panelOpen = page == "Focus";
        _state.SelectedTab = page == "Library" ? "Image" : page;
        GalleryPage.Visibility = page == "Library" ? Visibility.Visible : Visibility.Collapsed;
        if (page == "Library") GalleryPage.Open(this, _state, _store, CurrentSlide);
        NavigationRail.Background = (System.Windows.Media.Brush)FindResource(image ? "ImageRailGlass" : "WorkspaceRailGlass");
        WorkspaceBackdrop.Visibility = image ? Visibility.Collapsed : Visibility.Visible;
        IrisWash.Visibility = page is "Today" or "Focus" or "Reminder" or "Calendar" or "Tasks" or "Settings" or "Daily" or "Music" or "Library" ? Visibility.Visible : Visibility.Collapsed;
        UpdateCalendarGlass();
        Root.Visibility = image ? Visibility.Visible : Visibility.Collapsed;
        TodayPage.Visibility = page == "Today" ? Visibility.Visible : Visibility.Collapsed;
        SidePanel.Visibility = _panelOpen ? Visibility.Visible : Visibility.Collapsed;
        WorkspaceHeader.Visibility = image ? Visibility.Collapsed : Visibility.Visible;
        UpdateResizeGrips();
        DailyPage.Visibility = checklist ? Visibility.Visible : Visibility.Collapsed;
        SettingsHost.Visibility = page == "Settings" ? Visibility.Visible : Visibility.Collapsed;
        MusicPage.Visibility = page == "Music" ? Visibility.Visible : Visibility.Collapsed;
        TodayTab.IsChecked = page == "Today";
        MusicTab.IsChecked = page == "Music";
        CalendarPage.Visibility = page == "Calendar" ? Visibility.Visible : Visibility.Collapsed;
        var local = page is "LocalCalendar" or "Tasks";
        LocalBack.Visibility = local ? Visibility.Visible : Visibility.Collapsed;
        WorkspaceBrand.Visibility = local ? Visibility.Collapsed : Visibility.Visible;
        DailyTab.IsChecked = page == "Daily";
        SettingsTab.IsChecked = page == "Settings";
        if (page == "Today")
        {
            RefreshToday(force: true);
            if (previous != page) TodayScroll.ScrollToTop();
        }
        if (checklist)
        {
            if (previous != page) _archiveOpen = false;
            if (DailyForm.Visibility == Visibility.Visible && _editingOneTime != IsOneTimeList)
                CloseDailyForm();
            if (previous != page) ChecklistSwitch.IsChecked = true;
            RefreshDaily();
            if (previous != page) DailyScroll.ScrollToTop();
        }
        if (page == "Settings") { SyncPreferences(); OpenSettingsGroup(null); }
        ReminderHost.Visibility = page is "Reminder" or "LocalCalendar" ? Visibility.Visible : Visibility.Collapsed;
        if (page is "Reminder" or "LocalCalendar") _reminderWorkspace?.ShowCalendar(page == "LocalCalendar");
        if (_panelOpen)
        {
            foreach (var timer in _timers) timer.Refresh();
            UpdatePomodoroUi();
        }
        ImageTab.IsChecked = image || page == "Library"; FocusTab.IsChecked = page == "Focus";
        ReminderTab.IsChecked = page == "Reminder"; CalendarTab.IsChecked = page == "Calendar" || local;
        if (image) { if (previous != "Image") DisplayCurrent(); }
        else { ++_photoVersion; StopPhotoMotion(); ClearFade(); }
        RestartTimer();
        SetChromeVisible(IsMouseOver, false);
        UpdateHeaderPills();
        UpdateReminderSignal();
        if (previous != page && MotionEnabled)
        {
            var content = page == "Image" ? (UIElement)Root : page == "Today" ? TodayPage : page == "Focus" ? SidePanel : checklist ? DailyPage
                : page == "Library" ? GalleryPage : page == "Settings" ? SettingsHost : page == "Music" ? MusicPage
                : page == "Calendar" ? CalendarPage : ReminderHost;
            content.BeginAnimation(OpacityProperty, new DoubleAnimation(0.5, 1, TimeSpan.FromMilliseconds(180)));
        }
        if (IsLoaded)
        {
            if (_state.Width != Width - 72 || _state.Height != Height) Save();
            else if (previous != page) SchedulePreferenceSave();
        }
    }

    private sealed class DisabledCalendarNetwork : System.Net.Http.HttpMessageHandler
    {
        protected override Task<System.Net.Http.HttpResponseMessage> SendAsync(System.Net.Http.HttpRequestMessage request, CancellationToken token)
            => throw new InvalidOperationException("Live calendar disabled during UI checks.");
    }

    private void CalendarTab_Click(object sender, RoutedEventArgs e) => SelectPage("Calendar");
    private void LocalBack_Click(object sender, RoutedEventArgs e) => SelectPage("Calendar");

    private void Navigation_Checked(object sender, RoutedEventArgs e)
    {
        var page = (string)((System.Windows.Controls.RadioButton)sender).Tag;
        if (_state != null && page != _currentTab && !(page == "Image" && _currentTab == "Library")) SelectPage(page);
    }
    private void KeepWorkspaceOnScreen()
    {
        var handle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        var source = PresentationSource.FromVisual(this)?.CompositionTarget;
        if (handle == IntPtr.Zero || source == null) return;
        var area = Forms.Screen.FromHandle(handle).WorkingArea;
        var transform = source.TransformFromDevice;
        var corner = transform.Transform(new System.Windows.Point(area.Left, area.Top));
        var size = transform.Transform(new System.Windows.Vector(area.Width, area.Height));
        Left = Math.Max(corner.X, Math.Min(Left, corner.X + size.X - Width));
        Top = Math.Max(corner.Y, Math.Min(Top, corner.Y + size.Y - Height));
    }
    private void Window_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (_currentTab == "Reminder" && e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
        {
            _reminderWorkspace?.ToggleSearch(true);
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Escape && _dragGrip != null)
        {
            _dragGrip.CancelDrag();
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Tab || e.Key == Key.System) { _usingKeyboard = true; SetChromeVisible(true); }
    }
    private void Window_PreviewMouseDown(object sender, MouseButtonEventArgs e) => _usingKeyboard = false;
    private void ReminderSignal_Click(object sender, RoutedEventArgs e) => SelectPage("Reminder");
    // The rail keeps taking clicks while it is faded out, so a tab answers the first press
    // instead of waiting for the fade-in. Opacity does not affect WPF hit testing.
    private void NavigationRail_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e) => SetChromeVisible(true);

    private void SetNavigationVisible(bool visible, bool animated)
    {
        NavigationRail.BeginAnimation(OpacityProperty, null);
        if (animated && MotionEnabled)
            NavigationRail.BeginAnimation(OpacityProperty, new DoubleAnimation(visible ? 1 : 0, TimeSpan.FromMilliseconds(visible ? 200 : 300)));
        else NavigationRail.Opacity = visible ? 1 : 0;
    }

    private void TickReminders()
    {
        var now = DateTime.Now;
        if (IsOneTimeList) RefreshArchiveIfDue();
        if (_currentTab == "Tasks" && TaskPlanner.IsVisible) TaskPlanner.RefreshClock();
        var rolledOver = NormalizeDailyForToday();
        if (_currentTab == "Daily" && (rolledOver || _dailyViewDate != DailyClock().Date)) RefreshDaily();
        if (_currentTab == "Today") RefreshToday();
        var reminderSent = false;
        if (_tray is { Visible: true })
        {
            var due = AlertDispatcher.Take(_state.Reminders, now);
            // Still alert on time during a disk failure. Retry only the checkpoint, never the balloon.
            if (due.Count > 0 || _pendingNotificationSave) _pendingNotificationSave = !Save();
            if (due.Count > 0)
            {
                _balloonPage = "Reminder";
                reminderSent = true;
                _lastReminderAlerts = due;
                var message = string.Join("\n", due.Take(3).Select(a => $"{a.Item.Title}: {a.Message}"));
                if (due.Count > 3) message += $"\n+ {due.Count - 3} more. Open Reminder to review.";
                if (message.Length > 240) message = message[..237] + "…";
                if (!IsTestHost) _tray.ShowBalloonTip(7000, due.Count == 1 ? "Dayframe reminder" : $"Dayframe · {due.Count} reminders", message, Forms.ToolTipIcon.Warning);
            }
        }
        CheckTaskTransition(now, reminderSent);
        UpdateReminderSignal();
        if (_currentTab is not ("Reminder" or "LocalCalendar")) return;
        var fingerprint = now.ToString("yyyy-MM-dd") + string.Join("|", _state.Reminders.Select(i => i.Id + ReminderSchedule.Status(i, now)));
        if (_reminderFingerprint != fingerprint) { _reminderFingerprint = fingerprint; _reminderWorkspace?.Refresh(); }
    }

    private void UpdateReminderSignal()
    {
        var count = _state.Reminders.Count(i => i.Blink && ReminderSchedule.NeedsAttention(i, DateTime.Now));
        ReminderSignal.Visibility = count > 0 && _currentTab == "Image" ? Visibility.Visible : Visibility.Collapsed;
        ReminderSignalText.Text = $"{count} reminder{(count == 1 ? "" : "s")}";
        RailReminderLight.Visibility = count > 0 ? Visibility.Visible : Visibility.Collapsed;
        ReminderTab.ToolTip = count > 0 ? $"{count} reminders need attention (Alt+3)" : "Reminders (Alt+3)";
        // Keep the tab label readable even if the image is in photo-only mode.
        ReminderTab.Foreground = (System.Windows.Media.Brush)FindResource(count > 0 ? "ErrorText" : "Cream");
        if (count == _signalCount) return;
        _signalCount = count;
        ReminderLight.BeginAnimation(OpacityProperty, null);
        RailReminderLight.BeginAnimation(OpacityProperty, null);
        if (count > 0 && MotionEnabled)
        {
            ReminderLight.BeginAnimation(OpacityProperty, new DoubleAnimation(0.3, 1, TimeSpan.FromMilliseconds(1000)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever });
            RailReminderLight.BeginAnimation(OpacityProperty, new DoubleAnimation(0.3, 1, TimeSpan.FromMilliseconds(1000)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever });
        }
        else ReminderLight.Opacity = RailReminderLight.Opacity = 1;
    }
}
