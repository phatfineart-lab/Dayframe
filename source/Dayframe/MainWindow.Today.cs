using Microsoft.Win32;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Brushes = System.Windows.Media.Brushes;
using Button = System.Windows.Controls.Button;
using CheckBox = System.Windows.Controls.CheckBox;
using Color = System.Windows.Media.Color;
using ColorConverter = System.Windows.Media.ColorConverter;
using PathShape = System.Windows.Shapes.Path;

namespace Dayframe;

public partial class MainWindow
{
    private sealed record StartPageChoice(string Key, string Label);

    private IGlobalHotkeyService _hotkeyService = IsTestHost
        ? new SimulatedGlobalHotkeyService()
        : new Win32GlobalHotkeyService();
    private QuickAddWindow? _quickAdd;
    private DateTime _todayViewDate = DateTime.Today;
    private string _todayFingerprint = "";
    private bool _recordingShortcut;
    private string _hotkeyError = "";

    internal QuickAddWindow? ActiveQuickAdd => _quickAdd;
    internal IGlobalHotkeyService HotkeyService => _hotkeyService;

    private void InitializeTodayAndQuickAdd()
    {
        StartPageBox.ItemsSource = new[]
        {
            new StartPageChoice("LastUsed", "Last used"),
            new StartPageChoice("Today", "Today"),
            new StartPageChoice("Image", "Image"),
            new StartPageChoice("Music", "Music"),
            new StartPageChoice("Focus", "Focus"),
            new StartPageChoice("Reminder", "Reminder"),
            new StartPageChoice("Calendar", "Calendar"),
            new StartPageChoice("Daily", "Daily"),
            new StartPageChoice("Tasks", "Tasks"),
            new StartPageChoice("Settings", "Settings")
        };
        _hotkeyService.Pressed += OnGlobalHotkeyPressed;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        SizeChanged += (_, _) =>
        {
            if (_currentTab == "Today" && IsVisible) RefreshToday();
        };
        SyncGlobalHotkey();
    }

    private void DisposeTodayAndQuickAdd()
    {
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        _hotkeyService.Pressed -= OnGlobalHotkeyPressed;
        _hotkeyService.Dispose();
        if (_quickAdd != null)
        {
            var popup = _quickAdd;
            _quickAdd = null;
            popup.Close();
        }
    }

    private void OnGlobalHotkeyPressed() =>
        Dispatcher.BeginInvoke(() => OpenQuickAdd(fromHotkey: true));

    private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode != PowerModes.Resume) return;
        Dispatcher.BeginInvoke(() =>
        {
            NormalizeDailyForToday(persistIfChanged: true);
            if (_currentTab == "Daily") RefreshDaily();
            if (_currentTab == "Today") RefreshToday(force: true);
            TickReminders();
        });
    }

    internal bool NormalizeDailyForToday(bool persistIfChanged)
    {
        var today = DateTime.Today;
        var rolledOver = _state.DailyTasks.Any(t => t.ProgressDate.Date != today);
        if (rolledOver)
        {
            foreach (var task in _state.DailyTasks) task.Normalize(today);
            if (persistIfChanged) Save();
        }
        _todayViewDate = today;
        return rolledOver;
    }

    private void SyncTodayAndQuickAddPreferences()
    {
        StartPageBox.SelectedValue = TodayBuilder.NormalizeStartPage(_state.StartPage) ?? "LastUsed";
        QuickAddEnabledBox.IsChecked = _state.GlobalQuickAddEnabled;
        _state.GlobalQuickAddShortcut = GlobalHotkeyShortcut.Normalize(_state.GlobalQuickAddShortcut);
        UpdateQuickAddSettingsUi();
    }

    private void UpdateQuickAddSettingsUi()
    {
        if (QuickAddShortcutButton == null) return;
        var shortcutText = GlobalHotkeyShortcut.Normalize(_state.GlobalQuickAddShortcut);
        QuickAddShortcutButton.Content = _recordingShortcut ? "Press keys… (Esc)" : shortcutText;
        QuickAddShortcutButton.Background = (Brush)FindResource(_recordingShortcut ? "IrisSelection" : "GlassFill");
        QuickAddShortcutButton.IsEnabled = _state.GlobalQuickAddEnabled;
        QuickAddResetButton.IsEnabled = _state.GlobalQuickAddEnabled &&
            !string.Equals(shortcutText, GlobalHotkeyShortcut.DefaultText, StringComparison.OrdinalIgnoreCase);

        if (TodayQuickAddButton != null)
            TodayQuickAddButton.ToolTip = _state.GlobalQuickAddEnabled && _hotkeyService.IsRegistered
                ? $"Quick Add ({shortcutText})"
                : "Quick Add";

        if (_recordingShortcut)
        {
            QuickAddStatusText.Text = "Press a modifier (Ctrl, Alt, or Shift) + key. Press Esc to cancel.";
            QuickAddStatusText.Foreground = (Brush)FindResource("Gold");
            QuickAddStatusText.Visibility = Visibility.Visible;
        }
        else if (!string.IsNullOrEmpty(_hotkeyError))
        {
            QuickAddStatusText.Text = _hotkeyError;
            QuickAddStatusText.Foreground = (Brush)FindResource("ErrorText");
            QuickAddStatusText.Visibility = Visibility.Visible;
        }
        else
        {
            QuickAddStatusText.Text = "";
            QuickAddStatusText.Visibility = Visibility.Collapsed;
        }
        UpdateSettingsStatus();
    }

    internal void SyncGlobalHotkey()
    {
        _hotkeyError = "";
        if (!_state.GlobalQuickAddEnabled)
        {
            _hotkeyService.Unregister();
            UpdateQuickAddSettingsUi();
            return;
        }
        if (!GlobalHotkeyShortcut.TryParse(_state.GlobalQuickAddShortcut, out var shortcut, out var parseError))
        {
            shortcut = GlobalHotkeyShortcut.Default;
            _state.GlobalQuickAddShortcut = GlobalHotkeyShortcut.DefaultText;
            _hotkeyError = parseError;
        }
        if (!_hotkeyService.TryRegister(shortcut, out var regError))
            _hotkeyError = regError;
        UpdateQuickAddSettingsUi();
    }

    private void StartPageBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingPreferences || StartPageBox.SelectedItem is not StartPageChoice choice) return;
        _state.StartPage = choice.Key == "LastUsed" ? null : TodayBuilder.NormalizeStartPage(choice.Key);
        Save();
    }

    private void QuickAddEnabled_Changed(object sender, RoutedEventArgs e)
    {
        if (_syncingPreferences || !IsLoaded) return;
        _recordingShortcut = false;
        _state.GlobalQuickAddEnabled = QuickAddEnabledBox.IsChecked == true;
        SyncGlobalHotkey();
        Save();
    }

    private void QuickAddShortcut_Click(object sender, RoutedEventArgs e)
    {
        if (!_state.GlobalQuickAddEnabled) return;
        _recordingShortcut = !_recordingShortcut;
        if (_recordingShortcut) _hotkeyError = "";
        UpdateQuickAddSettingsUi();
        if (_recordingShortcut) QuickAddShortcutButton.Focus();
    }

    private void QuickAddShortcut_LostFocus(object sender, RoutedEventArgs e)
    {
        if (!_recordingShortcut) return;
        _recordingShortcut = false;
        UpdateQuickAddSettingsUi();
    }

    private void QuickAddShortcut_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (!_recordingShortcut) return;
        if (e.Key == Key.ImeProcessed) return;
        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.Escape)
        {
            _recordingShortcut = false;
            UpdateQuickAddSettingsUi();
            return;
        }
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
            or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
            return;

        ApplyShortcutChange(Keyboard.Modifiers, key);
    }

    internal bool ApplyShortcutChange(ModifierKeys modifiers, Key key)
    {
        _recordingShortcut = false;
        if (!GlobalHotkeyShortcut.TryValidate(modifiers, key, out var candidate, out var error))
        {
            _hotkeyError = error;
            UpdateQuickAddSettingsUi();
            return false;
        }
        return CommitShortcut(candidate!);
    }

    private void QuickAddReset_Click(object sender, RoutedEventArgs e)
    {
        _recordingShortcut = false;
        CommitShortcut(GlobalHotkeyShortcut.Default);
    }

    private bool CommitShortcut(GlobalHotkeyShortcut candidate)
    {
        var previous = _state.GlobalQuickAddShortcut;
        if (_state.GlobalQuickAddEnabled)
        {
            if (!_hotkeyService.TryRegister(candidate, out var error))
            {
                // Preserve the previous working shortcut whenever registration of the new one fails.
                _hotkeyError = _hotkeyService.IsRegistered && !string.IsNullOrEmpty(previous)
                    ? $"{error} Kept {previous}."
                    : error;
                UpdateQuickAddSettingsUi();
                return false;
            }
        }
        _hotkeyError = "";
        _state.GlobalQuickAddShortcut = candidate.ToString();
        if (!Save())
        {
            _state.GlobalQuickAddShortcut = previous;
            SyncGlobalHotkey();
            return false;
        }
        UpdateQuickAddSettingsUi();
        return true;
    }

    public QuickAddWindow OpenQuickAdd(bool fromHotkey = false)
    {
        if (_quickAdd != null && _quickAdd.IsLoaded)
        {
            _quickAdd.FocusDraft();
            return _quickAdd;
        }
        // Never activate or move MainWindow; if Dayframe is hidden in the tray, keep it hidden.
        var externalForeground = fromHotkey && !IsTestHost ? QuickAddWindow.CaptureExternalForeground() : IntPtr.Zero;
        var popup = new QuickAddWindow(this, externalForeground, restoreFocus: fromHotkey && !IsTestHost)
        {
            ShowActivated = !IsTestHost
        };
        popup.Closed += (_, _) =>
        {
            if (ReferenceEquals(_quickAdd, popup)) _quickAdd = null;
        };
        _quickAdd = popup;
        popup.Show();
        if (!IsTestHost) popup.FocusDraft();
        return popup;
    }

    // ---- Shared, target-explicit mutations used by Today & Quick Add (never rely on _currentTab) ----

    internal bool TryAddOneTimeTask(string title, TaskTimeRange? schedule, TaskPriority priority, string? color,
        out ChecklistTask? created, out string error)
    {
        created = null;
        var clean = title.Trim();
        if (clean.Length == 0) { error = "Enter a task name."; return false; }
        if (schedule != null && schedule.End <= schedule.Start)
        {
            error = "End time must be later than start time.";
            return false;
        }
        var task = new ChecklistTask
        {
            Title = clean,
            Target = 1,
            Schedule = schedule,
            Priority = priority,
            Color = TaskPalette.Clean(color)
        };
        task.Normalize(null);
        _state.OneTimeTasks.Add(task);
        if (!SaveQuiet())
        {
            _state.OneTimeTasks.Remove(task);
            error = "Could not save changes. Your draft was kept — please try again.";
            return false;
        }
        created = task;
        error = "";
        if (_currentTab == "Tasks") RefreshDaily();
        else if (_state.TaskCalendarMode) TaskPlanner.SetTasks(_state.OneTimeTasks);
        RefreshToday(force: true);
        return true;
    }

    internal bool TryAddDailyTask(string title, int target, out ChecklistTask? created, out string error)
    {
        created = null;
        var clean = title.Trim();
        if (clean.Length == 0) { error = "Enter a daily task name."; return false; }
        if (target is < 1 or > 999) { error = "Enter a daily goal from 1 to 999."; return false; }

        var today = DateTime.Today;
        foreach (var existing in _state.DailyTasks) existing.Normalize(today);
        var task = new ChecklistTask { Title = clean, Target = target, ProgressDate = today };
        task.Normalize(today);
        _state.DailyTasks.Add(task);
        if (!SaveQuiet())
        {
            _state.DailyTasks.Remove(task);
            error = "Could not save changes. Your draft was kept — please try again.";
            return false;
        }
        created = task;
        error = "";
        _todayViewDate = today;
        if (_currentTab == "Daily") RefreshDaily();
        RefreshToday(force: true);
        return true;
    }

    internal IReadOnlyList<AlertPreset> AlertPresets => _state.AlertPresets;

    internal bool TrySaveAlertPreset(AlertPreset preset)
    {
        var index = _state.AlertPresets.FindIndex(p => p.Kind == preset.Kind);
        var previous = index >= 0 ? _state.AlertPresets[index] : null;
        if (index >= 0) _state.AlertPresets[index] = preset; else _state.AlertPresets.Add(preset);
        if (SaveQuiet()) return true;
        if (previous != null) _state.AlertPresets[index] = previous; else _state.AlertPresets.Remove(preset);
        return false;
    }

    internal bool TryAddReminder(ReminderItem draft, out string error)
    {
        if (string.IsNullOrWhiteSpace(draft.Title)) { error = "Enter a name for this reminder."; return false; }
        if (draft.ScheduleStart.Year is < 1900 or > 2099) { error = "Choose a valid due date (1900–2099)."; return false; }
        var item = draft.Copy();
        item.Title = item.Title.Trim();
        item.Completed = false;
        item.OccurrenceIndex = 0;
        item.LastNotificationKey = "";
        ReminderSchedule.Normalize(item);
        SubscriptionLedger.PrepareNew(item);
        _state.Reminders.Add(item);
        if (!SaveQuiet())
        {
            _state.Reminders.Remove(item);
            error = "Could not save changes. Your draft was kept — please try again.";
            return false;
        }
        error = "";
        _reminderWorkspace?.Refresh();
        UpdateReminderSignal();
        RefreshToday(force: true);
        return true;
    }

    internal bool ToggleDailyById(string taskId)
    {
        var today = DateTime.Today;
        var task = _state.DailyTasks.FirstOrDefault(t => t.Id == taskId);
        if (task == null) return false;
        var snapshots = _state.DailyTasks.Select(t => (t, t.Count, t.ProgressDate)).ToList();
        foreach (var item in _state.DailyTasks) item.Normalize(today);
        task.Count = task.Complete ? 0 : task.Target;
        if (!Save())
        {
            foreach (var (t, c, d) in snapshots) { t.Count = c; t.ProgressDate = d; }
            return false;
        }
        _todayViewDate = today;
        if (_currentTab == "Daily") RefreshDaily();
        RefreshToday(force: true);
        return true;
    }

    internal bool IncrementDailyById(string taskId)
    {
        var today = DateTime.Today;
        var task = _state.DailyTasks.FirstOrDefault(t => t.Id == taskId);
        if (task == null) return false;
        var snapshots = _state.DailyTasks.Select(t => (t, t.Count, t.ProgressDate)).ToList();
        foreach (var item in _state.DailyTasks) item.Normalize(today);
        if (task.Complete) return true;
        task.Count = Math.Min(task.Count + 1, task.Target);
        if (!Save())
        {
            foreach (var (t, c, d) in snapshots) { t.Count = c; t.ProgressDate = d; }
            return false;
        }
        _todayViewDate = today;
        if (_currentTab == "Daily") RefreshDaily();
        RefreshToday(force: true);
        return true;
    }

    internal void OpenTaskById(string taskId)
    {
        var task = _state.OneTimeTasks.FirstOrDefault(t => t.Id == taskId);
        if (task == null) { SelectPage("Tasks"); return; }
        SelectPage("Tasks");
        OpenDailyForm(task);
    }

    internal void OpenDailyById(string taskId)
    {
        var task = _state.DailyTasks.FirstOrDefault(t => t.Id == taskId);
        if (task == null) { SelectPage("Daily"); return; }
        SelectPage("Daily");
        OpenDailyForm(task);
    }

    internal void OpenReminderById(string reminderId)
    {
        var item = _state.Reminders.FirstOrDefault(r => r.Id == reminderId);
        if (item == null) { SelectPage("Reminder"); return; }
        _reminderWorkspace?.Edit(item);
        RefreshToday(force: true);
    }

    // ---- Today page rendering ----

    internal void RefreshToday(bool force = false, DateTime? nowOverride = null)
    {
        if (TodayPage == null) return;
        var now = nowOverride ?? DateTime.Now;
        var compact = ActualHeight <= 480 || Height <= 480;
        var maxTasks = compact ? 2 : 4;
        var maxDaily = compact ? 2 : 4;
        var maxReminders = compact ? 1 : 3;

        var snapshot = TodayBuilder.Build(_state, now);
        var fp = BuildTodayFingerprint(snapshot, maxTasks, maxDaily, maxReminders);
        if (!force && fp == _todayFingerprint) return;
        _todayFingerprint = fp;

        TodayGreeting.Text = snapshot.Greeting;
        TodayDateText.Text = snapshot.DateLabel;

        // Progress card
        if (snapshot.HasPlan)
        {
            TodayProgressLabel.Text = "Today's progress";
            TodayProgressValue.Text = snapshot.ProgressSummary;
            TodayProgressValue.Visibility = Visibility.Visible;
            TodayEmptyQuickAdd.Visibility = Visibility.Collapsed;
            TodayProgressScale.ScaleX = Math.Clamp(snapshot.Percent / 100.0, 0, 1);
        }
        else
        {
            TodayProgressLabel.Text = "Nothing planned yet";
            TodayProgressValue.Text = "";
            TodayProgressValue.Visibility = Visibility.Collapsed;
            TodayEmptyQuickAdd.Visibility = Visibility.Visible;
            TodayProgressScale.ScaleX = 0;
        }

        // Up next card
        if (snapshot.UnscheduledTaskCount > 0)
        {
            TodayUnscheduledButton.Content = $"{snapshot.UnscheduledTaskCount} unscheduled";
            TodayUnscheduledButton.Visibility = Visibility.Visible;
        }
        else
        {
            TodayUnscheduledButton.Visibility = Visibility.Collapsed;
        }

        var visibleTasks = snapshot.UpNextTasks.Take(maxTasks).ToList();
        var hiddenTasks = snapshot.UpNextTasks.Count - visibleTasks.Count;
        TodayTasksViewAll.Content = snapshot.UpNextTasks.Count == 0
            ? "Open Tasks ›"
            : hiddenTasks > 0 ? $"View all (+{hiddenTasks}) ›" : "View all ›";
        AutomationProperties.SetName(TodayTasksViewAll,
            hiddenTasks > 0 ? $"View all tasks, {hiddenTasks} more" : "Open Tasks");

        TodayTasksRows.Children.Clear();
        TodayTasksEmpty.Visibility = visibleTasks.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        for (var i = 0; i < visibleTasks.Count; i++)
            TodayTasksRows.Children.Add(BuildTodayTaskRow(visibleTasks[i], isLast: i == visibleTasks.Count - 1));

        // Daily card
        TodayDailyCount.Text = snapshot.DailyTotalCount > 0 ? $"{snapshot.DailyCompletedCount}/{snapshot.DailyTotalCount}" : "";
        var visibleDaily = snapshot.DailyItems.Take(maxDaily).ToList();
        var hiddenDaily = snapshot.DailyItems.Count - visibleDaily.Count;
        TodayDailyViewAll.Content = snapshot.DailyItems.Count == 0
            ? "Open Daily ›"
            : hiddenDaily > 0 ? $"View all (+{hiddenDaily}) ›" : "View all ›";
        AutomationProperties.SetName(TodayDailyViewAll,
            hiddenDaily > 0 ? $"View all daily habits, {hiddenDaily} more" : "Open Daily");

        TodayDailyRows.Children.Clear();
        TodayDailyEmpty.Visibility = visibleDaily.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        for (var i = 0; i < visibleDaily.Count; i++)
            TodayDailyRows.Children.Add(BuildTodayDailyRow(visibleDaily[i], isLast: i == visibleDaily.Count - 1));

        // Upcoming reminders card
        var visibleReminders = snapshot.Reminders.Take(maxReminders).ToList();
        var hiddenReminders = snapshot.Reminders.Count - visibleReminders.Count;
        TodayRemindersViewAll.Content = snapshot.Reminders.Count == 0
            ? "Open Reminders ›"
            : hiddenReminders > 0 ? $"View all (+{hiddenReminders}) ›" : "View all ›";
        AutomationProperties.SetName(TodayRemindersViewAll,
            hiddenReminders > 0 ? $"View all reminders, {hiddenReminders} more" : "Open Reminders");

        TodayRemindersRows.Children.Clear();
        TodayRemindersEmpty.Visibility = visibleReminders.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        for (var i = 0; i < visibleReminders.Count; i++)
            TodayRemindersRows.Children.Add(BuildTodayReminderRow(visibleReminders[i], isLast: i == visibleReminders.Count - 1));
    }

    private string BuildTodayFingerprint(TodaySnapshot s, int maxTasks, int maxDaily, int maxReminders) =>
        string.Join("|",
            s.Greeting, s.DateLabel, s.CompletedCount, s.TotalCount, s.UnscheduledTaskCount,
            _state.Comfortable, _state.TaskColorByPriority, _state.AccentIndex,
            maxTasks, maxDaily, maxReminders,
            string.Join(",", s.UpNextTasks.Take(maxTasks).Select(t => $"{t.TaskId}:{t.Task.Title}:{t.State}:{t.TimeBadge}:{t.Task.Color}:{t.Task.Priority}")),
            string.Join(",", s.DailyItems.Take(maxDaily).Select(d => $"{d.TaskId}:{d.Title}:{d.Count}/{d.Target}")),
            string.Join(",", s.Reminders.Take(maxReminders).Select(r => $"{r.ReminderId}:{r.Item.Title}:{r.BadgeText}:{r.SecondaryLine}")));

    private UIElement BuildTodayTaskRow(TodayTaskEntry entry, bool isLast)
    {
        var rowHeight = _state.Comfortable ? 32d : 28d;
        var grid = new Grid { Height = rowHeight };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var barBrush = entry.State == TodayTaskState.Overdue
            ? PaintHex("#C5221F")
            : TaskCalendarView.ChipBrush(entry.Task, edge: true, byPriority: _state.TaskColorByPriority);
        var bar = new Border
        {
            Width = 3.5,
            Background = barBrush,
            CornerRadius = new CornerRadius(1.75),
            Margin = new Thickness(5, 5, 0, 5)
        };
        grid.Children.Add(bar);

        var title = new TextBlock
        {
            Text = entry.Task.Title,
            FontSize = 11.5,
            FontWeight = entry.State == TodayTaskState.Overdue ? FontWeights.SemiBold : FontWeights.Medium,
            Foreground = (Brush)FindResource("Cream"),
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(7, 0, 6, 0)
        };
        Grid.SetColumn(title, 1);
        grid.Children.Add(title);

        var (pillBg, pillFg, pillEdge) = entry.State switch
        {
            TodayTaskState.Overdue => ("#EBF5D5E5", "#8F3155", "#B67D98"),
            TodayTaskState.InProgress => ("#EBF0F7FF", "#1952B8", "#8AB4F8"),
            _ => ("#B8FFFFFF", "#43517B", "#C8D3EC")
        };
        var badge = new Border
        {
            Background = PaintHex(pillBg),
            BorderBrush = PaintHex(pillEdge),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(5, 1, 5, 1),
            Margin = new Thickness(0, 0, 5, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = entry.TimeBadge,
                FontSize = 9.8,
                FontWeight = FontWeights.SemiBold,
                Foreground = PaintHex(pillFg)
            }
        };
        Grid.SetColumn(badge, 2);
        grid.Children.Add(badge);

        var button = new Button
        {
            Style = (Style)FindResource("TodayRowButton"),
            Content = grid,
            Margin = new Thickness(0, 0, 0, isLast ? 0 : 3),
            Tag = entry.TaskId,
            ToolTip = entry.DetailTooltip
        };
        AutomationProperties.SetName(button, $"Open task {entry.Task.Title}, {entry.TimeBadge}");
        button.Click += (_, _) => OpenTaskById(entry.TaskId);
        return button;
    }

    private UIElement BuildTodayDailyRow(TodayDailyEntry entry, bool isLast)
    {
        var rowHeight = _state.Comfortable ? 31d : 27d;
        var container = new Border
        {
            Background = PaintHex("#82FFFFFF"),
            BorderBrush = PaintHex("#B8FFFFFF"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Height = rowHeight,
            Padding = new Thickness(6, 0, 4, 0),
            Margin = new Thickness(0, 0, 0, isLast ? 0 : 3)
        };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var check = new CheckBox
        {
            IsChecked = entry.Complete,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 4, 0),
            Tag = entry.TaskId,
            ToolTip = entry.Complete ? "Mark incomplete" : "Mark done"
        };
        AutomationProperties.SetName(check, entry.Title);
        check.Click += (_, _) => ToggleDailyById(entry.TaskId);
        grid.Children.Add(check);

        var nameBtn = new Button
        {
            Style = (Style)FindResource("TodayLinkButton"),
            HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch,
            HorizontalContentAlignment = System.Windows.HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            Padding = new Thickness(2, 1, 4, 1),
            Foreground = (Brush)FindResource(entry.Complete ? "Muted" : "Cream"),
            ToolTip = entry.Target > 1 ? $"{entry.Title} ({entry.ProgressLabel}) — click to edit" : $"{entry.Title} — click to edit",
            Tag = entry.TaskId,
            Content = new TextBlock
            {
                Text = entry.Title,
                FontSize = 11.5,
                FontWeight = FontWeights.Medium,
                TextTrimming = TextTrimming.CharacterEllipsis,
                TextDecorations = entry.Complete ? TextDecorations.Strikethrough : null
            }
        };
        AutomationProperties.SetName(nameBtn, $"Open daily {entry.Title}");
        nameBtn.Click += (_, _) => OpenDailyById(entry.TaskId);
        Grid.SetColumn(nameBtn, 1);
        grid.Children.Add(nameBtn);

        if (entry.Target > 1)
        {
            var frac = new TextBlock
            {
                Text = entry.ProgressLabel,
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = (Brush)FindResource("Muted"),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(2, 0, 5, 0)
            };
            Grid.SetColumn(frac, 2);
            grid.Children.Add(frac);

            var inc = new Button
            {
                Style = (Style)FindResource("FlatButton"),
                Content = "+1",
                Height = 21,
                Padding = new Thickness(6, 0, 6, 0),
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold,
                IsEnabled = entry.CanIncrement,
                VerticalAlignment = VerticalAlignment.Center,
                Tag = entry.TaskId,
                ToolTip = "Log one unit"
            };
            AutomationProperties.SetName(inc, $"Increment {entry.Title}, {entry.ProgressLabel}");
            inc.Click += (_, _) => IncrementDailyById(entry.TaskId);
            Grid.SetColumn(inc, 3);
            grid.Children.Add(inc);
        }

        container.Child = grid;
        return container;
    }

    private UIElement BuildTodayReminderRow(TodayReminderEntry entry, bool isLast)
    {
        var grid = new Grid { MinHeight = _state.Comfortable ? 38 : 34, Margin = new Thickness(6, 2, 5, 2) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var (pathData, ink) = entry.Item.Kind switch
        {
            ReminderKind.CreditCard or ReminderKind.Bill => ("M2,4 H20 Q22,4 22,6 V17 Q22,19 20,19 H3 Q1,19 1,17 V6 Q1,4 2,4 Z M1,9 H22 M5,15 H10", "#7733AD"),
            ReminderKind.Subscription => ("M4,15 V4 Q4,3 5,3 H19 Q20,3 20,4 V15 M3,15 H21 L23,19 H1 Z", "#AA4C12"),
            ReminderKind.OilChange => ("M2,17 V11 L5,5 H19 L22,11 V17 H2 Z M3,11 H21 M5,14 H7 M17,14 H19 M5,17 V20 M19,17 V20", "#225ACA"),
            ReminderKind.Invoice => ("M5,2 H16 L20,6 V21 H5 Z M9,9 H16 M9,13 H16 M9,17 H13", "#6353B0"),
            ReminderKind.Birthday or ReminderKind.Anniversary or ReminderKind.Ceremony => ("M2,8 H22 V12 H2 Z M4,12 V21 H20 V12 M12,8 V21 M12,8 C1,8 3,-4 12,8 C21,-4 23,8 12,8", "#18795C"),
            _ => ("M3,17 Q6,15 6,10 A6,6 0 1 1 18,10 Q18,15 21,17 Z M10,20 Q12,23 14,20 M12,2 V4", "#5942A2")
        };

        var icon = new PathShape
        {
            Data = Geometry.Parse(pathData),
            Width = 17,
            Height = 16,
            Stretch = Stretch.Uniform,
            Stroke = PaintHex(ink),
            StrokeThickness = 1.65,
            StrokeLineJoin = PenLineJoin.Round,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 7, 0)
        };
        grid.Children.Add(icon);

        var textStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
        textStack.Children.Add(new TextBlock
        {
            Text = entry.Item.Title,
            FontSize = 11.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = (Brush)FindResource("Cream"),
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        textStack.Children.Add(new TextBlock
        {
            Text = entry.SecondaryLine,
            FontSize = 10,
            FontWeight = entry.IsCancellation || entry.IsOverdue ? FontWeights.SemiBold : FontWeights.Normal,
            Foreground = entry.IsCancellation ? PaintHex("#8E410C")
                : entry.IsOverdue ? (Brush)FindResource("ErrorText")
                : (Brush)FindResource("Muted"),
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        Grid.SetColumn(textStack, 1);
        grid.Children.Add(textStack);

        var (pillBg, pillFg, pillEdge) = entry.IsCancellation
            ? (entry.IsOverdue ? ("#F5D5E5", "#8F3155", "#B67D98") : ("#FEE8CE", "#8E410C", "#D69354"))
            : entry.IsOverdue
                ? ("#F5D5E5", "#8F3155", "#B67D98")
                : entry.Item.Kind == ReminderKind.Subscription
                    ? ("#EDE6FC", "#514D91", "#BEB2E6")
                    : ("#DCEAF9", "#343C65", "#B2C4E6");

        var badge = new Border
        {
            Background = PaintHex(pillBg),
            BorderBrush = PaintHex(pillEdge),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(6, 1.5, 6, 1.5),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = entry.BadgeText,
                FontSize = 9.8,
                FontWeight = FontWeights.SemiBold,
                Foreground = PaintHex(pillFg)
            }
        };
        Grid.SetColumn(badge, 2);
        grid.Children.Add(badge);

        var button = new Button
        {
            Style = (Style)FindResource("TodayRowButton"),
            Content = grid,
            Margin = new Thickness(0, 0, 0, isLast ? 0 : 3),
            Tag = entry.ReminderId,
            ToolTip = entry.DetailTooltip
        };
        AutomationProperties.SetName(button, $"Open reminder {entry.Item.Title}, {entry.SecondaryLine}");
        button.Click += (_, _) => OpenReminderById(entry.ReminderId);
        return button;
    }

    private static Brush PaintHex(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }

    private void TodayQuickAdd_Click(object sender, RoutedEventArgs e) => OpenQuickAdd(fromHotkey: false);
    private void TodayViewTasks_Click(object sender, RoutedEventArgs e) => SelectPage("Tasks");
    private void TodayViewDaily_Click(object sender, RoutedEventArgs e) => SelectPage("Daily");
    private void TodayViewReminders_Click(object sender, RoutedEventArgs e) => SelectPage("Reminder");
}
