using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Dayframe;

internal static partial class VisualReview
{
    private sealed class CalendarMock : HttpMessageHandler
    {
        internal readonly List<HttpMethod> Methods = [];
        internal string? Challenge;
        internal readonly string Marker = Guid.NewGuid().ToString("N");
        internal bool Conflict;
        internal int Refreshes;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            static HttpResponseMessage Reply(object value) => new(HttpStatusCode.OK)
                { Content = new StringContent(JsonSerializer.Serialize(value)) };
            var uri = request.RequestUri!;
            if (uri.Host == "oauth2.googleapis.com")
            {
                var values = System.Web.HttpUtility.ParseQueryString(await request.Content!.ReadAsStringAsync(token));
                if (values["grant_type"] == "refresh_token")
                {
                    if (values["refresh_token"] != Marker) throw new Exception("Refresh credential");
                    Refreshes++;
                }
                else
                {
                    var hash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.ASCII.GetBytes(values["code_verifier"]!));
                    if (Convert.ToBase64String(hash).TrimEnd('=').Replace('+','-').Replace('/','_') != Challenge)
                        throw new Exception("Missing PKCE");
                }
                return Reply(new { access_token = Marker, refresh_token = Marker, expires_in = 3600 });
            }
            if (uri.Host != "www.googleapis.com" || !uri.AbsolutePath.StartsWith("/calendar/v3/calendars/primary/events") ||
                request.Headers.Authorization?.Parameter != Marker) throw new Exception("Calendar destination");
            Methods.Add(request.Method);
            if (request.Method == HttpMethod.Get)
            {
                if (uri.Query.Contains("pageToken="))
                    return Reply(new { items = new[] { new { id = "two", etag = "\"v1\"", summary = "Design review",
                        start = new { dateTime = DateTime.Today.AddHours(10).ToString("o") },
                        end = new { dateTime = DateTime.Today.AddHours(11).ToString("o") }, organizer = new { self = true } } } });
                return Reply(new { nextPageToken = "next", items = new[] { new { id = "one", etag = "\"v1\"",
                    summary = "Studio day", start = new { date = DateTime.Today.ToString("yyyy-MM-dd") },
                    end = new { date = DateTime.Today.AddDays(1).ToString("yyyy-MM-dd") }, organizer = new { self = true } } } });
            }
            if (request.Method != HttpMethod.Post && request.Headers.IfMatch.Single().Tag != "\"v1\"")
                throw new Exception("Missing conditional request");
            if (Conflict) return new(HttpStatusCode.PreconditionFailed);
            return Reply(new { });
        }
    }

    private static async Task CheckCalendarHub(MainWindow window, AppState live, string output)
    {
        var hub = window.CalendarPage;
        var initial = (window.Width, window.Height, live.SelectedTab, hub.LaunchTasks);
        static void Check(bool ok, string message)
        {
            if (!ok) throw new Exception("Calendar: " + message);
        }
        void Click(ButtonBase button)
        {
            Check(button.IsVisible && button.IsEnabled, "unavailable " + button.Name);
            button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            window.UpdateLayout();
        }
        async Task Wait()
        {
            for (int i = 0; i < 300 && hub.Busy; ++i) await Task.Delay(10);
            Check(!hub.Busy, "Request timeout");
            window.UpdateLayout();
        }
        var dir = Directory.CreateTempSubdirectory("DayframeMock").FullName;
        var mock = new CalendarMock();
        using var http = new HttpClient(mock);
        int launched = 0;
        var client = new GoogleCalendarClient(dir, http, url =>
        {
            var args = System.Web.HttpUtility.ParseQueryString(new Uri(url).Query);
            Check(args["scope"] == GoogleCalendarClient.Scope && args["code_challenge_method"] == "S256", "scope or PKCE");
            mock.Challenge = args["code_challenge"];
            var redirect = new Uri(args["redirect_uri"]!);
            Check(redirect.Host == "127.0.0.1", "callback address");
            _ = Task.Run(async () =>
            {
                using var local = new HttpClient(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false });
                await local.GetStringAsync(redirect + "?state=" + args["state"] + "&code=mock");
            });
            launched++;
        });
        try
        {
            Check(TodayBuilder.ResolveInitialTab(new AppState { SelectedTab = "Tasks" }) == "Tasks", "last local task route");
            Check(TodayBuilder.ResolveInitialTab(new AppState { StartPage = "Tasks" }) == "Tasks", "explicit local startup");
            window.Width = 420;
            window.Height = 440;
            hub.LaunchTasks = () => launched++;
            hub.Initialize(client);
            Click(window.CalendarTab);
            await Shot(window, output, "calendar-start");
            Check(hub.Days.Children.Count == 42 && launched == 0 && mock.Methods.Count == 0, "disconnected startup");
            Check(hub.Scroller.ScrollableHeight <= 1 && window.ActualWidth == 420 && window.ActualHeight == 440, "compact overflow");
            var tabs = Descendants<RadioButton>(window.NavigationRail).Select(b => b.Tag).ToList();
            Check(tabs.Count == 8 && tabs.Count(x => Equals(x, "Calendar")) == 1 && !tabs.Contains("Tasks"), "calendar rail");
            Click(hub.Settings);
            await Shot(window, output, "calendar-setup");
            Click(hub.Return);
            var file = Path.Combine(dir, "mock.json");
            File.WriteAllText(file, JsonSerializer.Serialize(new { installed = new {
                client_id = "mock" + ".apps.googleusercontent.com", client_secret = mock.Marker } }));
            client.Import(file);
            File.Delete(file);
            Click(hub.Settings);
            Click(hub.Account);
            await Wait();
            Check(client.Connected && launched == 1 && hub.Agenda.Children.Count == 2, "sign in and load pages");
            Check(!File.ReadAllText(Directory.GetFiles(dir).Single()).Contains(mock.Marker), "plaintext credential");
            client = new GoogleCalendarClient(dir, http, _ => throw new Exception("Unexpected login"));
            hub.Initialize(client);
            await hub.Reload();
            Check(mock.Refreshes == 1 && launched == 1, "refresh on reopen");
            await Shot(window, output, "calendar-month");
            Check(hub.Scroller.ScrollableHeight <= 1, "two event scroll");
            Click(hub.Next); await Wait();
            Click(hub.Today); await Wait();
            Click(hub.Add);
            hub.TitleBox.Text = "Morning walk";
            await Shot(window, output, "calendar-edit");
            Click(hub.Save); await Wait();
            Check(mock.Methods.Contains(HttpMethod.Post) && hub.Home.IsVisible, "create");
            void EditEvent() => Click(hub.Agenda.Children.OfType<Button>().Last());
            EditEvent();
            hub.TitleBox.Text = "Updated";
            mock.Conflict = true;
            Click(hub.Save); await Wait();
            Check(hub.Editor.IsVisible && hub.Feedback.Text.Contains("changed"), "preserve conflict");
            mock.Conflict = false;
            Click(hub.Cancel);
            EditEvent();
            hub.TitleBox.Text = "Updated";
            Click(hub.Save); await Wait();
            Check(mock.Methods.Count(m => m == HttpMethod.Patch) == 2 && hub.Home.IsVisible, "save edit");
            EditEvent();
            Click(hub.Delete);
            Check(!mock.Methods.Contains(HttpMethod.Delete), "delete needs confirmation");
            Click(hub.Delete); await Wait();
            Check(mock.Methods.Contains(HttpMethod.Delete), "delete");
            Click(hub.Mode);
            await Task.Delay(260);
            hub.Planner.HoursScroll.ScrollToVerticalOffset(hub.Planner.HourHeight * 8.8);
            await Shot(window, output, "calendar-grid");
            Check(hub.Planner.IsVisible && hub.Planner.GoogleMode, "four day mode");
            Click(hub.Mode);
            Click(hub.Settings);
            Click(hub.Disconnect);
            Check(!client.Connected && !client.HasFile && launched == 1 && hub.Agenda.Children.Count == 1, "disconnect");
            Click(hub.LocalDates);
            Check(window.ReminderHost.IsVisible && window.LocalBack.IsVisible && window.CalendarTab.IsChecked == true, "local calendar route");
            Click(window.LocalBack);
            Click(hub.LocalTasks);
            Check(window.DailyPage.IsVisible && live.SelectedTab == "Tasks" && window.LocalBack.IsVisible && !window.WorkspaceBrand.IsVisible, "local tasks route");
            Click(window.CalendarTab);
            Check(hub.IsVisible && launched == 1 && !window.LocalBack.IsVisible && window.WorkspaceBrand.IsVisible, "return to calendar");
            Console.WriteLine("Calendar: isolated OAuth, DPAPI refresh, pagination, CRUD, conflict, month, four days, local routes passed.");
        }
        finally
        {
            hub.LaunchTasks = initial.LaunchTasks;
            window.Width = initial.Width;
            window.Height = initial.Height;
            window.SelectPage(initial.SelectedTab);
            Directory.Delete(dir, true);
        }
    }
}