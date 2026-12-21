using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Dayframe;

/// <summary>How urgent a task is. Drives its colour on the calendar while the widget is set to
/// colour tasks by priority; otherwise it shows only in the task's own editor and tooltip.</summary>
public enum TaskPriority { None, Low, Medium, High }

public sealed class ChecklistTask
{
    // Display-only adapter in the four-day planner. Never persisted as a task.
    [JsonIgnore] internal ActivityEntry? Activity { get; init; }
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Title { get; set; } = "";
    public int Target { get; set; } = 1;
    public int Count { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public TaskTimeRange? Schedule { get; set; }
    public DateTime ProgressDate { get; set; } = DateTime.Today;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? CompletedAt { get; set; }

    // Archive membership is derived, so closing the widget cannot stop the countdown.
    public bool IsArchived(DateTimeOffset now) =>
        Complete && CompletedAt is { } at && now - at >= TimeSpan.FromDays(3);

    internal void SetTaskProgress(int count, DateTimeOffset now)
    {
        Count = Math.Clamp(count, 0, Target);
        CompletedAt = Complete ? CompletedAt ?? now : null;
    }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public HabitHistory? Habit { get; set; }
    public TaskPriority Priority { get; set; }
    /// <summary>The colour the user gave this task, as #RRGGBB, or null to leave the chip to the
    /// priority option or to the colour the task gets from its own id. Written only when set, so a
    /// library made before colours existed stays byte-identical once loaded and saved.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Color { get; set; }

    [JsonIgnore] public bool Complete => Count >= Target;
    [JsonIgnore] public string PriorityLabel => Priority switch
    {
        TaskPriority.High => "High priority", TaskPriority.Medium => "Medium priority",
        TaskPriority.Low => "Low priority", _ => "No priority"
    };
    [JsonIgnore] public bool CanIncrement => !Complete;
    [JsonIgnore] public Visibility IncrementVisibility => Target > 1 ? Visibility.Visible : Visibility.Collapsed;
    [JsonIgnore] public string ProgressLabel => $"{Count}/{Target}";

    public void Normalize(DateTime? day)
    {
        Target = Math.Clamp(Target, 1, 999);
        if (!Enum.IsDefined(Priority)) Priority = TaskPriority.None;
        // Anything unrecognised drops back to no colour rather than throwing on the way in.
        Color = TaskPalette.Clean(Color);
        if (string.IsNullOrEmpty(Id)) Id = Guid.NewGuid().ToString("N");
        if (Schedule is { } range && range.End <= range.Start) Schedule = null;
        Count = Math.Clamp(Count, 0, Target);
        if (day is { } today) HabitTracker.RollTo(this, today);
    }
}

public partial class MainWindow
{
    private bool IsOneTimeList => _currentTab == "Tasks";
    private List<ChecklistTask> CurrentTasks => IsOneTimeList ? _state.OneTimeTasks : _state.DailyTasks;
    internal Func<DateTime> DailyClock { get; set; } = () => DateTime.Now;
    // If midnight could not be saved, keep the old chart and checklist on the same date as their counts.
    private DateTime DailyDisplayDate => _state.DailyTasks.FirstOrDefault() is { Habit: not null } first
        ? first.ProgressDate.Date : DailyClock().Date;
    private ChecklistTask? _editingDaily;
    private bool _editingOneTime;
    private DateTime _dailyViewDate;
    private bool _syncingPreferences;
    private sealed record IntervalChoice(int Seconds, string Label);

    private void SyncPreferences()
    {
        _syncingPreferences = true;
        try
        {
            IntervalBox.SelectedValue = _state.IntervalSeconds;
            TopmostBox.IsChecked = _state.AlwaysOnTop;
            FillBox.IsChecked = _state.FillPhotos;
            MotionBox.IsChecked = !_state.ReduceMotion;
            ((System.Windows.Controls.RadioButton)AccentChoices.Children[_state.AccentIndex]).IsChecked = true;
            (_state.Comfortable ? ComfortableDensity : CompactDensity).IsChecked = true;
            ApplyAppearance();
            GlassSlider.Value = Math.Clamp(_state.CalendarTransparency, 0, 85);
            PriorityColourBox.IsChecked = _state.TaskColorByPriority;
            SyncTodayAndQuickAddPreferences();
        }
        finally { _syncingPreferences = false; }
    }

    private void IntervalBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingPreferences || IntervalBox.SelectedItem is not IntervalChoice choice) return;
        _state.IntervalSeconds = choice.Seconds;
        ApplySettings();
        Save();
    }

    private void TopmostBox_Changed(object sender, RoutedEventArgs e)
    {
        if (_syncingPreferences) return;
        _state.AlwaysOnTop = TopmostBox.IsChecked == true;
        ApplySettings();
        Save();
    }

    private void PriorityColourBox_Changed(object sender, RoutedEventArgs e)
    {
        if (_syncingPreferences) return;
        _state.TaskColorByPriority = PriorityColourBox.IsChecked == true;
        TaskPlanner.ColourByPriority = _state.TaskColorByPriority;
        _todayFingerprint = "";
        Save();
    }

    private void FillBox_Changed(object sender, RoutedEventArgs e)
    {
        if (_syncingPreferences) return;
        _state.FillPhotos = FillBox.IsChecked == true;
        _shownPhoto = null;
        ApplySettings();
        Save();
    }

    private void InitializeHabits()
    {
        ChecklistSwitch.Checked += (_, _) => UpdateDailyMode();
        HabitsSwitch.Checked += (_, _) =>
        {
            _dragGrip?.CancelDrag();
            HabitPanel.Show(_state.DailyTasks, DateOnly.FromDateTime(DailyDisplayDate), reset: true);
            UpdateDailyMode();
        };
        HabitPeriodButton.Click += (_, _) => HabitPanel.TogglePeriod();
        HabitPanel.ModeChanged += UpdateDailyMode;
        HabitPanel.CheckIn += () => { ChecklistSwitch.IsChecked = true; ChecklistSwitch.Focus(); };
        HabitPanel.AddTask += () => { ChecklistSwitch.IsChecked = true; OpenDailyForm(null); };
    }

    private void UpdateDailyMode()
    {
        bool habits = !IsOneTimeList && HabitsSwitch.IsChecked == true;
        bool detail = habits && HabitPanel.IsDetail;
        DailyHeader.Visibility = detail ? Visibility.Collapsed : Visibility.Visible;
        DailyHeader.Margin = new Thickness(0, 0, 0, habits ? 7 : 0);
        DailySwitch.Visibility = IsOneTimeList ? Visibility.Collapsed : Visibility.Visible;
        TaskPageTitle.Visibility = IsOneTimeList ? Visibility.Visible : Visibility.Collapsed;
        HabitPanel.Visibility = habits ? Visibility.Visible : Visibility.Collapsed;
        HabitPeriodButton.Visibility = habits && _state.DailyTasks.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        HabitPeriodButton.Content = HabitPanel.IsMonth ? "Last 7 days   ›" : "Month   ›";
        DailyNew.Visibility = habits || _archiveOpen ? Visibility.Collapsed : Visibility.Visible;
        if (!IsOneTimeList) TaskListBody.Visibility = DailySummary.Visibility = habits ? Visibility.Collapsed : Visibility.Visible;
    }

    private void RefreshDaily()
    {
        _dailyViewDate = DailyDisplayDate;
        var tasks = IsOneTimeList ? VisibleTasks(TaskClock()) : _state.DailyTasks;
        DailyList.ItemsSource = tasks;
        DailyList.Items.Refresh();
        TaskPageTitle.Text = IsOneTimeList ? "Tasks" : "Daily tasks";
        RefreshTaskView(tasks);
        RefreshTaskArchive(tasks);
        if (!IsOneTimeList && HabitsSwitch.IsChecked == true)
            HabitPanel.Show(tasks, DateOnly.FromDateTime(_dailyViewDate));
        UpdateDailyMode();
        GoalEditor.Visibility = IsOneTimeList ? Visibility.Collapsed : Visibility.Visible;
        // The picker takes the slot the daily goal uses, so neither list makes the form taller.
        PriorityEditor.Visibility = IsOneTimeList ? Visibility.Visible : Visibility.Collapsed;
        var count = $"{tasks.Count(t => t.Complete)} of {tasks.Count} done";
        DailySummary.Text = tasks.Count == 0
            ? (IsOneTimeList ? "Add a one-time task." : "Add your first daily task.")
            : (IsOneTimeList ? count : $"{_dailyViewDate:ddd, MMM d}  ·  {count}");
        _todayFingerprint = "";
    }

    private void DailyInput_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        DailyAdd_Click(sender, e);
    }

    private void OpenDailyForm(ChecklistTask? task, TaskTimeRange? suggested = null)
    {
        _editingDaily = task;
        _editingOneTime = IsOneTimeList;
        EditorDelete.Visibility = EditorDone.Visibility = task != null && IsOneTimeList ? Visibility.Visible : Visibility.Collapsed;
        EditorDone.IsChecked = task?.Complete == true;
        ArchiveToggle.IsEnabled = false;
        TaskLogButton.IsEnabled = task == null;
        SetScheduleEditor(task?.Schedule ?? suggested);
        TaskViewToggle.IsEnabled = false;
        TaskPlanner.IsEnabled = false;
        DailyName.Text = task?.Title ?? "";
        DailyTarget.Text = (task?.Target ?? 1).ToString();
        TaskPriorityBox.SelectedItem = task?.Priority ?? TaskPriority.None;
        SetDraftColour(task?.Color);
        DailyAdd.Content = task == null ? "Add task" : "Save";
        DailyError.Visibility = Visibility.Collapsed;
        DailyNew.IsEnabled = false;
        DailySwitch.IsEnabled = false;
        DailyForm.Visibility = Visibility.Visible;
        DailyName.Focus();
        DailyName.SelectAll();
    }

    private void CloseDailyForm()
    {
        TaskColourPopup.IsOpen = false;
        _editingDaily = null;
        DailyForm.Visibility = Visibility.Collapsed;
        DailyNew.IsEnabled = true;
        ArchiveToggle.IsEnabled = TaskLogButton.IsEnabled = true;
        DailySwitch.IsEnabled = true;
        TaskViewToggle.IsEnabled = true;
        TaskPlanner.IsEnabled = true;
        DailyNew.Focus();
    }

    private void DailyNew_Click(object sender, RoutedEventArgs e)
    {
        var day = DateTime.Today;
        if (IsOneTimeList && _state.TaskCalendarMode)
        {
            if (day < TaskPlanner.FirstDay || day >= TaskPlanner.FirstDay.AddDays(4)) day = TaskPlanner.FirstDay;
            OpenDailyForm(null, DefaultRange(day));
        }
        else OpenDailyForm(null);
    }
    private void DailyCancel_Click(object sender, RoutedEventArgs e) => CloseDailyForm();
    private void DailyEdit_Click(object sender, RoutedEventArgs e) =>
        OpenDailyForm((ChecklistTask)((FrameworkElement)sender).DataContext);

    private void DailyAdd_Click(object sender, RoutedEventArgs e)
    {
        var title = DailyName.Text.Trim();
        if (title.Length == 0 || !int.TryParse(DailyTarget.Text, out var goal) || goal is < 1 or > 999)
        {
            DailyError.Visibility = Visibility.Visible;
            DailyError.Text = title.Length == 0 ? "Enter a task name." : "Enter a daily goal from 1 to 999.";
            (title.Length == 0 ? DailyName : DailyTarget).Focus();
            return;
        }
        if (!ReadTaskSchedule(out var schedule)) return;
        if (!IsOneTimeList)
        {
            bool saved;
            if (_editingDaily is { } daily)
            {
                saved = HabitTracker.TryChange(_state.DailyTasks, DailyClock(), () =>
                {
                    daily.Title = title;
                    daily.Target = goal;
                    daily.Count = Math.Min(daily.Count, goal);
                }, SaveQuiet);
                if (saved) RefreshDaily();
            }
            else saved = TryAddDailyTask(title, goal, out _, out _);
            if (saved) CloseDailyForm();
            else
            {
                DailyError.Text = "Could not save. Try again.";
                DailyError.Visibility = Visibility.Visible;
            }
            return;
        }
        var task = _editingDaily ?? new ChecklistTask();
        var before = (task.Schedule, task.Title, task.Target, task.Priority, task.Color, task.Count, task.CompletedAt);
        task.Schedule = schedule;
        task.Title = title;
        task.Target = goal;
        task.Priority = TaskPriorityBox.SelectedItem is TaskPriority level ? level : TaskPriority.None;
        task.Color = _draftTaskColour;
        task.Normalize(null);
        if (_editingDaily == null) CurrentTasks.Add(task);
        else if (task.Complete != (EditorDone.IsChecked == true))
            task.SetTaskProgress(task.Complete ? 0 : task.Target, TaskClock());
        if (!Save())
        {
            if (_editingDaily == null) CurrentTasks.Remove(task);
            else (task.Schedule, task.Title, task.Target, task.Priority, task.Color, task.Count, task.CompletedAt) = before;
            DailyError.Text = "Could not save. Try again.";
            DailyError.Visibility = Visibility.Visible;
            return;
        }
        RefreshDaily();
        CloseDailyForm();
    }

    private void DailyIncrement_Click(object sender, RoutedEventArgs e)
    {
        var task = (ChecklistTask)((FrameworkElement)sender).DataContext;
        if (!IsOneTimeList) { IncrementDailyById(task.Id); return; }
        ChangeTaskProgress(task, task.Count + 1);
    }

    private void DailyCheck_Click(object sender, RoutedEventArgs e)
    {
        var task = (ChecklistTask)((FrameworkElement)sender).DataContext;
        if (!IsOneTimeList) { ToggleDailyById(task.Id); return; }
        ToggleTask(task);
    }

    private void EditorDelete_Click(object sender, RoutedEventArgs e)
    {
        if (_editingDaily != null) DeleteTask(_editingDaily);
    }

    private void DailyDelete_Click(object sender, RoutedEventArgs e) =>
        DeleteTask((ChecklistTask)((FrameworkElement)sender).DataContext);

    private void DeleteTask(ChecklistTask task) => DeleteTask(task, message =>
        MessageBox.Show(this, message, "Remove task", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes);

    internal void DeleteTask(ChecklistTask task, Func<string, bool> confirm)
    {
        var tasks = CurrentTasks;
        var index = tasks.IndexOf(task);
        if (index < 0) return;
        var warning = IsOneTimeList ? "" : "\nThis will also delete this task’s entire habit history.";
        if (!confirm($"Remove ‘{task.Title}’ from this list?{warning}")) return;
        if (!IsOneTimeList)
        {
            if (HabitTracker.TryChange(tasks, DailyClock(), () => tasks.Remove(task), Save) && task == _editingDaily)
                CloseDailyForm();
            RefreshDaily();
            return;
        }
        tasks.RemoveAt(index);
        if (!Save()) tasks.Insert(index, task);
        else if (task == _editingDaily) CloseDailyForm();
        RefreshDaily();
    }
}
