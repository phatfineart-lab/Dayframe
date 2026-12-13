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
    private static readonly int?[] Durations = [null, 5, 10, 15, 30, 60, 120, 300, 600, 1800, 3600];
    private PhotoCrop _crop = new();
    private bool _custom, _syncZoom;
    private Point? _panStart;
    private PhotoCrop _panOrigin = new();
    private bool _wasCustom;
    private double _previewWidth, _previewHeight;

    private void EditClick(object sender, RoutedEventArgs e)
    {
        if (Selected is { } slide) EditSlide(slide);
    }

    private async void EditSlide(Slide slide, bool added = false)
    {
        var revision = ++_revision;
        _editing = slide;
        _newQuote = added;
        var photo = slide.Kind == SlideKind.Photo;
        Title.Text = photo ? "Edit photo" : added ? "New quote" : "Edit quote";
        Browser.Visibility = Add.Visibility = Visibility.Collapsed;
        Editor.Visibility = Commit.Visibility = Visibility.Visible;
        Stage.Visibility = ZoomBar.Visibility = photo ? Visibility.Visible : Visibility.Collapsed;
        QuoteForm.Visibility = photo ? Visibility.Collapsed : Visibility.Visible;
        Duration.SelectedIndex = Math.Max(0, Array.IndexOf(Durations, slide.Seconds));
        Transition.SelectedIndex = slide.Cut ? 1 : 0;
        Transition.ToolTip = "Crossfade blends into this slide when animations are enabled.";
        Commit.IsEnabled = true;
        if (!photo)
        {
            Words.Text = slide.Text;
            Author.Text = slide.Attribution;
            Words.Focus();
            return;
        }
        _custom = slide.Crop != null;
        _crop = slide.Crop ?? new();
        SyncZoom();
        Preview.Source = null;
        Viewport.Visibility = Visibility.Hidden;
        Shade.Data = null;
        Loading.Text = "Loading photo…";
        Loading.Visibility = Visibility.Visible;
        Commit.IsEnabled = false;
        Back.Focus();
        try
        {
            var path = _store.GetPhotoPath(slide);
            var image = await System.Threading.Tasks.Task.Run(() => MainWindow.DecodePhoto(path, 1600, 1600, false));
            if (revision != _revision) return;
            Preview.Source = image;
            Loading.Visibility = Visibility.Collapsed;
            Commit.IsEnabled = true;
            LayoutCrop();
        }
        catch (Exception)
        {
            if (revision == _revision) Loading.Text = "Photo unavailable";
        }
    }

    private void PreviewSize(object sender, SizeChangedEventArgs e) => LayoutCrop();
    private void LayoutCrop()
    {
        if (Preview.Source is not BitmapSource photo || Stage.ActualWidth < 20 || Stage.ActualHeight < 20) return;
        var w = Stage.ActualWidth;
        var h = Stage.ActualHeight;
        Stage.Clip = new RectangleGeometry(new Rect(0, 0, w, h), 12, 12);
        var ratio = _main.FrameRatio;
        var frameH = Math.Min(h - 12, (w - 12) / ratio);
        var frameW = frameH * ratio;
        var frame = new Rect((w - frameW) / 2, (h - frameH) / 2, frameW, frameH);
        var view = _crop.View(photo.PixelWidth, photo.PixelHeight, ratio);
        var fit = !_custom && !_state.FillPhotos;
        double scale = fit ? Math.Min(frameW / photo.PixelWidth, frameH / photo.PixelHeight) : frameW / view.Width;
        Preview.Width = _previewWidth = photo.PixelWidth * scale;
        Preview.Height = _previewHeight = photo.PixelHeight * scale;
        Canvas.SetLeft(Preview, fit ? (w - _previewWidth) / 2 : frame.Left - view.X * scale);
        Canvas.SetTop(Preview, fit ? (h - _previewHeight) / 2 : frame.Top - view.Y * scale);
        Canvas.SetLeft(Viewport, frame.Left); Canvas.SetTop(Viewport, frame.Top);
        Viewport.Width = frame.Width; Viewport.Height = frame.Height;
        Viewport.Visibility = Visibility.Visible;
        Shade.Data = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(new Rect(0, 0, w, h)), new RectangleGeometry(frame));
        Mode.Content = _custom ? "Crop" : fit ? "Fit" : "Fill";
        Mode.Background = (Brush)FindResource(_custom ? "IrisSelection" : "GlassFill");
    }

    private void PanStart(object sender, MouseButtonEventArgs e)
    {
        if (Preview.Source == null || !Stage.CaptureMouse()) return;
        StartPan(e.GetPosition(Stage));
        e.Handled = true;
    }

    private void StartPan(Point start)
    {
        _panStart = start;
        _wasCustom = _custom;
        _custom = true;
        LayoutCrop();
        _panOrigin = _crop;
        Thirds.Visibility = Visibility.Visible;
    }

    private void Shift(PhotoCrop from, double dx, double dy)
    {
        if (_previewWidth <= 0 || _previewHeight <= 0) return;
        if (!_custom) { _custom = true; LayoutCrop(); }
        var v = from.View(_previewWidth, _previewHeight, _main.FrameRatio);
        var x = Math.Clamp(v.X - dx, 0, Math.Max(0, _previewWidth - v.Width));
        var y = Math.Clamp(v.Y - dy, 0, Math.Max(0, _previewHeight - v.Height));
        _crop = new PhotoCrop((x + v.Width / 2) / _previewWidth, (y + v.Height / 2) / _previewHeight, from.Zoom);
        LayoutCrop();
    }

    private void PanMove(object sender, MouseEventArgs e)
    {
        if (_panStart is not Point start) return;
        var delta = e.GetPosition(Stage) - start;
        Shift(_panOrigin, delta.X, delta.Y);
    }

    private void PanEnd(object sender, MouseButtonEventArgs e) => Stage.ReleaseMouseCapture();
    private void EndPan(object sender, MouseEventArgs e) { _panStart = null; Thirds.Visibility = Visibility.Collapsed; }
    private void CancelPan()
    {
        _crop = _panOrigin; _custom = _wasCustom;
        Stage.ReleaseMouseCapture();
        _panStart = null;
        Thirds.Visibility = Visibility.Collapsed;
        LayoutCrop();
    }

    private void ModeClick(object sender, RoutedEventArgs e)
    {
        _custom = !_custom;
        _crop = new();
        SyncZoom(); LayoutCrop();
    }

    private void ResetClick(object sender, RoutedEventArgs e)
    {
        _custom = false;
        _crop = new();
        SyncZoom(); LayoutCrop();
    }

    private void SyncZoom() { _syncZoom = true; Zoom.Value = _crop.Zoom; _syncZoom = false; }
    private void ZoomChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_syncZoom || _editing == null) return;
        _custom = true;
        _crop = _crop with { Zoom = e.NewValue };
        LayoutCrop();
    }
    private void ZoomIn(object sender, RoutedEventArgs e) => Zoom.Value += .15;
    private void ZoomOut(object sender, RoutedEventArgs e) => Zoom.Value -= .15;
    private void ZoomWheel(object sender, MouseWheelEventArgs e) { Zoom.Value += Math.Sign(e.Delta) * .1; e.Handled = true; }

    private void SaveClick(object sender, RoutedEventArgs e)
    {
        if (AlbumForm.IsVisible) { SaveAlbum(); return; }
        if (_editing is not { } slide) return;
        var old = (slide.Text, slide.Attribution, slide.Crop, slide.Seconds, slide.Cut);
        if (slide.Kind == SlideKind.Quote)
        {
            if (string.IsNullOrWhiteSpace(Words.Text)) { Title.Text = "Enter a quote"; Words.Focus(); return; }
            slide.Text = Words.Text.Trim();
            slide.Attribution = Author.Text.Trim();
        }
        else slide.Crop = _custom ? _crop.Clamp() : null;
        slide.Seconds = Durations[Duration.SelectedIndex];
        slide.Cut = Transition.SelectedIndex == 1;
        if (_newQuote) _state.Slides.Add(slide);
        if (!_main.LibraryChanged(slide.Id))
        {
            if (_newQuote) _state.Slides.Remove(slide);
            (slide.Text, slide.Attribution, slide.Crop, slide.Seconds, slide.Cut) = old;
            return;
        }
        Browse(slide);
    }
}
