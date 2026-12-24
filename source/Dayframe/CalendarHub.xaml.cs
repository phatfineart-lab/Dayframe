using Microsoft.Win32;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;

namespace Dayframe;

internal enum GoogleDestination { Calendar, Tasks, Account }

internal static class GoogleBrowser
{
    private const string Calendar = "https://calendar.google.com/calendar/";
    private const string Tasks = "https://calendar.google.com/calendar/u/0/r/tasks";

    // A closed set of URLs. Never pass local entries, cookies or credentials to a browser.
    internal static ProcessStartInfo Request(GoogleDestination destination, string? browser)
    {
        var url = destination switch
        {
            GoogleDestination.Calendar => Calendar,
            GoogleDestination.Tasks => Tasks,
            GoogleDestination.Account => "https://accounts.google.com/AccountChooser?continue=" + Uri.EscapeDataString(Calendar),
            _ => throw new ArgumentOutOfRangeException(nameof(destination))
        };
        if (browser == null) return new ProcessStartInfo(url) { UseShellExecute = true };
        var start = new ProcessStartInfo(browser) { UseShellExecute = false };
        start.ArgumentList.Add(Path.GetFileName(browser).Equals("firefox.exe", StringComparison.OrdinalIgnoreCase) ? "-new-window" : "--new-window");
        start.ArgumentList.Add(url);
        return start;
    }

    internal static string? InstalledBrowser()
    {
        try
        {
            const string choice = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\Shell\Associations\UrlAssociations\https\UserChoice";
            var id = Registry.GetValue(choice, "ProgId", null) as string ?? "";
            var name = id switch
            {
                _ when id.StartsWith("ChromeHTML", StringComparison.OrdinalIgnoreCase) => "chrome.exe",
                _ when id.StartsWith("MSEdgeHTM", StringComparison.OrdinalIgnoreCase) => "msedge.exe",
                _ when id.StartsWith("BraveHTML", StringComparison.OrdinalIgnoreCase) => "brave.exe",
                _ when id.StartsWith("FirefoxURL", StringComparison.OrdinalIgnoreCase) => "firefox.exe",
                _ => null
            };
            if (name == null) return null;
            foreach (var hive in new[] { "HKEY_CURRENT_USER", "HKEY_LOCAL_MACHINE" })
            {
                var key = hive + @"\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\" + name;
                if (Registry.GetValue(key, "", null) is not string raw) continue;
                var path = raw.Trim('"');
                if (Path.IsPathFullyQualified(path) && Path.GetFileName(path).Equals(name, StringComparison.OrdinalIgnoreCase)
                    && File.Exists(path)) return path;
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException) { }
        return null;
    }

    internal static void Launch(GoogleDestination destination)
    {
        var browser = InstalledBrowser();
        try { Process.Start(Request(destination, browser))?.Dispose(); }
        catch (Win32Exception) when (browser != null)
        {
            Process.Start(Request(destination, null))?.Dispose();
        }
    }
}

public partial class CalendarHub : System.Windows.Controls.UserControl
{
    private const string Instructions = "Opens in a new browser window. Use the same Google account on your phone to sync.";
    internal event Action<string>? LocalRequested;
    internal Action<GoogleDestination> Launch { get; set; } = GoogleBrowser.Launch;

    public CalendarHub()
    {
        InitializeComponent();
        Hint.Text = Instructions;
    }

    private void Open(GoogleDestination destination)
    {
        try
        {
            Launch(destination);
            Hint.Text = Instructions;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            Hint.Text = "Could not open your browser. Check the default browser in Windows Settings and try again.";
        }
    }

    private void Events_Click(object sender, RoutedEventArgs e) => Open(GoogleDestination.Calendar);
    private void Tasks_Click(object sender, RoutedEventArgs e) => Open(GoogleDestination.Tasks);
    private void Account_Click(object sender, RoutedEventArgs e) => Open(GoogleDestination.Account);
    private void LocalDates_Click(object sender, RoutedEventArgs e) => LocalRequested?.Invoke("LocalCalendar");
    private void LocalTasks_Click(object sender, RoutedEventArgs e) => LocalRequested?.Invoke("Tasks");
}
