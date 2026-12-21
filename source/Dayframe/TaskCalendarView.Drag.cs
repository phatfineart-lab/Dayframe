using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Point = System.Windows.Point;
using Cursors = System.Windows.Input.Cursors;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;

namespace Dayframe;

public sealed class TaskBlockButton : System.Windows.Controls.Button
{
    public DateTime Day { get; init; }
    public bool CanResizeStart { get; init; }
    public bool CanResizeEnd { get; init; }
    public Visibility DoneMarkVisibility { get; set; } = Visibility.Collapsed;
}

public partial class TaskCalendarView
{
    private enum DragPart { Move, Start, End }

    /// <summary>A block being moved or resized, or — when Source and Original are null — an
    /// unscheduled task being dragged out of the tray to be given its first time range.</summary>
    private sealed class BlockDrag(TaskBlockButton? source, ChecklistTask task, DragPart part, Point down, DateTime pointerTime)
    {
        public readonly TaskBlockButton? Source = source;
        public readonly ChecklistTask Task = task;
        public readonly TaskTimeRange? Original = task.Schedule;
        public readonly DragPart Part = part;
        public readonly Point Down = down;
        public readonly DateTime PointerTime = pointerTime;
        public bool Started;
        public TaskTimeRange? Preview;
    }

    /// <summary>How long a task dropped out of the tray lasts until it is edited.</summary>
    private static readonly TimeSpan NewTaskLength = TimeSpan.FromMinutes(30);

    private BlockDrag? _blockDrag;
    private readonly DispatcherTimer _dragScroll = new() { Interval = TimeSpan.FromMilliseconds(65) };
    private int _pageDirection;
    private long _pageAfter;
    public event Action<ChecklistTask, TaskTimeRange>? RangeChanged;

    private TaskTimeRange? DisplayRange(ChecklistTask task) =>
        _blockDrag?.Task == task ? _blockDrag.Preview ?? task.Schedule : task.Schedule;

    private void InitializeEventDragging()
    {
        PreviewMouseMove += (_, e) =>
        {
            if (_blockDrag == null) return;
            UpdateEventDrag(e.GetPosition(this));
            e.Handled = true;
        };
        PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (_blockDrag == null) return;
            FinishEventDrag(e.GetPosition(this)); e.Handled = true;
        };
        LostMouseCapture += (_, _) => { if (!IsMouseCaptured) CancelEventDrag(); };
        PreviewKeyDown += (_, e) =>
        {
            if (_blockDrag == null || e.Key != Key.Escape) return;
            CancelEventDrag(); e.Handled = true;
        };
        _dragScroll.Tick += (_, _) => ScrollDuringDrag();
    }

    private static DragPart PartAt(TaskBlockButton block, double y)
    {
        // Leave a usable middle even on the shortest rendered blocks.
        var edge = Math.Min(6, block.ActualHeight / 4);
        if (block.CanResizeStart && y <= edge) return DragPart.Start;
        if (block.CanResizeEnd && y >= block.ActualHeight - edge) return DragPart.End;
        return DragPart.Move;
    }

    private void EventBlock_Hover(object sender, MouseEventArgs e)
    {
        var block = (TaskBlockButton)sender;
        block.Cursor = PartAt(block, e.GetPosition(block).Y) == DragPart.Move ? Cursors.SizeAll : Cursors.SizeNS;
    }

    private void EventBlock_Down(object sender, MouseButtonEventArgs e)
    {
        var block = (TaskBlockButton)sender;
        BeginEventDrag(block, e.GetPosition(block));
        e.Handled = true;
    }

    private void BeginEventDrag(TaskBlockButton block, Point local, bool capture = true)
    {
        if (_blockDrag != null || DayWidth <= 0 || block.Tag is not ChecklistTask { Schedule: { } range }) return;
        var down = block.TranslatePoint(local, this);
        var minute = range.AllDay ? 0 : Math.Clamp(block.TranslatePoint(local, Timeline).Y / Hour * 60, 0, 1440);
        Focus();
        if (capture && !CaptureMouse()) return;
        _blockDrag = new BlockDrag(block, (ChecklistTask)block.Tag, PartAt(block, local.Y), down, block.Day.AddMinutes(minute));
    }

    private void TrayItem_Down(object sender, MouseButtonEventArgs e)
    {
        var row = (FrameworkElement)sender;
        if (row.DataContext is not ChecklistTask task) return;
        BeginTrayDrag(task, row.TranslatePoint(e.GetPosition(row), this));
        e.Handled = true;
    }

    /// <summary>Starts placing a task that has no time range yet. Releasing without moving opens its
    /// editor instead, so the tray stays useful for a plain click.</summary>
    private void BeginTrayDrag(ChecklistTask task, Point down, bool capture = true)
    {
        // Only a task that has no range belongs to the tray; this drag would replace one it already had.
        if (_blockDrag != null || DayWidth <= 0 || task.Schedule != null) return;
        Focus();
        if (capture && !CaptureMouse()) return;
        _blockDrag = new BlockDrag(null, task, DragPart.Move, down, DateTime.MinValue);
    }

    private TaskTimeRange? ProposedRange(BlockDrag drag, Point point)
    {
        var p = TranslatePoint(point, Timeline);
        if (p.X < Gutter || p.X >= Timeline.ActualWidth || DayWidth <= 0) return null;
        var day = FirstDay.AddDays(Math.Clamp((int)((p.X - Gutter) / DayWidth), 0, 3));
        bool allDay = new Rect(AllDayScroll.RenderSize).Contains(TranslatePoint(point, AllDayScroll));
        if (allDay && drag.Task.Activity != null) return null;
        if (!allDay && !new Rect(HoursScroll.RenderSize).Contains(TranslatePoint(point, HoursScroll))) return null;
        if (drag.Original is not { } original || drag.Source is not { } source)
        {
            // A task from the tray has no range to move: it takes the hovered quarter hour.
            if (allDay) return new TaskTimeRange { Start = day, End = day.AddDays(1), AllDay = true };
            var slot = day.AddMinutes(Math.Clamp(Math.Round(p.Y / Hour * 4) * 15, 0, 1425));
            return new TaskTimeRange { Start = slot, End = slot + NewTaskLength };
        }
        var duration = original.End - original.Start;

        DateTime start = original.Start, end = original.End;
        try
        {
            if (allDay)
            {
                if (drag.Part != DragPart.Move) return null;
                var days = (original.End.AddTicks(-1).Date - original.Start.Date).Days + 1;
                start = original.Start.Date.AddDays((day - source.Day).Days);
                end = start.AddDays(days);
            }
            else
            {
                var pointer = day.AddMinutes(Math.Clamp(p.Y / Hour * 60, 0, 1440));
                if (original.AllDay)
                {
                    start = day.AddMinutes(Math.Min(1425, Math.Round(pointer.Subtract(day).TotalMinutes / 15) * 15))
                        .AddDays((original.Start.Date - source.Day).Days);
                    end = start + duration - TimeSpan.FromDays(1) + TimeSpan.FromHours(1);
                }
                else
                {
                    // Relative snapping preserves the minute offset of a hand-entered time.
                    var delta = TimeSpan.FromMinutes(Math.Round((pointer - drag.PointerTime).TotalMinutes / 15, MidpointRounding.AwayFromZero) * 15);
                    var minimum = duration < TimeSpan.FromMinutes(15) ? duration : TimeSpan.FromMinutes(15);
                    if (drag.Part != DragPart.End) start += delta;
                    if (drag.Part != DragPart.Start) end += delta;
                    if (drag.Part == DragPart.Start && start > end - minimum) start = end - minimum;
                    if (drag.Part == DragPart.End && end < start + minimum) end = start + minimum;
                }
            }
        }
        catch (ArgumentOutOfRangeException) { return null; }
        return new TaskTimeRange { Start = start, End = end, AllDay = allDay };
    }

    private void UpdateEventDrag(Point point)
    {
        if (_blockDrag is not { } drag) return;
        if (!drag.Started)
        {
            var offset = point - drag.Down;
            if (Math.Abs(offset.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(offset.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            drag.Started = true;
            // Give the grid its full height back: from here the ghost block shows where the task lands.
            if (drag.Source == null) SetTrayOpen(false);
            _dragScroll.Start();
        }
        var next = ProposedRange(drag, point);
        if (SameRange(next, drag.Preview) && (next != null || Cursor == Cursors.No)) return;
        var previous = DisplayRange(drag.Task);
        drag.Preview = next;
        RedrawPreview(previous, DisplayRange(drag.Task));
        RangeTitle.Text = next == null ? "Release to cancel" : !next.AllDay && next.Start.Date == next.End.Date
            ? $"{next.Start:HH:mm} – {next.End:HH:mm}" : next.Label;
        RangeTitle.ToolTip = next?.Label ?? RangeTitle.Text;
        Cursor = next == null ? Cursors.No : drag.Part == DragPart.Move ? Cursors.SizeAll : Cursors.SizeNS;
    }

    private static bool SameRange(TaskTimeRange? a, TaskTimeRange? b) =>
        a?.Start == b?.Start && a?.End == b?.End && a?.AllDay == b?.AllDay;

    private void ScrollDuringDrag()
    {
        if (_blockDrag?.Started != true) return;
        int direction = Over(BackButton) ? -1 : Over(NextButton) ? 1 : 0;
        if (direction != _pageDirection)
        {
            _pageDirection = direction;
            _pageAfter = Environment.TickCount64 + 650;
        }
        if (direction != 0)
        {
            if (Environment.TickCount64 >= _pageAfter)
            {
                Navigate(direction * 4);
                _pageAfter = Environment.TickCount64 + 850;
            }
            return;
        }
        var p = Mouse.GetPosition(HoursScroll);
        if (!new Rect(HoursScroll.RenderSize).Contains(p) || p.X < Gutter) return;
        var step = p.Y < 17 ? -10 : p.Y > HoursScroll.ActualHeight - 17 ? 10 : 0;
        var target = Math.Clamp(HoursScroll.VerticalOffset + step, 0, HoursScroll.ScrollableHeight);
        if (target == HoursScroll.VerticalOffset) return;
        HoursScroll.ScrollToVerticalOffset(target);
        HoursScroll.UpdateLayout();
        UpdateEventDrag(Mouse.GetPosition(this));
    }

    private static bool Over(FrameworkElement control) =>
        new Rect(control.RenderSize).Contains(Mouse.GetPosition(control));

    private void FinishEventDrag(Point point)
    {
        if (_blockDrag is not { } drag) return;
        UpdateEventDrag(point);
        // A press that never moved opens the editor: on a block only when it was released over it,
        // and on a tray row always, since the row is gone from under the pointer once the tray closes.
        bool click = !drag.Started && (drag.Source is not { } source || (IsAncestorOf(source) &&
            new Rect(source.RenderSize).Contains(TranslatePoint(point, source))));
        var next = drag.Preview;
        ClearEventDrag();
        if (click) { EditRequested?.Invoke(drag.Task); return; }
        if (next != null && !SameRange(next, drag.Original) && ReferenceEquals(drag.Task.Schedule, drag.Original))
            RangeChanged?.Invoke(drag.Task, next);
        if (drag.Started) Draw();
    }

    private void ClearEventDrag()
    {
        _blockDrag = null;
        _pageDirection = 0;
        _dragScroll.Stop();
        Cursor = null;
        if (IsMouseCaptured) ReleaseMouseCapture();
    }

    private void CancelEventDrag()
    {
        if (_blockDrag == null) return;
        var redraw = _blockDrag.Started;
        ClearEventDrag();
        if (redraw && IsVisible) Draw();
    }
}
