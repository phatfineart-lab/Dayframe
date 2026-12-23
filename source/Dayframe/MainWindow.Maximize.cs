using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Interop;
using System.Windows.Media;
using Forms = System.Windows.Forms;

namespace Dayframe;

public partial class MainWindow
{
    private static readonly Geometry MaximizeGlyph = Geometry.Parse("M1,1 H12 V12 H1 Z");
    private static readonly Geometry RestoreGlyph = Geometry.Parse("M1,4 H10 V13 H1 Z M4,4 V1 H13 V10 H10");

    private void InitializeMaximize()
    {
        SourceInitialized += (_, _) => HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)?.AddHook(FitWorkArea);
        StateChanged += (_, _) => UpdateMaximizeButtons();
        UpdateMaximizeButtons();
    }

    private void Maximize_Click(object sender, RoutedEventArgs e)
    {
        if (WindowState == WindowState.Normal)
        {
            // A resize may still be inside the geometry save debounce.
            if (_geometryTimer.IsEnabled) Save();
            WindowState = WindowState.Maximized;
        }
        else WindowState = WindowState.Normal;
    }

    private void UpdateMaximizeButtons()
    {
        bool expanded = WindowState == WindowState.Maximized;
        var label = expanded ? "Restore widget" : "Maximize";
        PhotoWindowIcon.Data = WorkspaceWindowIcon.Data = expanded ? RestoreGlyph : MaximizeGlyph;
        foreach (var button in new[] { PhotoMaximize, WorkspaceMaximize })
        {
            button.ToolTip = label;
            AutomationProperties.SetName(button, label);
        }
        UpdateResizeGrips();
    }

    private void UpdateResizeGrips()
    {
        PhotoResize.Visibility = WindowState == WindowState.Normal ? Visibility.Visible : Visibility.Collapsed;
        WorkspaceResize.Visibility = _currentTab == "Image" ? Visibility.Collapsed : PhotoResize.Visibility;
    }

    // Borderless windows otherwise cover the taskbar. Win32 expects monitor-relative pixels.
    [StructLayout(LayoutKind.Sequential)]
    private struct MinMaxInfo
    {
        public System.Drawing.Point Reserved, MaxSize, MaxPosition, MinTrack, MaxTrack;
    }

    private static IntPtr FitWorkArea(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int WmGetMinMaxInfo = 0x0024;
        if (message != WmGetMinMaxInfo) return IntPtr.Zero;
        var screen = Forms.Screen.FromHandle(hwnd);
        var area = screen.WorkingArea;
        var info = Marshal.PtrToStructure<MinMaxInfo>(lParam);
        info.MaxPosition = new(area.Left - screen.Bounds.Left, area.Top - screen.Bounds.Top);
        info.MaxSize = new(area.Width, area.Height);
        Marshal.StructureToPtr(info, lParam, false);
        handled = true;
        return IntPtr.Zero;
    }
}
