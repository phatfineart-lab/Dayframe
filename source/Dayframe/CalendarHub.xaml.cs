using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Windows;
using System.Windows.Threading;

namespace Dayframe;

public partial class CalendarHub : System.Windows.Controls.UserControl
{
    internal event Action<string>? LocalRequested;
    internal Action LaunchTasks { get; set; } = () => Process.Start(new ProcessStartInfo(
        "https://calendar.google.com/calendar/u/0/r/tasks") { UseShellExecute = true })?.Dispose();
    private GoogleCalendarClient _client = null!;
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromSeconds(30) };
    private CancellationTokenSource? _pending;
    private DateTime? _loaded;
    private DateTime _last;
    private bool _four;
    private string EmptyMessage => _client?.Connected != true ? "Connect Google Calendar to see your events here."
        : _loaded != FirstCell ? "Waiting for Google Calendar…" : "No events on this day.";
    internal bool Busy => _pending != null;

    public CalendarHub()
    {
        InitializeComponent();
        InitMonth();
        Planner.GoogleMode = true;
        Planner.EditRequested += task => { if (Find(task) is { } item) Edit(item); };
        Planner.RangeChanged += (task, range) => { if (Find(task) is { } item) Edit(item, range); };
        Planner.RangeRequested += (start, end) => Edit(null, new() { Start = start, End = end });
        Planner.ViewChanged += date => SelectDate(date);
        _clock.Tick += (_, _) => Tick();
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible) { _clock.Start(); Tick(); }
            else _clock.Stop();
        };
    }

    private CalendarItem? Find(ChecklistTask task) => _items.FirstOrDefault(x => x.Id == task.Id);

    internal void Initialize(GoogleCalendarClient client)
    {
        _client = client;
        ResetData();
    }

    internal void Stop()
    {
        _clock.Stop();
        _pending?.Cancel();
    }

    private void ResetData()
    {
        _original = null;
        TitleBox.Clear();
        Place.Clear();
        Notes.Clear();
        _items = [];
        _loaded = null;
        _last = default;
        _four = false;
        SetMode();
        ConnectedState();
        Display();
    }

    private void ConnectedState()
    {
        Settings.Content = _client.Connected ? "Account" : "Connect";
        Refresh.Visibility = Add.Visibility = _client.Connected ? Visibility.Visible : Visibility.Collapsed;
        Account.IsEnabled = _client.Configured;
        Import.Visibility = _client.Connected ? Visibility.Collapsed : Visibility.Visible;
        Disconnect.Visibility = _client.HasFile ? Visibility.Visible : Visibility.Collapsed;
        Status.Text = _client.Connected ? "" : "Not linked";
        Hint.Text = _client.Connected ? "Connected · Refreshes every 5 minutes while open."
            : _client.Configured ? "Ready. Sign in to load your calendar."
            : "Choose the OAuth Desktop app JSON from Google Cloud, then sign in.";
    }

    private void Display()
    {
        Draw();
        Planner.SetTasks(_items.Select(x => new ChecklistTask
        {
            Id = x.Id, Title = x.Title.Length > 0 ? x.Title : "(No title)",
            Schedule = new() { Start = x.Start, End = x.End, AllDay = x.AllDay }
        }).ToList());
    }

    private void SetMode()
    {
        Planner.Visibility = _four ? Visibility.Visible : Visibility.Collapsed;
        MonthCard.Visibility = AgendaCard.Visibility = _four ? Visibility.Collapsed : Visibility.Visible;
        GridAdd.Visibility = Planner.Visibility;
        Mode.Content = _four ? "Month" : "4 days";
        Mode.IsEnabled = _client.Connected;
        if (_four) Planner.SetCenter(_selected);
    }

    private void Mode_Click(object sender, RoutedEventArgs e) { _four = !_four; SetMode(); }

    private void SelectDate(DateTime day)
    {
        if (day.Year is < 1900 or > 2200) return;
        var old = FirstCell;
        _selected = day.Date;
        if (old != FirstCell && _client.Connected)
        {
            _items = [];
            _loaded = null;
            Display();
            _ = Reload();
        }
        else Draw();
    }

    private void Tick()
    {
        if (_client == null || !Home.IsVisible || Busy) return;
        if (_today != DateTime.Today)
        {
            var follow = _today == _selected;
            _today = DateTime.Today;
            if (follow) SelectDate(_today);
            Draw();
        }
        if (_four) Planner.RefreshClock();
        if (_client.Connected && DateTime.UtcNow - _last >= TimeSpan.FromMinutes(5)) _ = Reload();
    }

    private static string Failure(Exception e) => e switch
    {
        UnauthorizedAccessException => "Sign in again under Account.",
        HttpRequestException { StatusCode: HttpStatusCode.Forbidden } => "Check Calendar API and account access.",
        HttpRequestException { StatusCode: HttpStatusCode.PreconditionFailed or HttpStatusCode.NotFound or HttpStatusCode.Gone or HttpStatusCode.Conflict }
            => "Event changed. Go back and refresh before editing.",
        OperationCanceledException => "Request stopped. Refresh to check.",
        _ => "Could not reach Calendar. Try again."
    };

    private void Lock(bool on)
    {
        Settings.IsEnabled = Refresh.IsEnabled = GridAdd.IsEnabled = Add.IsEnabled = Agenda.IsEnabled = !on;
        Mode.IsEnabled = !on && _client.Connected;
        Form.IsEnabled = !on && (_original?.Editable ?? true);
        Save.IsEnabled = Delete.IsEnabled = Cancel.IsEnabled = !on;
        Import.IsEnabled = Disconnect.IsEnabled = !on;
        Account.IsEnabled = !on && _client.Configured;
        Planner.IsEnabled = !on;
    }

    private async Task Run(Func<CancellationToken, Task> work, Action<Exception> fail)
    {
        if (Busy) return;
        using var stop = new CancellationTokenSource();
        _pending = stop;
        Lock(true);
        try { await work(stop.Token); }
        catch (Exception e) { fail(e); }
        finally { _pending = null; Lock(false); }
    }

    internal async Task Reload()
    {
        if (!_client.Connected || Busy) return;
        var from = FirstCell;
        _last = DateTime.UtcNow;
        Status.Text = "Updating…";
        Refresh.ToolTip = "Refresh calendar";
        Refresh.Content = "…";
        await Run(async token =>
        {
            var list = await _client.List(from.AddDays(-4), from.AddDays(46), token);
            if (FirstCell != from) return;
            _loaded = from;
            _items = list;
            Status.Text = "Synced " + DateTime.Now.ToString("HH:mm", Labels);
            Refresh.Content = "↻";
            Display();
        }, e =>
        {
            Status.Text = "Retry ↻";
            Refresh.Content = "!";
            Refresh.ToolTip = Failure(e);
            if (_loaded == null) ShowMessage(Failure(e));
        });
        if (from != FirstCell && IsVisible) await Reload();
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e) => await Reload();

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        var lastStatus = Status.Text;
        ConnectedState();
        Status.Text = lastStatus;
        Home.Visibility = Visibility.Collapsed;
        Setup.Visibility = Visibility.Visible;
    }

    internal bool Back()
    {
        if (Home.IsVisible) return false;
        if (Busy) { if (Setup.IsVisible) _pending?.Cancel(); return true; }
        Editor.Visibility = Setup.Visibility = Visibility.Collapsed;
        Home.Visibility = Visibility.Visible;
        Tick();
        return true;
    }
    private void Back_Click(object sender, RoutedEventArgs e) => Back();

    private void Import_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "Google Desktop client (*.json)|*.json" };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
        try { _client.Import(dialog.FileName); ConnectedState(); }
        catch { Hint.Text = "Choose a valid Desktop app JSON. Check that Windows can save it."; }
    }

    private async void Account_Click(object sender, RoutedEventArgs e)
    {
        Hint.Text = "Finish sign-in in your browser. Back cancels.";
        var success = false;
        await Run(async token => { await _client.SignIn(token); success = true; },
            e => Hint.Text = e is OperationCanceledException ? "Sign-in cancelled." : "Sign-in failed. Check the client file, test user and consent.");
        if (!success) return;
        ResetData();
        Back();
    }

    private void Forget_Click(object sender, RoutedEventArgs e)
    {
        try { _client.Forget(); ResetData(); Back(); }
        catch { Hint.Text = "Could not remove the connection. Check file permissions."; }
    }

    private void Tasks_Click(object sender, RoutedEventArgs e)
    {
        try { LaunchTasks(); }
        catch { Hint.Text = "Could not open Google Tasks."; }
    }
    private void LocalDates_Click(object sender, RoutedEventArgs e) => LocalRequested?.Invoke("LocalCalendar");
    private void LocalTasks_Click(object sender, RoutedEventArgs e) => LocalRequested?.Invoke("Tasks");
}
