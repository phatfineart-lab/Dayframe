using Dayframe;
using System;
using System.Reflection;
using System.Windows;
using System.Windows.Controls.Primitives;

internal static class CompactLayoutChecks
{
    public static void Ui(MainWindow window)
    {
        var state = (AppState)typeof(MainWindow).GetField("_state", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;
        var initialTab = state.SelectedTab;
        window.SelectPage("Image");
        var imageWidth = window.Width;
        var imageHeight = window.Height;
        try
        {
            foreach (var size in new[] { (Width: 420.0, Height: 440.0), (Width: 500.0, Height: 570.0), (Width: 680.0, Height: 760.0) })
            {
                window.SelectPage("Image"); window.Width = size.Width; window.Height = size.Height;
                foreach (var page in new[] { "Today", "Music", "Focus", "Reminder", "Calendar", "LocalCalendar", "Daily", "Tasks", "Settings" })
                {
                    window.SelectPage(page);
                    if (size.Width == 420)
                    {
                        window.UpdateLayout();
                        var minimize = (System.Windows.Controls.Button)window.FindName("WorkspaceMinimize");
                        Check(minimize.IsVisible && minimize.ActualWidth >= 32, $"Minimize missing on {page}");
                        minimize.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                        Check(!window.IsVisible, $"Minimize failed on {page}");
                        window.ShowFromAnotherLaunch();
                        Check(window.IsVisible && state.SelectedTab == page, $"Restore lost {page}");
                    }
                    window.UpdateLayout();
                    Check(window.Width == size.Width && window.Height == size.Height, $"Tab switch resized {page}");
                    Check(window.ActualWidth == size.Width && window.ActualHeight == size.Height, $"Rendered size changed on {page}");
                }
                typeof(MainWindow).GetMethod("Resize_DragDelta", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, [window, new DragDeltaEventArgs(18, 24)]);
                window.SelectPage("Image");
                Check(window.Width == size.Width + 18 && window.Height == size.Height + 24, "Daily or Settings resize did not carry over to Image.");
                var saved = new LibraryStore().Load();
                Check(saved.Width + 72 == window.Width && saved.Height == window.Height, "Shared size was not saved.");

            }
        }
        finally
        {
            window.SelectPage("Image"); window.Width = imageWidth; window.Height = imageHeight;
            window.SelectPage(initialTab);
        }
        Console.WriteLine("Compact layout: identical geometry on eight tabs and both local pages, shared resizing and saved size passed at three image sizes.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception("Compact layout: " + message);
    }
}
