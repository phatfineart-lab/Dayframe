using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using Point = System.Windows.Point;

namespace Dayframe;

public partial class MainWindow
{
    private Thumb? _dragGrip;
    private Point _gripStart;
    private Point _gripScreenStart;
    private int _dropSlot = -1;
    private readonly DispatcherTimer _taskScrollTick = new() { Interval = TimeSpan.FromMilliseconds(70) };

    private void TaskGrip_Started(object sender, DragStartedEventArgs e)
    {
        _dragGrip = (Thumb)sender;
        _gripStart = new Point(e.HorizontalOffset, e.VerticalOffset);
        _gripScreenStart = _dragGrip.PointToScreen(_gripStart);
        _taskScrollTick.Tick += TaskScrollTick;
    }

    private void TaskGrip_Moved(object sender, DragDeltaEventArgs e)
    {
        if (sender != _dragGrip) return;
        if (!_taskScrollTick.IsEnabled && Math.Abs(e.VerticalChange) < SystemParameters.MinimumVerticalDragDistance) return;
        var point = _dragGrip.TranslatePoint(_gripStart + new Vector(e.HorizontalChange, e.VerticalChange), DailyScroll);
        _taskScrollTick.Start();
        UpdateTaskDrop(point);
    }

    private void TaskScrollTick(object? sender, EventArgs e)
    {
        var point = Mouse.GetPosition(DailyScroll);
        if (point.X >= 0 && point.X < DailyScroll.ActualWidth && point.Y >= 0 && point.Y < DailyScroll.ActualHeight)
        {
            var step = point.Y < 18 ? -16 : point.Y > DailyScroll.ActualHeight - 18 ? 16 : 0;
            if (step != 0 && DailyScroll.ScrollableHeight > 0)
            {
                DailyScroll.ScrollToVerticalOffset(DailyScroll.VerticalOffset + step);
                DailyScroll.UpdateLayout();
            }
        }
        UpdateTaskDrop(point);
    }

    private void UpdateTaskDrop(Point point)
    {
        _dropSlot = -1;
        TaskDropLine.Visibility = Visibility.Collapsed;
        if (_dragGrip == null || !new Rect(DailyScroll.RenderSize).Contains(point)) return;

        double line = 0;
        for (var index = 0; index < DailyList.Items.Count; index++)
        {
            if (DailyList.ItemContainerGenerator.ContainerFromIndex(index) is not FrameworkElement row) return;
            var top = row.TranslatePoint(new Point(), DailyScroll).Y;
            if (point.Y < top + row.ActualHeight / 2)
            {
                _dropSlot = index;
                line = top;
                break;
            }
            _dropSlot = index + 1;
            line = top + row.ActualHeight;
        }
        if (IsOneTimeList && _dragGrip.DataContext is ChecklistTask dragged)
        {
            var boundary = DailyList.Items.Cast<ChecklistTask>().Count(t => !t.Complete);
            var clamped = dragged.Complete ? Math.Max(boundary, _dropSlot) : Math.Min(boundary, _dropSlot);
            if (clamped != _dropSlot && DailyList.ItemContainerGenerator.ContainerFromIndex(boundary) is FrameworkElement firstDone)
            {
                _dropSlot = clamped;
                line = firstDone.TranslatePoint(new Point(), DailyScroll).Y;
            }
        }
        TaskDropOffset.Y = Math.Clamp(line, 0, Math.Max(0, DailyScroll.ActualHeight - 2));
        TaskDropLine.Visibility = _dropSlot >= 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void TaskGrip_Released(object sender, DragCompletedEventArgs e)
    {
        if (sender != _dragGrip) return;
        if (!e.Canceled && _taskScrollTick.IsEnabled)
            UpdateTaskDrop(DailyScroll.PointFromScreen(_gripScreenStart + new Vector(e.HorizontalChange, e.VerticalChange)));
        var task = (ChecklistTask)_dragGrip.DataContext;
        var slot = _dropSlot;
        _dragGrip = null;
        _dropSlot = -1;
        _taskScrollTick.Stop();
        _taskScrollTick.Tick -= TaskScrollTick;
        TaskDropLine.Visibility = Visibility.Collapsed;
        if (e.Canceled || slot < 0) return;

        var tasks = CurrentTasks;
        var from = tasks.IndexOf(task);
        var visibleFrom = DailyList.Items.IndexOf(task);
        if (from < 0 || visibleFrom < 0 || slot > DailyList.Items.Count) return;
        // The visible partition omits archived rows. Move relative to the displayed
        // neighbour instead of using a filtered row number as a saved-list index.
        var neighbour = (ChecklistTask)DailyList.Items[slot > visibleFrom ? slot - 1 : slot];
        if (IsOneTimeList && neighbour.Complete != task.Complete) return;
        var to = tasks.IndexOf(neighbour);
        if (to < 0) return;
        if (to == from) return;
        void Move()
        {
            tasks.RemoveAt(from);
            tasks.Insert(to, task);
        }
        if (!IsOneTimeList) HabitTracker.TryChange(tasks, DailyClock(), Move, Save);
        else
        {
            Move();
            if (!Save())
            {
                tasks.RemoveAt(to);
                tasks.Insert(from, task);
            }
        }
        RefreshDaily();
    }
}
