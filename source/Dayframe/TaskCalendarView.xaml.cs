using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Button = System.Windows.Controls.Button;
using Color = System.Windows.Media.Color;
using ColorConverter = System.Windows.Media.ColorConverter;
using Brushes = System.Windows.Media.Brushes;
using Point = System.Windows.Point;
using Rectangle = System.Windows.Shapes.Rectangle;
using HorizontalAlignment = System.Windows.HorizontalAlignment;

namespace Dayframe;

public sealed class TaskTimeRange
{
    public DateTime Start { get; set; }
    public DateTime End { get; set; }  // Exclusive for both timed and all-day tasks.
    public bool AllDay { get; set; }
    [System.Text.Json.Serialization.JsonIgnore]
    public string Label => AllDay
        ? (End.Date == Start.Date.AddDays(1) ? $"{Start:MMM d} · All day" : $"{Start:MMM d} – {End.AddTicks(-1):MMM d} · All day")
        : (Start.Date == End.Date ? $"{Start:MMM d, HH:mm}–{End:HH:mm}" : $"{Start:MMM d, HH:mm} – {End:MMM d, HH:mm}");
}

/// <summary>Gives a tray row the same colour the task's chip has on the grid, so the two read as one thing.
/// <see cref="Edge"/> picks the accent bar instead of the fill.</summary>
public sealed class TaskChipBrush : System.Windows.Data.IValueConverter
{
    public bool Edge { get; set; }
    /// <summary>Set by the view it belongs to when the widget colours tasks by priority, so a tray
    /// row and the chip that task becomes on the grid always agree.</summary>
    public bool ByPriority { get; set; }

    public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) =>
        value is ChecklistTask task ? TaskCalendarView.ChipBrush(task, Edge, ByPriority) : Brushes.Transparent;

    public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) =>
        throw new NotSupportedException();
}

public partial class TaskCalendarView : System.Windows.Controls.UserControl
{
    private const double Gutter = 34;
    /// <summary>Pixels per hour the grid opens at, and the step every zoom level is rounded to so
    /// hour rules and quarter-hour chip edges keep landing on whole pixels.</summary>
    internal const double BaseHour = 48;
    private const double HourStep = 4;
    /// <summary>Zoom floor and ceiling. Nothing below the floor: a 30-minute chip would hit the 13px
    /// height floor further down, so tasks that merely sit back to back would overlap in pixels and
    /// be staggered as if they clashed in time.</summary>
    private const double MinHour = 28, MaxHour = 192;
    /// <summary>Height of one hour at the current zoom. Everything the grid draws, snaps and
    /// hit-tests is measured in it, so changing it rescales the day.</summary>
    private double Hour => _hourHeight;
    private double _hourHeight = BaseHour;
    /// <summary>Wheel movement too small to have reached the next zoom stop yet.</summary>
    private double _zoomResidue;
    /// <summary>Share of a day column the frontmost chip of an overlapping cluster keeps. The rest is
    /// divided between the chips behind it as the visible edge each one is offset by.</summary>
    private const double FrontShare = 0.66;
    /// <summary>Visible edge each chip behind the front one keeps, where the column can afford it.</summary>
    private const double MinChipEdge = 16;
    /// <summary>Height at the top of a chip holding the first line of its name. A chip whose own edge
    /// is all that shows across this band has nowhere to print a name.</summary>
    private const double TitleBand = 11;
    /// <summary>Ink extent of the name's line, as against <see cref="TitleBand"/>, which is its em
    /// size. Segoe UI puts the baseline 1.079em below the line's top and hangs descenders 0.21em
    /// under it, so at 10.5px the ink of a "j" or a "y" reaches about 14px — past the 11px band. A
    /// chip in front that starts inside this band paints over the hooks and the name reads as a
    /// different word ("Urgent job" as "Urgent iob").</summary>
    private const double TitleInk = 18;
    /// <summary>Clearance aimed for between a lifted name's ink and the chip in front. It is what a
    /// lift reaches for, not a condition of keeping the name: ink that already fits without overlap
    /// is kept and lifted as far as the air above it allows, which may be less than this.</summary>
    private const double TitleGap = 1;
    /// <summary>Ink boxes by name and size. Building a glyph geometry costs about nine times what
    /// measuring costs, and <see cref="Draw"/> runs on every frame of a drag, so each distinct name
    /// is measured once rather than once a frame. Names are drawn at one weight and size, so those
    /// need not be part of the key; it is cleared whenever the task list itself changes.</summary>
    private readonly Dictionary<(string Text, double Size, string Family, FontWeight Weight), Rect> _inkBoxes = [];
    /// <summary>Height at the top of a chip holding its name and then its time line. Where the chip
    /// in front reaches into this band, the time is cut mid-string ("16:0") with no ellipsis, which
    /// reads as damage rather than as depth — the same failure the title band above prevents, one
    /// line lower. Measured in pixels, so which pairs collide changes with the zoom, which is the
    /// reason for measuring it rather than assuming a duration.</summary>
    private const double TimeBand = 28;
    /// <summary>Visible width a chip needs before it prints a whole HH:mm–HH:mm range instead of
    /// just its start time. Below it the range truncates to a dangling dash and a single digit.</summary>
    private const double RangeWidth = 58;
    /// <summary>The front chip never goes below this share, even in a deep cluster. Three or more
    /// chips cannot both keep a full edge each and leave the front at <see cref="FrontShare"/>, and on
    /// a column this narrow an unreadable front chip is the worse of the two failures.</summary>
    private const double MinFrontShare = 0.4;
    private static readonly Brush Ink = Paint("#1C2343"), Muted = Paint("#505674"), Rule = Paint("#D9DDF0"), Blue = Paint("#175ADA"), Red = Paint("#CC2851");
    private bool _showSeparate;
    private static readonly Brush[] Fills = [Paint("#D3E3FD"), Paint("#C4EED0"), Paint("#E9DDFB"), Paint("#FCE1C4")];
    private static readonly Brush[] Edges = [Paint("#1967D2"), Paint("#137333"), Paint("#8430CE"), Paint("#B06000")];
    /// <summary>Indexed by <see cref="TaskPriority"/>: no priority is a plain grey and the warmth
    /// climbs to red, so the grid reads as urgency rather than as four arbitrary colours.</summary>
    private static readonly Brush[] PriorityFills = [Paint("#DCE1E6"), Paint("#D3E3FD"), Paint("#FCE1C4"), Paint("#FAD2CF")];
    private static readonly Brush[] PriorityEdges = [Paint("#5F6368"), Paint("#1967D2"), Paint("#B06000"), Paint("#C5221F")];
    private bool _byPriority;
    private IReadOnlyList<ChecklistTask> _tasks = [];
    public DateTime FirstDay { get; private set; } = DateTime.Today.AddDays(-1);
    private DateTime _lastToday = DateTime.Today;
    private bool _followToday = true;
    private bool _initialScroll = true;
    private DateTime? _anchor;
    private DateTime _pointerSlot;
    private readonly List<UIElement> _selection = [];
    private readonly Canvas _now = new() { IsHitTestVisible = false };
    private readonly List<UIElement>[] _dayElements = [[], [], [], []];
    private readonly StackPanel[] _dayStacks = new StackPanel[4];
    private double DayWidth => Math.Max(0, Timeline.ActualWidth - Gutter) / 4;
    public event Action<ChecklistTask>? EditRequested;
    public event Action<ChecklistTask>? DeleteRequested;
    public event Action<ChecklistTask>? CompletionRequested;

    private void TaskActions_Opened(object sender, RoutedEventArgs e)
    {
        var menu = (ContextMenu)sender;
        if (menu.PlacementTarget is FrameworkElement { DataContext: ChecklistTask task })
            ((MenuItem)menu.Items[0]).Header = task.Complete ? "Reopen task" : "Mark done";
    }

    private void CompleteCalendarTask_Click(object sender, RoutedEventArgs e)
    {
        var menu = (ContextMenu)((MenuItem)sender).Parent;
        if (menu.PlacementTarget is FrameworkElement { DataContext: ChecklistTask task })
            CompletionRequested?.Invoke(task);
    }

    private void DeleteCalendarTask_Click(object sender, RoutedEventArgs e)
    {
        var menu = (ContextMenu)((MenuItem)sender).Parent;
        if (menu.PlacementTarget is FrameworkElement { DataContext: ChecklistTask task })
            DeleteRequested?.Invoke(task);
    }

    public event Action<DateTime, DateTime>? RangeRequested;

    public TaskCalendarView()
    {
        InitializeComponent();
        SizeTimeline();
        InitializeEventDragging();
        HoursScroll.ScrollChanged += (_, e) =>
        {
            if (e.VerticalChange == 0) return;
            foreach (var block in Timeline.Children.OfType<TaskBlockButton>())
                FollowActivityLabel(block);
        };
        IsEnabledChanged += (_, _) => RefreshTray();
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible) { CancelEventDrag(); return; }
            RefreshClock(); Draw();
            if (_initialScroll)
            {
                _initialScroll = false;
                Dispatcher.InvokeAsync(ScrollToNow, System.Windows.Threading.DispatcherPriority.Loaded);
            }
        };
    }

    private static Brush Paint(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }

    public void SetTasks(IReadOnlyList<ChecklistTask> tasks, IReadOnlyList<ActivityEntry>? activities = null)
    {
        _tasks = activities == null || activities.Count == 0 ? tasks : tasks.Concat(activities.Select(x => new ChecklistTask
        {
            Id = "activity:" + x.Id, Title = x.Name, Activity = x,
            Schedule = new TaskTimeRange { Start = x.Start, End = x.End }
        })).ToList();
        _inkBoxes.Clear();
        RefreshTray();
        // An edit can change a row's title or priority while the tray itself holds the same tasks,
        // and ChecklistTask raises nothing, so the bindings have to be read again by hand.
        TrayList.Items.Refresh();
        if (IsVisible) Draw();
    }

    /// <summary>The fill, or with <paramref name="edge"/> the accent, of this task's chip: the
    /// colour the user gave it, else its priority, else as before its id, which is stable for the
    /// life of the task.</summary>
    internal static Brush ChipBrush(ChecklistTask task, bool edge, bool byPriority)
    {
        // A colour the user picked wins over both. The priority option decides the chips they have
        // not coloured themselves; it is a default for the rest of the board, not an override of a
        // choice they made task by task.
        if (task.Activity != null) return edge ? Brushes.Teal : Brushes.PaleTurquoise;
        if (TaskPalette.Resolve(task.Color) is { } chosen) return edge ? chosen.Edge : chosen.Fill;
        if (byPriority)
        {
            // Bounds-checked rather than trusting the value: a hand-edited library.json reaches here.
            var level = (int)task.Priority;
            if (level < 0 || level >= PriorityFills.Length) level = 0;
            return edge ? PriorityEdges[level] : PriorityFills[level];
        }
        var index = (task.Id ?? "").FirstOrDefault() % Fills.Length;
        return edge ? Edges[index] : Fills[index];
    }

    /// <summary>Colours chips and tray rows by each task's priority instead of by the task itself.</summary>
    public bool ColourByPriority
    {
        get => _byPriority;
        set
        {
            if (_byPriority == value) return;
            _byPriority = value;
            // Both converters live in this control's own resources, which is what the tray rows bind
            // through. The chips on the grid are painted straight from ChipBrush.
            foreach (var key in new[] { "TaskFill", "TaskEdge" }) ((TaskChipBrush)FindResource(key)).ByPriority = value;
            TrayList.Items.Refresh();
            if (IsVisible) Draw();
        }
    }

    private void Tray_Click(object sender, RoutedEventArgs e) => SetTrayOpen(TrayScroll.Visibility != Visibility.Visible);

    private void SetTrayOpen(bool open)
    {
        TrayScroll.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        TrayChevron.Data = Geometry.Parse(open ? "M 0,1 L 11,9 L 22,1" : "M 0,9 L 11,1 L 22,9");
        TrayToggle.ToolTip = open ? "Hide tasks with no date or time" : "Show tasks with no date or time";
    }

    /// <summary>Lists the tasks that still have no time range. The one being dragged drops out of the
    /// list because <see cref="DisplayRange"/> already answers with its preview.</summary>
    private void RefreshTray()
    {
        // The editor shares this space. Preserve the expanded state for when it closes.
        if (!IsEnabled) { TrayBar.Visibility = Visibility.Collapsed; return; }
        var waiting = _tasks.Where(task => DisplayRange(task) == null).ToList();
        TrayLabel.Text = waiting.Count == 1 ? "1 unscheduled task" : $"{waiting.Count} unscheduled tasks";
        // The bar keeps its place while a drag is running. Dragging the only unscheduled task empties
        // the list, and letting the bar vanish then would grow the grid under the pointer mid-aim.
        TrayBar.Visibility = waiting.Count == 0 && _blockDrag == null ? Visibility.Collapsed : Visibility.Visible;
        if (waiting.Count == 0 && _blockDrag == null) SetTrayOpen(false);
        if (TrayList.ItemsSource is List<ChecklistTask> shown && shown.SequenceEqual(waiting)) return;
        TrayList.ItemsSource = waiting;
    }

    private void Back_Click(object sender, RoutedEventArgs e) => Navigate(-4);
    private void Next_Click(object sender, RoutedEventArgs e) => Navigate(4);
    internal bool GoogleMode { get; set; }
    internal event Action<DateTime>? ViewChanged;
    internal void SetCenter(DateTime day)
    {
        _showSeparate = false;
        FirstDay = day.Date.AddDays(-1);
        _followToday = day.Date == DateTime.Today;
        Draw();
    }

    private void Navigate(int days)
    {
        if (FirstDay.AddDays(days).Year is < 2 or > 9998) return;
        _showSeparate = false;
        if (GoogleMode && FirstDay.AddDays(days + 1).Year is < 1900 or > 2200) return;
        FirstDay = FirstDay.AddDays(days);
        ViewChanged?.Invoke(FirstDay.AddDays(1));
        _followToday = FirstDay == DateTime.Today.AddDays(-1);
        Draw();
    }
    private void Today_Click(object sender, RoutedEventArgs e) => ShowToday();

    internal void ShowToday()
    {
        _showSeparate = false;
        FirstDay = DateTime.Today.AddDays(-1);
        _followToday = true;
        ViewChanged?.Invoke(DateTime.Today);
        Draw();
        ScrollToNow();
    }
    public void ScrollToNow() => HoursScroll.ScrollToVerticalOffset(Math.Max(0, DateTime.Now.TimeOfDay.TotalHours * Hour - 60));

    /// <summary>Rounds a zoom level to a whole-pixel step inside the range the grid can draw.</summary>
    internal static double ClampHourHeight(double value) => double.IsNaN(value)
        ? BaseHour
        // Clamped before rounding as well as after, so an infinite value lands on the nearer stop
        // instead of rounding to infinity and falling out as nonsense.
        : Math.Clamp(Math.Round(Math.Clamp(value, MinHour, MaxHour) / HourStep) * HourStep, MinHour, MaxHour);

    /// <summary>Pixels per hour on the time grid. The window saves it and hands it back on the next
    /// launch, so a zoom level survives a restart.</summary>
    public double HourHeight
    {
        get => _hourHeight;
        set
        {
            var next = ClampHourHeight(value);
            // Wheel movement carried but not yet spent belongs to the scale it was made at.
            _zoomResidue = 0;
            if (next == _hourHeight) return;
            _hourHeight = next;
            SizeTimeline();
            if (IsVisible) Draw();
        }
    }

    /// <summary>Raised when the pointer zoomed the grid, so the window can persist the new level.</summary>
    public event Action? ZoomChanged;

    private void SizeTimeline() => Timeline.Height = Hour * 24;

    /// <summary>Ctrl+wheel zooms the day instead of scrolling it. Without Ctrl the wheel is left
    /// alone, so plain scrolling still reaches the ScrollViewer underneath.</summary>
    private void HoursScroll_Wheel(object sender, MouseWheelEventArgs e) =>
        e.Handled = Wheel(Keyboard.Modifiers, e.Delta, e.GetPosition(HoursScroll).Y);

    /// <summary>Decides a wheel gesture over the grid, apart from the event plumbing so a test can
    /// reach it: a synthesised event cannot hold down Ctrl. True when the gesture belonged to the
    /// grid, which is what stops the ScrollViewer acting on it as well — including at a zoom stop,
    /// where the grid should sit still rather than scroll instead.</summary>
    private bool Wheel(ModifierKeys modifiers, double delta, double viewportY)
    {
        if ((modifiers & ModifierKeys.Control) != ModifierKeys.Control || delta == 0) return false;
        ZoomAt(viewportY, delta / 120.0);
        return true;
    }

    /// <summary>Scales the grid by <paramref name="notches"/> wheel steps, holding the time at
    /// <paramref name="viewportY"/> still under the pointer the way a map holds a place. False when
    /// the zoom was already at its stop.</summary>
    private bool ZoomAt(double viewportY, double notches)
    {
        var before = _hourHeight;
        if (notches == 0) return false;
        // A precision wheel or a touchpad sends a fraction of a notch at a time, far too little to
        // reach the next 4px stop on its own. Carrying the remainder lets those add up instead of
        // every one of them rounding back to where it started and the zoom never moving at all.
        if (Math.Sign(notches) != Math.Sign(_zoomResidue)) _zoomResidue = 0;
        _zoomResidue += notches;
        var next = ClampHourHeight(before * Math.Pow(1.15, _zoomResidue));
        if (next == before)
        {
            // Sitting at a stop rather than short of the next one: stop hoarding, or the first notch
            // back the other way would be spent cancelling what was carried here.
            if (Math.Abs(_zoomResidue) > 4) _zoomResidue = 0;
            return false;
        }
        _zoomResidue = 0;
        // Read the hour under the pointer before the grid changes height, then put it back there.
        var hours = (HoursScroll.VerticalOffset + viewportY) / before;
        _hourHeight = next;
        SizeTimeline();
        Draw();
        HoursScroll.UpdateLayout();
        HoursScroll.ScrollToVerticalOffset(Math.Clamp(hours * next - viewportY, 0, HoursScroll.ScrollableHeight));
        ZoomChanged?.Invoke();
        return true;
    }

    // Only a width change needs a redraw. Zooming sets the canvas height itself and draws once.
    private void Timeline_SizeChanged(object sender, SizeChangedEventArgs e) { if (e.WidthChanged && IsVisible) Draw(); }

    public void RefreshClock()
    {
        if (_lastToday != DateTime.Today)
        {
            _lastToday = DateTime.Today;
            if (_followToday) FirstDay = _lastToday.AddDays(-1);
            Draw();
        }
        else DrawNow();
    }

    private static TextBlock Text(string value, double size, Brush color) => new()
    {
        Text = value, FontSize = size, Foreground = color, VerticalAlignment = VerticalAlignment.Center,
        TextTrimming = TextTrimming.CharacterEllipsis
    };

    private static void Columns(Grid grid)
    {
        grid.Children.Clear();
        grid.ColumnDefinitions.Clear();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Gutter) });
        for (int n = 0; n < 4; n++) grid.ColumnDefinitions.Add(new ColumnDefinition());
    }
    private static void At(Canvas canvas, UIElement visual, double x, double y)
    {
        Canvas.SetLeft(visual, x); Canvas.SetTop(visual, y); canvas.Children.Add(visual);
    }

    private void Draw()
    {
        RefreshTray();
        SizeTimeline();
        if (DayWidth < 1) return;
        var last = FirstDay.AddDays(3);
        RangeTitle.Text = FirstDay.Year != last.Year ? $"{FirstDay:MMM d, yy} – {last:MMM d, yy}"
            : FirstDay.Month != last.Month ? $"{FirstDay:MMM d} – {last:MMM d, yyyy}" : $"{FirstDay:MMMM yyyy}";
        RangeTitle.ToolTip = $"{FirstDay:D} – {last:D}";
        FoldButton.Visibility = _showSeparate ? Visibility.Visible : Visibility.Collapsed;
        Columns(DayHead); Columns(AllDayGrid);
        var offset = TimeZoneInfo.Local.GetUtcOffset(FirstDay.AddDays(1));
        var zone = Text($"GMT{(offset < TimeSpan.Zero ? "−" : "+")}{Math.Abs(offset.Hours)}" +
            (offset.Minutes != 0 ? $":{Math.Abs(offset.Minutes):00}" : ""), 8, Muted);
        zone.ToolTip = TimeZoneInfo.Local.DisplayName;
        zone.VerticalAlignment = VerticalAlignment.Bottom;
        zone.HorizontalAlignment = HorizontalAlignment.Center;
        DayHead.Children.Add(zone);
        var allDay = Text("all-day", 9, Muted);
        allDay.HorizontalAlignment = HorizontalAlignment.Center;
        AllDayGrid.Children.Add(allDay);
        Timeline.Children.Clear();
        // Zoomed right out the hour labels crowd into one another, so only every other one is drawn.
        int labelEvery = Hour < 30 ? 2 : 1;
        for (int h = 0; h < 24; h++)
        {
            At(Timeline, new Rectangle { Width = DayWidth * 4, Height = 1, Fill = Rule, IsHitTestVisible = false }, Gutter, h * Hour);
            if (h % labelEvery == 0) At(Timeline, Text($"{h:00}:00", 10.5, Muted), 1, h * Hour + 1);
        }
        for (int d = 0; d < 4; d++) DrawDay(d, FirstDay.AddDays(d));
        System.Windows.Controls.Panel.SetZIndex(_now, 1);
        At(Timeline, _now, 0, 0); DrawNow();
        if (_anchor.HasValue) DrawSelection();
    }

    private void DrawDay(int col, DateTime day)
    {
        var today = day == DateTime.Today;
        var title = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        var weekday = Text(day.ToString("ddd"), 11, today ? Blue : Ink);
        weekday.FontWeight = today ? FontWeights.SemiBold : FontWeights.Normal;
        weekday.HorizontalAlignment = HorizontalAlignment.Center;
        title.Children.Add(weekday);
        var number = Text(day.Day.ToString(), 16, today ? Brushes.White : Ink);
        number.FontWeight = today ? FontWeights.SemiBold : FontWeights.Normal;
        number.HorizontalAlignment = HorizontalAlignment.Center;
        title.Children.Add(new Border { CornerRadius = new CornerRadius(14), Width = 27, Height = 27, Child = number, Background = today ? Blue : Brushes.Transparent });
        Grid.SetColumn(title, col + 1); DayHead.Children.Add(title);
        var all = new StackPanel { Margin = new Thickness(1, 0, 1, 1) };
        Grid.SetColumn(all, col + 1); AllDayGrid.Children.Add(all);
        At(Timeline, new Rectangle { Width = 1, Height = Hour * 24, Fill = Rule, IsHitTestVisible = false }, Gutter + DayWidth * col, 0);
        _dayStacks[col] = all;
        _dayElements[col].Clear();
        DrawEvents(col, day);
    }

    private void RedrawPreview(TaskTimeRange? before, TaskTimeRange? after)
    {
        if (DayWidth < 1 || _dayStacks[3] == null) { Draw(); return; }
        if (before == null || after == null) RefreshTray();
        for (int col = 0; col < 4; col++)
        {
            var day = FirstDay.AddDays(col);
            bool Includes(TaskTimeRange? r) => r != null && r.Start < day.AddDays(1) && r.End > day;
            if (!Includes(before) && !Includes(after)) continue;
            foreach (var element in _dayElements[col]) Timeline.Children.Remove(element);
            _dayElements[col].Clear();
            _dayStacks[col].Children.Clear();
            DrawEvents(col, day);
        }
    }

    private void DrawEvents(int col, DateTime day)
    {
        var firstElement = Timeline.Children.Count;
        var all = _dayStacks[col];
        var tomorrow = day.AddDays(1);
        var segments = new List<Segment>();
        foreach (var task in _tasks)
        {
            if (DisplayRange(task) is not { } r || r.Start >= tomorrow || r.End <= day || r.Start >= r.End) continue;
            if (r.AllDay) { var badge = EventButton(task, day, false); badge.Height = 18; all.Children.Add(badge); continue; }
            double top = Math.Max(0, (r.Start - day).TotalHours * Hour);
            double bottom = Math.Min(Hour * 24, (r.End - day).TotalHours * Hour);
            segments.Add(new Segment(task, Math.Min(top, 24 * Hour - 13), Math.Min(24 * Hour, Math.Max(bottom, top + 13))));
        }
        // Only overlapping intervals share the column width. A later cluster gets its full width back.
        var ordered = segments.OrderBy(s => s.Top).ThenByDescending(s => s.Bottom).ToList();
        for (int i = 0; i < ordered.Count;)
        {
            int start = i;
            double end = ordered[i].Bottom;
            var lanes = new List<double>();
            do
            {
                var s = ordered[i++];
                var lane = lanes.FindIndex(free => free <= s.Top);
                s.Lane = lane < 0 ? lanes.Count : lane;
                if (lane < 0) lanes.Add(s.Bottom); else lanes[lane] = s.Bottom;
                end = Math.Max(end, s.Bottom);
            } while (i < ordered.Count && ordered[i].Top < end);
            // Overlapping chips are staggered, not split evenly. A day column is only ~70px wide here,
            // so an even split left two events about 27px each and broke their names mid-word
            // ("Revie / w"). The front chip keeps most of the column and the ones behind it show a
            // coloured edge, which stays wide enough to click, hover for the full title, or drag.
            double step = 0;
            if (lanes.Count > 1)
            {
                // Spread the back chips evenly, widen the step to a usable edge where there is room,
                // and stop widening once the front chip would drop below its floor.
                var even = DayWidth * (1 - FrontShare) / (lanes.Count - 1);
                var widest = DayWidth * (1 - MinFrontShare) / (lanes.Count - 1);
                step = Math.Min(Math.Max(even, MinChipEdge), widest);
            }
            var cluster = ordered.GetRange(start, i - start);
            // A containing block can stand in for the stack without inventing a new time range.
            // Keep crossing intervals separate so their real endpoints remain draggable.
            var primary = cluster[0];
            if (!_showSeparate && lanes.Count >= 3 && primary.Bottom >= end && end - primary.Top >= 40 &&
                !cluster.Any(s => s.Task == _blockDrag?.Task))
            {
                DrawGroup(col, day, primary, cluster);
                continue;
            }
            foreach (var s in cluster.OrderBy(s => s.Lane))
            {
                double left = s.Lane * step;
                double width = DayWidth - left;
                // A chip behind another is laid out full width and covered, so its name is only legible
                // where nothing in front reaches across its title band. Where something does, all that
                // is left is the chip's own edge — too narrow for a name, and two clipped letters read
                // as broken text rather than as depth. Draw bar and fill only there; the tooltip,
                // the click and the drag all still work on that edge.
                bool titleCovered = cluster.Any(t => t.Lane > s.Lane && t.Top < s.Top + TitleBand && t.Bottom > s.Top);
                // One line lower: the name sits in a clear band but the time line does not, so the
                // name is kept and the time dropped rather than printed into the chip in front.
                bool timeCovered = cluster.Any(t => t.Lane > s.Lane && t.Top < s.Top + TimeBand && t.Bottom > s.Top);
                double visible = titleCovered ? step : width;
                bool labelled = visible >= 34;
                // A white stroke around the leading edges of a staggered chip keeps it distinct from
                // the one behind, which in priority mode is very often the same colour; one pixel on
                // the left alone does nothing where two chips collide vertically. Drawn before the
                // chip, so whatever sits further forward covers the stroke of its own.
                if (s.Lane > 0)
                {
                    double sx = Gutter + col * DayWidth + left;
                    double sh = Math.Max(1, s.Bottom - s.Top - 1), sw = Math.Max(1, width - 1);
                    void Seam(double x, double y, double w, double h) =>
                        At(Timeline, new Rectangle { Width = w, Height = h, Fill = Brushes.White, IsHitTestVisible = false }, x, y);
                    Seam(sx, s.Top, 1, sh);
                    Seam(sx, s.Top - 1, sw, 1);
                    Seam(sx, s.Top + sh, sw, 1);
                }
                // The name has room, but its descenders may not. The clear band is measured, and so
                // is the name's own ink, because how much air sits above it depends on the writing:
                // Vietnamese stacks marks over capitals (Ổ, Ấ, Ề) in exactly the space a lift
                // borrows from. Where the ink fits, it is lifted by what it needs; where it cannot,
                // the name goes rather than being clipped at either edge.
                double band = cluster.Where(t => t.Lane > s.Lane && t.Top < s.Top + TitleInk && t.Bottom > s.Top)
                    .Select(t => t.Top - s.Top).DefaultIfEmpty(double.MaxValue).Min();
                var button = EventButton(s.Task, day, labelled && !timeCovered && s.Bottom - s.Top >= 31 && visible > 40,
                    visible >= RangeWidth + (s.Task.Priority == TaskPriority.High ? 9 : 0));
                button.VerticalContentAlignment = VerticalAlignment.Top;
                if (!labelled) button.Content = null;
                else if (s.Bottom - s.Top >= 31 && !timeCovered && ((StackPanel)button.Content).Children.Count == 1)
                {
                    var name = (TextBlock)((StackPanel)button.Content).Children[0];
                    name.TextWrapping = TextWrapping.Wrap;
                    name.MaxHeight = Math.Min(s.Bottom - s.Top - 3, visible > 40 ? 27 : 39);
                }
                if (!titleCovered && band < TitleInk && button.Content is StackPanel crowded &&
                    crowded.Children.Count > 0 && crowded.Children[0] is TextBlock named)
                {
                    // Leave room for stacked Vietnamese accents at a quarter-hour stagger.
                    named.FontSize = 10.5;
                    // One line only: a wrapped second line lands under the chip in front, where all
                    // but its leftmost pixels are covered and what shows reads as cut text. This also
                    // keeps the measurement below honest, since it measures a single line.
                    named.TextWrapping = TextWrapping.NoWrap;
                    if (TitleFit(named, band) is { } lift) crowded.Margin = new Thickness(0, -lift, 0, 0);
                    else button.Content = null;
                }
                button.Height = Math.Max(1, s.Bottom - s.Top - 1);
                button.Width = Math.Max(1, width - 2);
                // Leave both text bands, the resize grip and overlapping tasks clear.
                if (s.Task.Complete && visible > 40 && button.Height >= 46 &&
                    !cluster.Any(t => t.Lane > s.Lane && t.Top < s.Bottom && t.Bottom > s.Bottom - 19))
                    button.DoneMarkVisibility = Visibility.Visible;
                // Ordered by lane so the front chip is drawn last and nothing clips it.
                double bx = Gutter + col * DayWidth + left + 1;
                At(Timeline, button, bx, s.Top);
                if (s.Task.Activity != null && cluster.Count == 1 && button.Height >= 32 && button.Content is StackPanel label)
                {
                    label.RenderTransform = new TranslateTransform();
                    FollowActivityLabel(button);
                }
            }
        }
        for (var i = firstElement; i < Timeline.Children.Count; ++i)
            _dayElements[col].Add(Timeline.Children[i]);
    }

    /// <summary>How far to lift <paramref name="name"/> so its ink clears a chip starting
    /// <paramref name="band"/>px below the top of its own, or null when the ink is taller than the
    /// band and no lift can save it. Measured from the glyphs that are actually there, so an
    /// accented capital is given the room it needs instead of the room a Latin cap would need.</summary>
    private double? TitleFit(TextBlock name, double band)
    {
        var key = (name.Text, name.FontSize, name.FontFamily.Source, name.FontWeight);
        if (!_inkBoxes.TryGetValue(key, out var ink))
            _inkBoxes[key] = ink = new FormattedText(name.Text, System.Globalization.CultureInfo.CurrentCulture,
                System.Windows.FlowDirection.LeftToRight, new Typeface(name.FontFamily, name.FontStyle, name.FontWeight, name.FontStretch),
                name.FontSize, Ink, VisualTreeHelper.GetDpi(this).PixelsPerDip)
                .BuildGeometry(new Point(0, 0)).Bounds;
        if (ink.IsEmpty) return 0;
        // Dropped only when the ink cannot fit the band at all. Ink that fits is kept and lifted
        // toward the gap as far as the air above it allows, so a name is never taken away over a
        // clearance it was only ever going to be given as a courtesy.
        if (ink.Height > band) return null;
        // Whole pixels: layout rounding snaps a fractional margin to a device pixel, and a lift
        // rounded up past the air above the ink pushes the accents through the chip's own top edge.
        // Rounding the ask up and the room down keeps the result inside both bounds.
        return Math.Max(0, Math.Min(Math.Floor(ink.Top), Math.Ceiling(ink.Bottom + TitleGap - band)));
    }

    // Keep long, unobstructed logs like overnight sleep identifiable when their start scrolls away.
    private void FollowActivityLabel(TaskBlockButton block)
    {
        if (block.Content is not StackPanel { RenderTransform: TranslateTransform offset } label) return;
        var y = HoursScroll.VerticalOffset - Canvas.GetTop(block);
        offset.Y = Math.Clamp(y, 0, block.Height - 17);
        if (label.Children.Count > 1)
            label.Children[1].Visibility = block.Height - offset.Y >= 30 ? Visibility.Visible : Visibility.Hidden;
    }

    private void Fold_Click(object sender, RoutedEventArgs e)
    {
        _showSeparate = false;
        Draw();
    }

    private void DrawGroup(int col, DateTime day, Segment primary, List<Segment> cluster)
    {
        var left = Gutter + col * DayWidth + 1;
        var chip = EventButton(primary.Task, day, false);
        chip.Height = primary.Bottom - primary.Top - 1;
        chip.Width = DayWidth - 2;
        chip.VerticalContentAlignment = VerticalAlignment.Top;
        At(Timeline, chip, left, primary.Top);
        var menu = new ContextMenu();
        foreach (var segment in cluster)
        {
            var task = segment.Task;
            var row = new MenuItem { Header = new TextBlock { Text = $"{task.Title}  ·  {task.Schedule!.Label}", MaxWidth = 266,
                TextTrimming = TextTrimming.CharacterEllipsis }, ToolTip = task.Title };
            if (task.Complete) ((TextBlock)row.Header).TextDecorations = TextDecorations.Strikethrough;
            row.Click += (_, _) => EditRequested?.Invoke(task);
            menu.Items.Add(row);
        }
        menu.Items.Add(new System.Windows.Controls.Separator());
        var expand = new MenuItem { Header = "Show separately to move or resize" };
        expand.Click += (_, _) => { _showSeparate = true; Draw(); };
        menu.Items.Add(expand);
        var badge = new Button { Content = $"+{cluster.Count - 1}", Height = 21, Width = 30,
            Style = (Style)FindResource("FlatButton"), FontSize = 11, FontWeight = FontWeights.SemiBold,
            Padding = new Thickness(0), ContextMenu = menu, ToolTip = "View overlapping tasks",
            Background = cluster.Any(x => x.Task.Priority == TaskPriority.High) ? Brushes.MistyRose : Brushes.White };
        AutomationProperties.SetName(badge, $"View {cluster.Count} overlapping tasks");
        badge.Click += (_, _) =>
        {
            menu.PlacementTarget = badge;
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            menu.IsOpen = true;
        };
        At(Timeline, badge, left + chip.Width - badge.Width - 4, primary.Bottom - badge.Height - 5);
    }

    private sealed class Segment(ChecklistTask task, double top, double bottom)
    {
        public ChecklistTask Task { get; } = task;
        public double Top { get; } = top;
        public double Bottom { get; } = bottom;
        public int Lane { get; set; }
    }

    private TaskBlockButton EventButton(ChecklistTask task, DateTime day, bool showTime, bool rangeFits = true)
    {
        var r = DisplayRange(task)!;
        bool urgent = task.Priority == TaskPriority.High;
        var name = Text(task.Title, 11, Ink);
        name.FontWeight = FontWeights.SemiBold;
        if (task.Complete) name.TextDecorations = TextDecorations.Strikethrough;
        var label = new StackPanel(); label.Children.Add(name);
        // A narrow chip cannot hold a whole range; its start time alone beats "16:15–1…".
        if (showTime) label.Children.Add(Text(rangeFits ? $"{r.Start:HH:mm}–{r.End:HH:mm}" : $"{r.Start:HH:mm}", 9, Ink));
        var button = new TaskBlockButton { Style = (Style)FindResource("EventBlock"), Content = label, Tag = task, DataContext = task, ContextMenu = (ContextMenu)FindResource("TaskActions"), Background = ChipBrush(task, false, _byPriority),
            Day = day, CanResizeStart = !r.AllDay && r.Start.Date == day, CanResizeEnd = !r.AllDay && r.End.AddTicks(-1).Date == day,
            BorderBrush = ChipBrush(task, true, _byPriority), BorderThickness = new Thickness(2, 0, 0, 0), Padding = new Thickness(urgent ? 11 : 2, 0, 1, 0),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            ToolTip = $"{task.Title}\n{r.Label}\n" + (task.Priority != TaskPriority.None ? $"{task.PriorityLabel}\n" : "") +
                (task.Complete ? "Done · Right-click to reopen.\n" : "Right-click to mark done.\n") +
                (r.AllDay ? "Drag to another day or onto the time grid." : "Drag to move. Drag the top or bottom edge to resize.") };
        if (GoogleMode)
        {
            button.ContextMenu = null;
            button.ToolTip = $"{task.Title}\n{r.Label}\nClick for details. Drag to propose a change.";
        }
        // A block being dragged is a proposal, not a saved event: outline it all round and lift it off
        // the surface so it never looks like the committed chips beside it.
        if (_blockDrag?.Task == task && _blockDrag.Preview != null)
        {
            button.Opacity = 0.78;
            button.BorderThickness = new Thickness(2);
            button.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 7, ShadowDepth = 2, Opacity = 0.35, Color = Colors.Black };
        }
        AutomationProperties.SetName(button, $"{task.Title}, {r.Label}" +
            (task.Priority == TaskPriority.None ? "" : $", {task.PriorityLabel}") + (task.Complete ? ", done" : ""));
        if (task.Activity is { } activity)
        {
            button.ContextMenu = null;
            button.ToolTip = $"Activity · {activity.Name}\n{r.Label}" + (activity.Feeling == null ? "" : $" · {activity.Feeling}") + "\nClick to edit. Drag to move or resize.";
            AutomationProperties.SetName(button, button.ToolTip.ToString());
        }
        button.PreviewMouseLeftButtonDown += EventBlock_Down;
        button.MouseMove += EventBlock_Hover;
        button.Click += (_, _) => EditRequested?.Invoke(task);
        return button;
    }

    private void DrawNow()
    {
        _now.Children.Clear();
        var now = DateTime.Now;
        int index = (now.Date - FirstDay).Days;
        if (index is < 0 or > 3 || DayWidth < 1) return;
        var x = Gutter + index * DayWidth; var y = now.TimeOfDay.TotalHours * Hour;
        At(_now, new Rectangle { Width = DayWidth, Height = 1, Fill = Red }, x, y);
        At(_now, new Ellipse { Width = 6, Height = 6, Fill = Red }, x - 2, y - 2.5);
    }

    private DateTime Slot(Point p)
    {
        int day = Math.Clamp((int)Math.Floor((p.X - Gutter) / DayWidth), 0, 3);
        int quarter = Math.Clamp((int)Math.Floor(p.Y / Hour * 4), 0, 95);
        return FirstDay.AddDays(day).AddMinutes(quarter * 15);
    }
    private void Timeline_Down(object sender, MouseButtonEventArgs e)
    {
        var point = e.GetPosition(Timeline);
        if (point.X < Gutter || DayWidth <= 0) return;
        _anchor = _pointerSlot = Slot(point);
        Timeline.CaptureMouse(); DrawSelection(); e.Handled = true;
    }
    private void Timeline_Move(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_anchor.HasValue) return;
        _pointerSlot = Slot(e.GetPosition(Timeline)); DrawSelection();
    }
    private (DateTime Start, DateTime End) Selection()
    {
        var a = _anchor!.Value;
        if (a == _pointerSlot) return (a, a.AddMinutes(30));
        return a < _pointerSlot ? (a, _pointerSlot) : (_pointerSlot, a);
    }
    private void DrawSelection()
    {
        foreach (var element in _selection) Timeline.Children.Remove(element);
        _selection.Clear();
        var (a,b) = Selection();
        for (int i = 0; i < 4; i++)
        {
            var day = FirstDay.AddDays(i);
            var top = Math.Max(0, (a - day).TotalHours);
            var bottom = Math.Min(24, (b - day).TotalHours);
            if (bottom <= top) continue;
            var block = new Rectangle { Width = DayWidth - 1, Height = (bottom - top) * Hour, Fill = Blue, Opacity = .25, IsHitTestVisible = false };
            _selection.Add(block); At(Timeline, block, Gutter + i * DayWidth, top * Hour);
        }
    }
    private void Timeline_Up(object sender, MouseButtonEventArgs e)
    {
        if (!_anchor.HasValue) return;
        var (start, end) = Selection();
        Timeline.ReleaseMouseCapture();
        RangeRequested?.Invoke(start, end); e.Handled = true;
    }
    private void Timeline_LostCapture(object sender, System.Windows.Input.MouseEventArgs e)
    {
        _anchor = null;
        foreach (var element in _selection) Timeline.Children.Remove(element);
        _selection.Clear();
    }
}
