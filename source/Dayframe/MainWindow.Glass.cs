using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Drawing = System.Drawing;

namespace Dayframe;

public partial class MainWindow
{
    private readonly DispatcherTimer _reflectionTick = new(DispatcherPriority.Background)
        { Interval = TimeSpan.FromMilliseconds(500) };

    private void UpdateCalendarGlass()
    {
        var calendar = _currentTab == "LocalCalendar";
        var transmission = calendar ? Math.Clamp(_state.CalendarTransparency, 0, 85) / 100.0 : 0;
        BackdropArtwork.Opacity = 1 - transmission;
        // Narrow clear edges let the compositor supply the actual colors reflected by the rim.
        BackdropArtwork.Margin = calendar && transmission > 0 ? new Thickness(0, 0, 7, 7) : new Thickness(0);
        LiveGlassRim.Visibility = calendar ? Visibility.Visible : Visibility.Collapsed;
        if (calendar && transmission > 0 && IsVisible && WindowState != WindowState.Minimized)
            _reflectionTick.Start();
        else
        {
            _reflectionTick.Stop();
            RightReflection.Source = BottomReflection.Source = null;
        }
    }

    private void RefreshGlassRim()
    {
        if (!IsVisible || ActualWidth < 60 || ActualHeight < 60) return;
        var handle = new WindowInteropHelper(this).Handle;
        var right = PointToScreen(new System.Windows.Point(ActualWidth - 5, 24));
        var bottom = PointToScreen(new System.Windows.Point(24, ActualHeight - 5));
        var end = PointToScreen(new System.Windows.Point(ActualWidth - 24, ActualHeight - 54));
        RightReflection.Source = SampleGlassEdge(handle, right, 2, (int)(end.Y - right.Y));
        BottomReflection.Source = SampleGlassEdge(handle, bottom, (int)(end.X - bottom.X), 2);
    }

    // Read just two narrow strips, in memory, from the transparent edge of our visible window.
    private static BitmapSource? SampleGlassEdge(IntPtr handle, System.Windows.Point origin, int width, int height)
    {
        if (width < 1 || height < 1 || width > 8192 || height > 8192) return null;
        int x = (int)origin.X, y = (int)origin.Y;
        if (WindowFromPoint(new Drawing.Point(x + width / 2, y + height / 2)) != handle) return null;
        try
        {
            using var bitmap = new Drawing.Bitmap(width, height);
            using (var graphics = Drawing.Graphics.FromImage(bitmap))
                graphics.CopyFromScreen(x, y, 0, 0, bitmap.Size, Drawing.CopyPixelOperation.SourceCopy);
            var native = bitmap.GetHbitmap();
            try { return Imaging.CreateBitmapSourceFromHBitmap(native, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); }
            finally { DeleteObject(native); }
        }
        catch (System.ComponentModel.Win32Exception) { return null; }
    }

    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Drawing.Point point);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
}
