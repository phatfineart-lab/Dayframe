using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Dayframe;

/// <summary>Keeps Windows' native topmost state aligned with the saved pin setting.</summary>
public sealed class TopmostGuard : IDisposable
{
    private const int GwlExStyle = -20;
    private const int WsExTopmost = 0x00000008;
    private const int WmWindowPosChanged = 0x0047;
    private const int WmStyleChanged = 0x007D;
    private const uint NoSize = 0x0001, NoMove = 0x0002, NoActivate = 0x0010, NoOwnerZOrder = 0x0200;
    private static readonly IntPtr HwndTopmost = new(-1);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

    private readonly Window _window;
    private readonly Func<bool> _isPinned;
    private readonly DispatcherTimer _checkTimer;
    private HwndSource? _source;
    private bool _queued;
    private bool _disposed;

    public TopmostGuard(Window window, Func<bool> isPinned)
    {
        _window = window;
        _isPinned = isPinned;
        _checkTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _checkTimer.Tick += CheckTimer_Tick;
        _window.SourceInitialized += Window_SourceInitialized;
        _window.Loaded += Window_Loaded;
        _window.Deactivated += Window_Deactivated;
        _window.IsVisibleChanged += Window_IsVisibleChanged;
    }

    private void Window_SourceInitialized(object? sender, EventArgs e)
    {
        _source = HwndSource.FromHwnd(new WindowInteropHelper(_window).Handle);
        _source?.AddHook(WindowMessage);
    }

    private void Window_Loaded(object sender, RoutedEventArgs e) { _checkTimer.Start(); QueueCheck(); }
    private void Window_Deactivated(object? sender, EventArgs e) => QueueCheck();
    private void Window_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e) => QueueCheck();
    private void CheckTimer_Tick(object? sender, EventArgs e) => EnsurePinned();

    private IntPtr WindowMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message is WmWindowPosChanged or WmStyleChanged) QueueCheck();
        return IntPtr.Zero;
    }

    public void QueueCheck()
    {
        if (_disposed || _queued || !_isPinned()) return;
        _queued = true;
        _window.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
        {
            _queued = false;
            EnsurePinned();
        }));
    }

    private void EnsurePinned()
    {
        if (_disposed || !_isPinned() || !_window.IsVisible || _source is null || _source.IsDisposed) return;
        if (!_window.Topmost) _window.Topmost = true;
        var hwnd = _source.Handle;
        if ((GetWindowLong(hwnd, GwlExStyle) & WsExTopmost) != 0) return;
        if (!SetWindowPos(hwnd, HwndTopmost, 0, 0, 0, 0, NoMove | NoSize | NoActivate | NoOwnerZOrder))
            Trace.TraceWarning("Dayframe could not restore its pinned window state (Windows error {0}).", Marshal.GetLastWin32Error());
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _checkTimer.Stop();
        _checkTimer.Tick -= CheckTimer_Tick;
        _window.SourceInitialized -= Window_SourceInitialized;
        _window.Loaded -= Window_Loaded;
        _window.Deactivated -= Window_Deactivated;
        _window.IsVisibleChanged -= Window_IsVisibleChanged;
        if (_source is { IsDisposed: false }) _source.RemoveHook(WindowMessage);
    }
}
