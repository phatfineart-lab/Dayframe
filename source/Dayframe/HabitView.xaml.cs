using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Brushes = System.Windows.Media.Brushes;
using Button = System.Windows.Controls.Button;
using Color = System.Windows.Media.Color;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using Point = System.Windows.Point;

namespace Dayframe;

public partial class HabitView : System.Windows.Controls.UserControl
{
    private IReadOnlyList<ChecklistTask> _tasks = [];
    private ChecklistTask? _detail;
    private DateOnly _today, _listMonth, _selected;
    private double _returnOffset;
    private Color? _accent;

    public HabitView() => InitializeComponent();

    public bool IsMonth { get; private set; }
    public bool IsDetail => _detail != null;
    public event Action? ModeChanged;
    public event Action? CheckIn;
    public event Action? AddTask;

    private static DateOnly MonthOf(DateOnly date) => new(date.Year, date.Month, 1);
    private static string Format(DateOnly date, string format) => date.ToString(format, CultureInfo.InvariantCulture);
    private static int DaysIn(DateOnly month) => DateTime.DaysInMonth(month.Year, month.Month);
    private DateOnly LastDay(DateOnly month) => month == MonthOf(_today) ? _today : month.AddDays(DaysIn(month) - 1);
    private StackPanel Rows => IsMonth ? MonthRows : WeekRows;
    private ScrollViewer Scroller => IsMonth ? MonthScroll : WeekScroll;

    public void Show(IReadOnlyList<ChecklistTask> tasks, DateOnly today, bool reset = false)
    {
        var oldMode = (IsMonth, IsDetail);
        _tasks = tasks;
        if (reset || tasks.Count == 0)
        {
            _detail = null;
            IsMonth = false;
            WeekScroll.ScrollToTop();
            MonthScroll.ScrollToTop();
        }
        else if (_detail != null)
            _detail = tasks.FirstOrDefault(t => t.Id == _detail.Id);

        // Follow a live view across midnight, but leave a historical selection in place.
        if (reset || _listMonth == MonthOf(_today) || _listMonth > today)
            _listMonth = MonthOf(today);
        if (_selected == _today || _selected > today)
            _selected = today;
        _today = today;
        ApplyAccent();
        SetPage();
        RefreshList();
        if (_detail != null) RenderDetail(_detail);
        if (oldMode != (IsMonth, IsDetail)) ModeChanged?.Invoke();
    }

    private void ApplyAccent()
    {
        if (FindResource("AccentFill") is not SolidColorBrush brush || _accent == brush.Color) return;
        var color = brush.Color;
        _accent = color;
        Surface.Resources.Remove("DoneFill");
        Surface.Resources.Remove("BarFill");
        if (color == Color.FromRgb(0xB4, 0x4B, 0xDD) || color == Color.FromRgb(0xAB, 0x58, 0xE1)) return;
        var dark = Color.FromRgb((byte)(color.R * .7), (byte)(color.G * .7), (byte)(color.B * .7));
        Surface.Resources["DoneFill"] = new LinearGradientBrush(color, dark, 60);
        Surface.Resources["BarFill"] = new LinearGradientBrush(dark, color, 0);
    }

    public void TogglePeriod()
    {
        if (IsDetail || _tasks.Count == 0) return;
        IsMonth = !IsMonth;
        _listMonth = MonthOf(_today);
        SetPage();
        RefreshList();
        ModeChanged?.Invoke();
    }

    private void SetPage()
    {
        EmptyState.Visibility = _tasks.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        WeekPage.Visibility = !IsDetail && !IsMonth && _tasks.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        MonthPage.Visibility = !IsDetail && IsMonth ? Visibility.Visible : Visibility.Collapsed;
        DetailPage.Visibility = IsDetail ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RefreshList()
    {
        var focus = Rows.IsKeyboardFocusWithin ? (Keyboard.FocusedElement as Button)?.Tag as ChecklistTask : null;
        if (_tasks.Count == 0) Rows.Children.Clear();
        else if (IsMonth) RenderMonth();
        else RenderWeek();
        if (focus != null) FocusRow(focus);
    }

    private void FocusRow(ChecklistTask task) =>
        Rows.Children.OfType<Button>().FirstOrDefault(b => b.Tag is ChecklistTask t && t.Id == task.Id)?.Focus();

    private void CheckIn_Click(object sender, RoutedEventArgs e) => CheckIn?.Invoke();
    private void AddTask_Click(object sender, RoutedEventArgs e) => AddTask?.Invoke();

    private void OpenDetail_Click(object sender, RoutedEventArgs e)
    {
        _returnOffset = Scroller.VerticalOffset;
        _detail = (ChecklistTask)((Button)sender).Tag;
        _selected = IsMonth ? LastDay(_listMonth) : _today;
        SetPage();
        RenderDetail(_detail);
        ModeChanged?.Invoke();
        BackButton.Focus();
    }

    private void Back_Click(object sender, RoutedEventArgs e)
    {
        if (_detail == null) return;
        var origin = _detail;
        _detail = null;
        SetPage();
        ModeChanged?.Invoke();
        FocusRow(origin);
        Scroller.ScrollToVerticalOffset(_returnOffset);
    }

    private void AddRow(ChecklistTask task, object content, string description)
    {
        var row = new Button
        {
            Tag = task, Style = (Style)FindResource("Bare"), ToolTip = task.Title,
            ContentTemplate = (DataTemplate)FindResource(IsMonth ? "MonthLine" : "WeekLine"), Content = content
        };
        AutomationProperties.SetAutomationId(row, (IsMonth ? "MonthRow_" : "WeekRow_") + task.Id);
        AutomationProperties.SetName(row, $"{task.Title}, {description}");
        row.Click += OpenDetail_Click;
        Rows.Children.Add(row);
    }

    private sealed record DayCell(DateOnly Date, HabitDay Value, bool Today)
    {
        public string State => Value.State.ToString();
        public string Status => Value.State switch
        {
            HabitState.NotYet => "Not yet",
            HabitState.NotTracked => "Not tracked",
            _ => State
        };
        public string Count => Value.Target > 0 ? $" · {Value.Count}/{Value.Target}" : "";
        public string Description => $"{Format(Date, "ddd, MMM d, yyyy")}{(Today ? " (today)" : "")} · {Status}{Count}";
    }

    private DayCell Cell(ChecklistTask task, DateOnly date) => new(date, HabitTracker.GetDay(task, date, _today), date == _today);

    private void RenderWeek()
    {
        WeekRows.Children.Clear();
        WeekDays.Children.Clear();
        var dates = Enumerable.Range(-6, 7).Select(_today.AddDays).ToArray();
        foreach (var date in dates)
        {
            bool today = date == _today;
            var description = Format(date, "ddd, MMM d, yyyy") + (today ? " (today)" : "");
            var number = new TextBlock
            {
                Text = date.Day.ToString(), TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                ToolTip = description
            };
            AutomationProperties.SetName(number, description);
            if (today) number.Foreground = Brushes.White;
            WeekDays.Children.Add(new Border
            {
                Child = number, Height = 18, CornerRadius = new CornerRadius(6), ToolTip = description,
                Background = today ? (Brush)Surface.FindResource("DoneFill") : Brushes.Transparent
            });
        }

        int done = 0, partial = 0;
        foreach (var task in _tasks)
        {
            var days = dates.Select(d => Cell(task, d)).ToArray();
            var current = days[^1].Value;
            if (current.State == HabitState.Done) ++done;
            if (current.State == HabitState.Partial) ++partial;
            int streak = HabitTracker.Streaks(task, _today).Current;
            string label = streak == 0 ? "No streak" : $"{streak}-day streak";
            string progress = current.Target > 1 ? days[^1].Count : "";
            AddRow(task, new { task.Title, Streak = label, Progress = progress, Days = days },
                $"{label}{progress}. {string.Join("; ", days.Select(d => d.Description))}");
        }
        WeekCount.Text = $"{done}/{_tasks.Count}";
        AutomationProperties.SetName(WeekCount, $"{done} of {_tasks.Count} completed today");
        WeekSummary.Text = $"{Format(_today, "ddd, MMM d")}   ·   {partial} in progress";
        ProgressArc.Data = Ring(done, _tasks.Count);
    }

    private static Geometry? Ring(int done, int total)
    {
        if (done == 0) return null;
        const double center = 23.5, radius = 21;
        if (done == total) return new EllipseGeometry(new Point(center, center), radius, radius);
        double angle = Math.Tau * done / total;
        var end = new Point(center + radius * Math.Sin(angle), center - radius * Math.Cos(angle));
        var path = new StreamGeometry();
        using var context = path.Open();
        context.BeginFigure(new Point(center, center - radius), false, false);
        context.ArcTo(end, new System.Windows.Size(radius, radius), 0, angle > Math.PI, SweepDirection.Clockwise, true, false);
        return path;
    }

    private void RenderMonth()
    {
        SetNavigation(MonthPrevious, MonthTitle, MonthNext, _listMonth, _tasks.Min(HabitTracker.FirstDay));
        MonthRows.Children.Clear();
        foreach (var task in _tasks)
        {
            var month = HabitTracker.Month(task, _listMonth, _today);
            var result = month.Total == 0 ? "—" : $"{month.Done}/{month.Total}   {month.Percent}%";
            AddRow(task, new
            {
                task.Title, Result = result, Fraction = month.Percent / 100.0,
                TrackVisibility = month.Total == 0 ? Visibility.Hidden : Visibility.Visible
            }, month.Total == 0 ? "Not tracked" : result);
        }
        string range = _listMonth == MonthOf(_today) ? "through " + Format(_today, "MMM d")
            : $"{Format(_listMonth, "MMM")} 1–{DaysIn(_listMonth)}";
        MonthNote.Text = $"Completed days / days tracked · {range}";
    }

    private void SetNavigation(Button previous, Button title, Button next, DateOnly month, DateOnly first)
    {
        title.Content = Format(month, "MMMM yyyy");
        AutomationProperties.SetName(title, $"{title.Content}, return to current month");
        bool canGoBack = month > MonthOf(first), canGoForward = month < MonthOf(_today);
        if (previous.IsKeyboardFocused && !canGoBack || next.IsKeyboardFocused && !canGoForward) title.Focus();
        previous.IsEnabled = canGoBack;
        next.IsEnabled = canGoForward;
    }

    private void ChangeMonth_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { IsEnabled: true }) return;
        var month = IsDetail ? MonthOf(_selected) : _listMonth;
        if (sender == MonthPrevious || sender == DetailPrevious) month = month.AddMonths(-1);
        else if (sender == MonthNext || sender == DetailNext) month = month.AddMonths(1);
        else month = MonthOf(_today);
        if (_detail != null)
        {
            _selected = LastDay(month);
            RenderDetail(_detail);
        }
        else
        {
            _listMonth = month;
            RenderMonth();
        }
    }

    private static string StreakLabel(int count) => count == 1 ? "1 day" : $"{count} days";

    private void RenderDetail(ChecklistTask task, bool focusDay = false)
    {
        var month = MonthOf(_selected);
        var stats = HabitTracker.Month(task, month, _today);
        var streaks = HabitTracker.Streaks(task, _today);
        DetailTitle.Text = task.Title;
        CurrentStreak.Text = StreakLabel(streaks.Current);
        BestStreak.Text = StreakLabel(streaks.Best);
        MonthLabel.Text = month == MonthOf(_today) ? "This month" : Format(month, "MMMM");
        MonthResult.Text = stats.Total == 0 ? "—" : $"{stats.Done}/{stats.Total}";
        SetNavigation(DetailPrevious, DetailMonth, DetailNext, month, HabitTracker.FirstDay(task));

        bool restoreFocus = CalendarDays.IsKeyboardFocusWithin;
        CalendarDays.Children.Clear();
        int count = DaysIn(month);
        CalendarDays.FirstColumn = ((int)month.DayOfWeek + 6) % 7;
        CalendarDays.Rows = (CalendarDays.FirstColumn + count + 6) / 7;
        UntrackedKey.Visibility = Visibility.Collapsed;
        for (int i = 0; i < count; ++i)
        {
            var cell = Cell(task, month.AddDays(i));
            if (cell.Value.State == HabitState.NotTracked) UntrackedKey.Visibility = Visibility.Visible;
            var button = new Button
            {
                Tag = cell.Date, Content = cell, Style = (Style)FindResource("Bare"),
                ContentTemplate = (DataTemplate)FindResource("CalendarCell"),
                IsEnabled = cell.Value.State != HabitState.Future, ToolTip = cell.Description
            };
            ToolTipService.SetShowOnDisabled(button, true);
            AutomationProperties.SetAutomationId(button, "HabitDay_" + Format(cell.Date, "yyyy-MM-dd"));
            button.Click += Day_Click;
            CalendarDays.Children.Add(button);
        }
        SelectDay(_selected, focusDay || restoreFocus);
    }

    private void Day_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { IsEnabled: true, Tag: DateOnly date }) SelectDay(date, true);
    }

    private void SelectDay(DateOnly date, bool focus)
    {
        _selected = date;
        foreach (Button button in CalendarDays.Children)
        {
            var cell = (DayCell)button.Content;
            button.IsTabStop = cell.Date == date;
            AutomationProperties.SetName(button, cell.Description + (button.IsTabStop ? ", selected" : ""));
            if (!button.IsTabStop) continue;
            SelectedDate.Text = Format(date, "ddd, MMM d");
            SelectedResult.Text = (cell.Value.State == HabitState.Done ? "✓   Completed" : cell.Status)
                + (cell.Value.Target > 1 ? cell.Count : "");
            SelectedResult.ToolTip = SelectedDate.ToolTip = cell.Description;
            if (focus && !button.Focus())
                FocusManager.SetFocusedElement(FocusManager.GetFocusScope(button), button);
        }
    }

    private void HabitView_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (!IsDetail || Keyboard.Modifiers != ModifierKeys.None) return;
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Back_Click(sender, e);
            return;
        }
        // Use the routed key's source. A private desktop or a deactivated window can
        // retain a logical focus target without reporting native keyboard focus.
        if (e.OriginalSource is not Button { Tag: DateOnly, IsTabStop: true } day ||
            day.Parent != CalendarDays) return;
        int offset = e.Key switch { Key.Right => 1, Key.Left => -1, Key.Down => 7, Key.Up => -7, _ => 0 };
        if (offset == 0) return;
        e.Handled = true;
        int target = _selected.DayNumber + offset;
        if (target < 0 || target > _today.DayNumber) return;
        var date = DateOnly.FromDayNumber(target);
        if (MonthOf(date) == MonthOf(_selected)) SelectDay(date, true);
        else if (offset < 0 ? DetailPrevious.IsEnabled : DetailNext.IsEnabled)
        {
            _selected = date;
            RenderDetail(_detail!, focusDay: true);
        }
    }
}
