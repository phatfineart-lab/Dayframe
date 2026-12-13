using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls.Primitives;
using Button = System.Windows.Controls.Button;
using UserControl = System.Windows.Controls.UserControl;
using Point = System.Windows.Point;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using MenuItem = System.Windows.Controls.MenuItem;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using FontFamily = System.Windows.Media.FontFamily;
using HorizontalAlignment = System.Windows.HorizontalAlignment;

namespace Dayframe;

public partial class LibraryView
{
    private Slide? _pressed;
    private Point _start;
    private bool _dragging;
    private int _insertion;
    private readonly System.Windows.Threading.DispatcherTimer _scroll = new() { Interval = TimeSpan.FromMilliseconds(55) };

    private void TileDown(object sender, MouseButtonEventArgs e)
    {
        CancelDrag();
        if (ItemsControl.ContainerFromElement(Tiles, e.OriginalSource as DependencyObject) is not ListBoxItem item ||
            item.Content is not Border { Tag: Slide slide }) return;
        Tiles.SelectedItem = item.Content;
        item.Focus();
        e.Handled = true;
        if (e.ClickCount == 2) { EditSlide(slide); return; }
        _pressed = slide;
        _start = e.GetPosition(Tiles);
    }

    private void TileMove(object sender, MouseEventArgs e)
    {
        if (_pressed == null) return;
        if (e.LeftButton != MouseButtonState.Pressed) { CancelDrag(); return; }
        var point = e.GetPosition(Tiles);
        if (!_dragging)
        {
            if (Math.Abs(point.X - _start.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(point.Y - _start.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            if (!Tiles.CaptureMouse()) { CancelDrag(); return; }
            _dragging = true;
            Tiles.Cursor = System.Windows.Input.Cursors.SizeAll;
            Hint.Text = "Release to move · Esc cancels";
            _scroll.Tick += ScrollDrag;
            _scroll.Start();
        }
        Locate(point);
        e.Handled = true;
    }

    private void ScrollDrag(object? sender, EventArgs e)
    {
        var p = Mouse.GetPosition(Tiles);
        if (p.X < 0 || p.X > Tiles.ActualWidth || p.Y < 0 || p.Y > Tiles.ActualHeight) return;
        var scroll = Tiles.Template.FindName("PART_ScrollViewer", Tiles) as ScrollViewer ?? FindScroll(Tiles);
        if (scroll == null) return;
        if (p.Y < 18) scroll.ScrollToVerticalOffset(scroll.VerticalOffset - 12);
        else if (p.Y > Tiles.ActualHeight - 18) scroll.ScrollToVerticalOffset(scroll.VerticalOffset + 12);
        else return;
        Locate(p);
    }

    private static ScrollViewer? FindScroll(DependencyObject root)
    {
        if (root is ScrollViewer result) return result;
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            if (FindScroll(VisualTreeHelper.GetChild(root, i)) is { } child) return child;
        return null;
    }

    private void Locate(Point p)
    {
        _insertion = -1;
        Insertion.Visibility = Visibility.Collapsed;
        if (p.X < 0 || p.Y < 0 || p.X > Tiles.ActualWidth || p.Y > Tiles.ActualHeight) return;
        double best = double.MaxValue;
        for (int i = 0; i < Tiles.Items.Count; i++)
        {
            if (Tiles.ItemContainerGenerator.ContainerFromIndex(i) is not ListBoxItem item) continue;
            var origin = item.TranslatePoint(new Point(), Tiles);
            if (origin.Y + item.ActualHeight < 0 || origin.Y > Tiles.ActualHeight) continue;
            double dx = p.X - origin.X - item.ActualWidth / 2;
            double dy = p.Y - origin.Y - item.ActualHeight / 2;
            double distance = dx * dx + 2 * dy * dy;
            if (distance >= best) continue;
            best = distance;
            _insertion = i + (dx >= 0 ? 1 : 0);
            Canvas.SetLeft(Insertion, Math.Clamp(origin.X + (dx >= 0 ? item.ActualWidth : 0) - 2, 0, Math.Max(0, Tiles.ActualWidth - 4)));
            Canvas.SetTop(Insertion, origin.Y + 3);
            Insertion.Visibility = Visibility.Visible;
        }
    }

    private void TileUp(object sender, MouseButtonEventArgs e)
    {
        if (_pressed == null) return;
        var slide = _pressed;
        if (_dragging) Locate(e.GetPosition(Tiles));
        int slot = _dragging ? _insertion : -1;
        CancelDrag();
        if (slot >= 0) Reorder(slide, slot);
        e.Handled = true;
    }

    private void TileCaptureLost(object sender, MouseEventArgs e)
    {
        if (_dragging && !Tiles.IsMouseCaptured) CancelDrag();
    }

    private void CancelDrag()
    {
        _pressed = null;
        _dragging = false;
        _scroll.Stop();
        _scroll.Tick -= ScrollDrag;
        if (Tiles.IsMouseCaptured) Tiles.ReleaseMouseCapture();
        Tiles.ClearValue(CursorProperty);
        Insertion.Visibility = Visibility.Collapsed;
        Hint.Text = Tiles.Items.Count > 1 ? "⠿  Drag to reorder" : "";
    }
}
