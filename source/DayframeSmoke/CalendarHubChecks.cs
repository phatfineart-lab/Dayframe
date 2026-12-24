using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Dayframe;

internal static partial class VisualReview
{
    private static async Task CheckCalendarHub(MainWindow window, AppState live, string output)
    {
        var hub = window.CalendarPage;
        var initial = (window.Width, window.Height, live.SelectedTab, hub.Launch);
        var requests = new List<GoogleDestination>();
        static void Check(bool ok, string message)
        {
            if (!ok) throw new Exception("Calendar hub: " + message);
        }
        void Click(ButtonBase button)
        {
            Check(button.IsVisible && button.IsEnabled, "unavailable " + button.Name);
            button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            window.UpdateLayout();
        }
        try
        {
            Check(TodayBuilder.ResolveInitialTab(new AppState { SelectedTab = "Tasks" }) == "Tasks", "last local task route");
            Check(TodayBuilder.ResolveInitialTab(new AppState { StartPage = "Tasks" }) == "Tasks", "explicit local startup");
            window.Width = 420;
            window.Height = 440;
            hub.Launch = requests.Add;
            Click(window.CalendarTab);
            await Shot(window, output, "google-calendar");
            Check(hub.IsVisible && window.CalendarTab.IsChecked == true && requests.Count == 0, "automatic browser launch or routing");
            Check(hub.Scroller.ScrollableHeight <= 1 && window.ActualWidth == 420 && window.ActualHeight == 440, "compact hub overflow");
            var tabs = Descendants<RadioButton>(window.NavigationRail).Select(b => b.Tag).ToList();
            Check(tabs.Count == 8 && tabs.Count(x => Equals(x, "Calendar")) == 1 && !tabs.Contains("Tasks"), "calendar rail");
            Click(hub.Events);
            Click(hub.Tasks);
            Click(hub.Account);
            Check(requests.SequenceEqual(new[] { GoogleDestination.Calendar, GoogleDestination.Tasks, GoogleDestination.Account }), "launch targets");
            var browser = GoogleBrowser.InstalledBrowser();
            Console.WriteLine("Calendar browser: " + (System.IO.Path.GetFileName(browser) ?? "Windows default handler"));
            if (browser != null)
                Check(GoogleBrowser.Request(requests[0], browser).ArgumentList.Count == 2, "default browser launch mode");
            var urls = new[]
            {
                "https://calendar.google.com/calendar/",
                "https://calendar.google.com/calendar/u/0/r/tasks",
                "https://accounts.google.com/AccountChooser?continue=https%3A%2F%2Fcalendar.google.com%2Fcalendar%2F"
            };
            for (var i = 0; i < urls.Length; ++i)
            {
                var chrome = GoogleBrowser.Request(requests[i], @"C:\Program Files\Chrome\chrome.exe");
                Check(!chrome.UseShellExecute && chrome.ArgumentList.SequenceEqual(new[] { "--new-window", urls[i] }), "Chrome launches with fixed URL only");
                var firefox = GoogleBrowser.Request(requests[i], @"C:\Firefox\firefox.exe");
                Check(firefox.ArgumentList.SequenceEqual(new[] { "-new-window", urls[i] }), "Firefox launch");
                var fallback = GoogleBrowser.Request(requests[i], null);
                Check(fallback.UseShellExecute && fallback.FileName == urls[i], "default handler");
            }
            hub.Launch = _ => throw new Win32Exception();
            Click(hub.Events);
            Check(hub.Hint.Text.Contains("Could not"), "missing launch error");
            hub.Launch = requests.Add;
            Click(hub.Tasks);
            Check(!hub.Hint.Text.Contains("Could not"), "retry");
            Click(hub.LocalDates);
            await Shot(window, output, "local-calendar");
            Check(window.ReminderHost.IsVisible && window.LocalBack.IsVisible && window.CalendarTab.IsChecked == true, "local calendar route");
            Click(window.LocalBack);
            Click(hub.LocalTasks);
            await Shot(window, output, "local-tasks");
            Check(window.DailyPage.IsVisible && live.SelectedTab == "Tasks" && window.LocalBack.IsVisible && !window.WorkspaceBrand.IsVisible, "local tasks route");
            Click(window.CalendarTab);
            Check(hub.IsVisible && requests.Count == 4 && !window.LocalBack.IsVisible && window.WorkspaceBrand.IsVisible, "return to calendar");
            Console.WriteLine("Calendar passed: 8 tabs, 3 external targets, browser arguments, failure/retry, local routes and no browser on navigation.");
        }
        finally
        {
            hub.Launch = initial.Launch;
            window.Width = initial.Width;
            window.Height = initial.Height;
            window.SelectPage(initial.SelectedTab);
        }
    }
}
