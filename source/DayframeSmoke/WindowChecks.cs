using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Dayframe;

internal static partial class VisualReview
{
    private static async Task CheckWindow(MainWindow window, AppState live, LibraryStore store, string output)
    {
        void Click(Button button)
        {
            if (!button.IsVisible || !button.IsEnabled) throw new Exception("Unavailable: " + button.Name);
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.UpdateLayout();
        }
        window.Width = 420;
        window.Height = 440;
        live.TaskCalendarMode = true;
        window.SelectPage("Tasks");
        await Shot(window, output, "widget");
        var left = window.Left;
        var top = window.Top;
        Click(window.WorkspaceMaximize);
        await Shot(window, output, "maximized");
        var area = SystemParameters.WorkArea;
        var origin = window.PointToScreen(new Point());
        if (window.WindowState != WindowState.Maximized || window.WorkspaceResize.IsVisible ||
            Math.Abs(window.ActualWidth - area.Width) > 1 || Math.Abs(window.ActualHeight - area.Height) > 1 ||
            AutomationProperties.GetName(window.WorkspaceMaximize) != "Restore widget")
            throw new Exception($"Maximized bounds {window.ActualWidth} × {window.ActualHeight} at {origin}, expected {area}");
        Click(window.WorkspaceMinimize);
        window.ShowFromAnotherLaunch();
        if (window.WindowState != WindowState.Maximized) throw new Exception("Tray changed window size");
        window.SelectPage("Calendar");
        window.SelectPage("Image");
        await Task.Delay(800);
        typeof(MainWindow).GetMethod("SetChromeVisible", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(window, [true, false]);
        var stored = store.Load();
        if (window.PhotoResize.IsVisible || stored.Width != 348 || stored.Height != 440 ||
            stored.Left != left || stored.Top != top) throw new Exception($"Wrong saved bounds: {stored.Width}, {stored.Height}, {stored.Left}, {stored.Top}");
        Click(window.PhotoMaximize);
        await Task.Delay(700); // Wait for the resized image to finish restoring hover-only chrome.
        if (window.WindowState != WindowState.Normal || Math.Abs(window.Left - left) > 1 || Math.Abs(window.Top - top) > 1 ||
            window.ActualWidth != 420 || window.ActualHeight != 440 || !window.PhotoResize.IsVisible)
            throw new Exception($"Wrong restored bounds {window.Left}, {window.Top}, {window.ActualWidth}, {window.ActualHeight}");
        typeof(MainWindow).GetMethod("SetChromeVisible", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(window, [true, false]);
        await Shot(window, output, "photo");
        Click(window.PhotoMaximize);
        window.SelectPage("Today");
        window.UpdateLayout();
        Click(window.WorkspaceMaximize);
        if (!window.WorkspaceResize.IsVisible || window.ActualWidth != 420) throw new Exception("Workspace did not restore.");
        Console.WriteLine("Maximize, both headers, saved bounds, monitor work area, tray, tabs and restore passed.");
        await CheckTransitions(window, live, output, Click);
    }
}
