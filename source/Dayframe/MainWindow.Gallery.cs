using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace Dayframe;

public partial class MainWindow
{
    private string _galleryReturn = "Image";
    private Slide? CurrentSlide => _state.Slides.ElementAtOrDefault(_index);
    private List<Slide> PlayOrder => Gallery.Items(_state, _state.PlayingAlbum);
    private int SlideSeconds => CurrentSlide?.Seconds ?? Math.Clamp(_state.IntervalSeconds, 5, 86400);
    internal double FrameRatio => Math.Max(1, Width - 72) / Math.Max(1, Height);

    private void ResolveSlide(string? preferredId)
    {
        var order = PlayOrder;
        if (order.Count == 0) { _state.PlayingAlbum = null; order = _state.Slides; }
        var selected = order.FirstOrDefault(s => s.Id == preferredId)
            ?? (CurrentSlide is { } current && order.Contains(current) ? current : order.FirstOrDefault());
        _index = selected == null ? 0 : _state.Slides.IndexOf(selected);
    }

    internal void PlayAlbum(string? album, Slide slide)
    {
        var old = _state.PlayingAlbum;
        _state.PlayingAlbum = album;
        if (!LibraryChanged(slide.Id)) { _state.PlayingAlbum = old; return; }
        if (_paused) Pause_Click(this, new RoutedEventArgs());
        SelectPage("Image");
    }

    internal void LeaveLibrary()
    {
        SelectPage(_galleryReturn);
        if (_galleryReturn == "Settings") OpenSettingsGroup("Photos");
    }

    private void ImageTabClick(object sender, RoutedEventArgs e)
    {
        if (_currentTab == "Library") SelectPage("Image");
    }

    private static BitmapSource RenderSlide(string path, int width, int height, bool fill, PhotoCrop? crop, double ratio)
    {
        if (crop == null) return DecodePhoto(path, width, height, fill);
        var source = DecodePhoto(path, (int)Math.Ceiling(width * crop.Zoom), (int)Math.Ceiling(height * crop.Zoom), true);
        var result = new CroppedBitmap(source, crop.Pixels(source.PixelWidth, source.PixelHeight, ratio));
        result.Freeze();
        return result;
    }

    // Only snapshot the outgoing slide. The rail, notification dot and hover controls stay live.
    private void BeginFade(bool requested)
    {
        ClearFade();
        if (!requested || !MotionEnabled || CurrentSlide?.Cut != false || EmptyPanel.IsVisible ||
            SlideSurface.ActualWidth <= 0 || SlideSurface.ActualHeight <= 0) return;
        var dpi = VisualTreeHelper.GetDpi(this);
        int width = (int)Math.Ceiling(SlideSurface.ActualWidth * dpi.DpiScaleX);
        int height = (int)Math.Ceiling(SlideSurface.ActualHeight * dpi.DpiScaleY);
        if ((long)width * height > 16000000) return;
        var snapshot = new RenderTargetBitmap(width, height, dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        snapshot.Render(SlideSurface);
        snapshot.Freeze();
        FadingSlide.Source = snapshot;
    }

    private void FinishFade()
    {
        if (FadingSlide.Source is not { } snapshot) return;
        var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(420))
            { EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
        fade.Completed += (_, _) => { if (FadingSlide.Source == snapshot) ClearFade(); };
        FadingSlide.BeginAnimation(OpacityProperty, fade);
    }

    private void ClearFade()
    {
        FadingSlide.BeginAnimation(OpacityProperty, null);
        FadingSlide.Source = null;
    }
}
