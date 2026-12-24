using System.Globalization;
using System.Windows;
using System.Windows.Controls;

namespace Dayframe;

public partial class MainWindow
{
    private bool _loadingSchedule;
    private DateTime? _previousStartDate;
    private TimeOnly? _previousStartTime;

    private void InitializeTaskPlanner()
    {
        var times = Enumerable.Range(0, 48).Select(i => $"{i / 2:00}:{i % 2 * 30:00}").ToList();
        TaskStartTime.ItemsSource = TaskEndTime.ItemsSource = times;
        TaskStartTime.LostKeyboardFocus += (_, _) => AdjustEndTime();
        TaskStartTime.DropDownClosed += (_, _) => AdjustEndTime();
        TaskPriorityBox.ItemsSource = new[] { TaskPriority.None, TaskPriority.Low, TaskPriority.Medium, TaskPriority.High };
        TaskPlanner.HourHeight = _state.TaskHourHeight;
        TaskPlanner.ColourByPriority = _state.TaskColorByPriority;
        // Zooming is a pointer gesture, so it arrives in bursts. The shared debounce saves once.
        TaskPlanner.ZoomChanged += () =>
        {
            _state.TaskHourHeight = TaskPlanner.HourHeight;
            _geometryTimer.Stop();
            _geometryTimer.Start();
        };
        TaskPlanner.DeleteRequested += DeleteTask;
        TaskPlanner.CompletionRequested += ToggleTask;
        TaskPlanner.EditRequested += task =>
        {
            if (task.Activity is { } entry) OpenActivity(entry.Start, entry, false);
            else OpenDailyForm(task);
        };
        TaskPlanner.RangeChanged += (task, range) =>
        {
            if (task.Activity is { } entry)
            {
                ActivityLog.Change(_state, entry, entry with { Start = range.Start, End = range.End }, Save);
                RefreshDaily();
                return;
            }
            var before = task.Schedule;
            task.Schedule = range;
            if (!Save()) task.Schedule = before;
            RefreshDaily();
        };
        TaskPlanner.RangeRequested += (start, end) => OpenDailyForm(null, new TaskTimeRange { Start = start, End = end });
    }

    private void RefreshTaskView(List<ChecklistTask> tasks)
    {
        bool calendar = IsOneTimeList && !_archiveOpen && _state.TaskCalendarMode;
        TaskPageTitle.Foreground = (System.Windows.Media.Brush)FindResource(IsOneTimeList ? "Cream" : "HeadingWhite");
        TaskPageTitle.FontSize = IsOneTimeList ? 23 : 21;
        DailyNew.Height = TaskViewToggle.Height = IsOneTimeList ? 33 : 28;
        DailyNew.Background = (System.Windows.Media.Brush)FindResource(IsOneTimeList ? "IrisSelection" : "SelectedGlass");
        TaskViewToggle.Padding = new Thickness(13, 2, 13, 2);
        TaskViewToggle.Visibility = IsOneTimeList && !_archiveOpen ? Visibility.Visible : Visibility.Collapsed;
        TaskViewToggle.Content = calendar ? "List" : "4-day view";
        TaskViewToggle.ToolTip = calendar ? "Show task list" : "Show four-day calendar";
        TaskListBody.Visibility = DailySummary.Visibility = calendar || _archiveOpen ? Visibility.Collapsed : Visibility.Visible;
        TaskPlanner.Margin = new Thickness(0, 8, 0, 0);
        TaskPlanner.Visibility = calendar ? Visibility.Visible : Visibility.Collapsed;
        TaskPlanner.ColourByPriority = _state.TaskColorByPriority;
        TaskLogButton.Visibility = calendar ? Visibility.Visible : Visibility.Collapsed;
        if (calendar) TaskPlanner.SetTasks(tasks, _state.Activities);
    }

    private void TaskLog_Click(object sender, RoutedEventArgs e)
    {
        TaskTimeRange? range = null;
        string? name = null;
        if (DailyForm.IsVisible)
        {
            if (_editingDaily != null || !ReadTaskSchedule(out range)) return;
            name = DailyName.Text;
            CloseDailyForm();
        }
        var day = TaskPlanner.FirstDay;
        if (DateTime.Today >= day && DateTime.Today < day.AddDays(4)) day = DateTime.Today;
        OpenActivity(range?.Start ?? day, null, false, range, name);
    }

    private void TaskViewToggle_Click(object sender, RoutedEventArgs e)
    {
        _state.TaskCalendarMode = !_state.TaskCalendarMode;
        RefreshDaily();
        Save();
    }

    internal static TaskTimeRange DefaultTaskRange(DateTime day) => DefaultRange(day);

    private static TaskTimeRange DefaultRange(DateTime day)
    {
        var now = DateTime.Now;
        var start = day.Date.AddMinutes(Math.Min(23 * 60 + 30, Math.Ceiling(now.TimeOfDay.TotalMinutes / 30) * 30));
        return new TaskTimeRange { Start = start, End = start.AddMinutes(30) };
    }

    private void SetScheduleEditor(TaskTimeRange? range)
    {
        TaskScheduleEditor.Visibility = IsOneTimeList ? Visibility.Visible : Visibility.Collapsed;
        if (!IsOneTimeList) return;
        _loadingSchedule = true;
        try
        {
            UseSchedule.IsChecked = range != null;
            var value = range ?? DefaultRange(DateTime.Today);
            AllDayTask.IsChecked = value.AllDay;
            TaskStartDate.SelectedDate = _previousStartDate = value.Start.Date;
            TaskEndDate.SelectedDate = (value.AllDay ? value.End.AddTicks(-1) : value.End).Date;
            var defaults = value.AllDay ? DefaultRange(value.Start.Date) : value;
            SetTime(TaskStartTime, defaults.Start);
            SetTime(TaskEndTime, defaults.End);
            _previousStartTime = TimeOnly.FromDateTime(defaults.Start);
            SetScheduleVisibility();
        }
        finally { _loadingSchedule = false; }
    }

    private static void SetTime(System.Windows.Controls.ComboBox box, DateTime time)
    {
        var text = time.ToString("HH:mm", CultureInfo.InvariantCulture);
        box.SelectedItem = box.Items.Contains(text) ? text : null;
        box.Text = text;
    }

    private void ScheduleOptions_Click(object sender, RoutedEventArgs e) => SetScheduleVisibility();

    private void SetScheduleVisibility()
    {
        bool scheduled = UseSchedule.IsChecked == true;
        AllDayTask.Visibility = ScheduleFields.Visibility = scheduled ? Visibility.Visible : Visibility.Collapsed;
        TaskStartTime.Visibility = TaskEndTime.Visibility = AllDayTask.IsChecked == true ? Visibility.Collapsed : Visibility.Visible;
    }

    private void TaskStartDate_Changed(object? sender, SelectionChangedEventArgs e)
    {
        var date = TaskStartDate.SelectedDate;
        if (!_loadingSchedule && _previousStartDate is { } previous && date is { } start && TaskEndDate.SelectedDate is { } end)
        {
            var offset = Math.Max(0, (end - previous).Days);
            TaskEndDate.SelectedDate = start.AddDays(Math.Min(offset, (DateTime.MaxValue.Date - start).Days));
        }
        _previousStartDate = date;
    }

    internal static bool TryParseClockTime(string text, out TimeOnly result) => ParseTime(text, out result);

    private static bool ParseTime(string text, out TimeOnly result) =>
        TimeOnly.TryParseExact(text.Trim(), ["H:mm", "HH:mm", "h:mm tt", "hh:mm tt"], CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out result);

    private void AdjustEndTime()
    {
        if (_loadingSchedule || AllDayTask.IsChecked == true || TaskStartDate.SelectedDate is not { } date ||
            TaskEndDate.SelectedDate is not { } last || !ParseTime(TaskStartTime.Text, out var time) || _previousStartTime == time) return;
        if (_previousStartTime is { } old && ParseTime(TaskEndTime.Text, out var end))
        {
            var duration = (last + end.ToTimeSpan()) - (date + old.ToTimeSpan());
            var start = date + time.ToTimeSpan();
            if (duration > TimeSpan.Zero && duration <= DateTime.MaxValue - start)
            {
                var next = start + duration;
                TaskEndDate.SelectedDate = next.Date;
                SetTime(TaskEndTime, next);
            }
        }
        _previousStartTime = time;
    }

    private bool ReadTaskSchedule(out TaskTimeRange? range)
    {
        range = null;
        if (!IsOneTimeList || UseSchedule.IsChecked != true) return true;
        var start = TaskStartDate.SelectedDate;
        var end = TaskEndDate.SelectedDate;
        bool all = AllDayTask.IsChecked == true;
        if (start == null || end == null) return ScheduleError("Choose both a start date and an end date.");
        if (all)
        {
            if (end.Value.Date == DateTime.MaxValue.Date) return ScheduleError("Choose an earlier end date.");
            end = end.Value.Date.AddDays(1);
        }
        else
        {
            if (!ParseTime(TaskStartTime.Text, out var from) || !ParseTime(TaskEndTime.Text, out var to))
                return ScheduleError("Enter both times in HH:mm format.");
            start = start.Value.Date + from.ToTimeSpan();
            end = end.Value.Date + to.ToTimeSpan();
        }
        if (end <= start) return ScheduleError(all ? "End date must be on or after the start date." : "End must be later than start.");
        range = new TaskTimeRange { Start = start.Value, End = end.Value, AllDay = all };
        return true;
    }

    private bool ScheduleError(string message)
    {
        DailyError.Text = message;
        DailyError.Visibility = Visibility.Visible;
        return false;
    }
}
