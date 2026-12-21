using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Button = System.Windows.Controls.Button;
using MenuItem = System.Windows.Controls.MenuItem;
using Brushes = System.Windows.Media.Brushes;

namespace Dayframe;

public partial class ActivityView : System.Windows.Controls.UserControl
{
    private AppState _state = null!;
    private Func<bool> _save = null!;
    private ActivityEntry? _original;
    private DateTime _month;
    private string? _category;
    private bool _setting, _fromStats, _confirmDelete;

    public ActivityView() => InitializeComponent();
    internal event Action<DateTime?>? Closed;

    internal void Initialize(AppState state, Func<bool> save)
    {
        _state = state;
        _save = save;
    }

    internal void Open(DateTime day, ActivityEntry? entry, bool stats, TaskTimeRange? range = null, string? name = null)
    {
        _month = ActivityLog.MonthStart(day);
        _category = null;
        _fromStats = false;
        if (stats) RenderReport();
        else Edit(day, entry, range, name);
    }

    private static DateTime Now()
    {
        var now = DateTime.Now;
        return now.Date.AddMinutes(now.Hour * 60 + now.Minute);
    }

    private void Edit(DateTime day, ActivityEntry? entry, TaskTimeRange? range = null, string? name = null)
    {
        _original = entry;
        Editor.Visibility = Visibility.Visible;
        Report.Visibility = Visibility.Collapsed;
        Heading.Text = entry == null ? "Log activity" : "Edit activity";
        SaveEntry.Content = entry == null ? "Log activity" : "Save changes";
        DeleteEntry.Visibility = entry == null ? Visibility.Collapsed : Visibility.Visible;
        ReportButton.Visibility = Visibility.Collapsed;
        Recent.Visibility = _state.Activities.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        ActivityName.Text = entry?.Name ?? name ?? "";
        var end = entry?.End ?? range?.End ?? day.Date.Add(Now().TimeOfDay);
        SetRange(entry?.Start ?? range?.Start ?? end.AddMinutes(-30), end);
        (entry?.Feeling switch { "Good" => Good, "Bad" => Bad, "Neutral" => Neutral, _ => None }).IsChecked = true;
        EditorScroll.ScrollToTop();
        ActivityName.Focus();
        ActivityName.SelectAll();
    }

    private void Name_Click(object sender, RoutedEventArgs e) => ActivityName.Text = (string)((Button)sender).Content;

    private void Recent_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = Recent, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        foreach (var name in _state.Activities.OrderByDescending(x => x.Start).Select(x => x.Name.Trim())
                     .Distinct(StringComparer.OrdinalIgnoreCase).Take(12))
        {
            var item = new MenuItem { Header = new TextBlock { Text = name, MaxWidth = 220, TextTrimming = TextTrimming.CharacterEllipsis } };
            item.Click += (_, _) => ActivityName.Text = name;
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }

    private void SetRange(DateTime start, DateTime end)
    {
        _setting = true;
        FromDate.SelectedDate = start.Date;
        ToDate.SelectedDate = end.Date;
        FromTime.Text = start.ToString("HH:mm", CultureInfo.InvariantCulture);
        ToTime.Text = end.ToString("HH:mm", CultureInfo.InvariantCulture);
        _setting = false;
        PreviewDuration();
    }

    private static DateTime? Read(DatePicker date, System.Windows.Controls.TextBox time) =>
        date.SelectedDate is { } d && MainWindow.TryParseClockTime(time.Text, out var t) ?
            d.Date.Add(t.ToTimeSpan()) : null;

    private void Date_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_setting || !IsInitialized) return;
        if (sender == FromDate && e.RemovedItems.Count > 0 && e.RemovedItems[0] is DateTime old &&
            FromDate.SelectedDate is { } start && ToDate.SelectedDate is { } end && end >= old &&
            end - old <= DateTime.MaxValue - start)
            ToDate.SelectedDate = start + (end - old);
        PreviewDuration();
    }

    private void Time_Changed(object sender, TextChangedEventArgs e)
    {
        if (!_setting && IsInitialized) PreviewDuration();
    }

    private void PreviewDuration()
    {
        _confirmDelete = false;
        DeleteEntry.Content = "Delete…";
        Error.Text = "";
        var span = Read(ToDate, ToTime) - Read(FromDate, FromTime);
        DurationLabel.Text = span > TimeSpan.Zero ? ActivityLog.Duration((long)span.Value.TotalMinutes) : "Check times";
    }

    private void Duration_Click(object sender, RoutedEventArgs e)
    {
        if (Read(ToDate, ToTime) is not { Year: >= 1900 } end) { Error.Text = "Enter an end date and time first."; return; }
        SetRange(end.AddMinutes(-int.Parse((string)((Button)sender).Tag, CultureInfo.InvariantCulture)), end);
    }

    private void ShiftEnd(DateTime end)
    {
        var span = Read(ToDate, ToTime) - Read(FromDate, FromTime);
        SetRange(end - (span > TimeSpan.Zero && span <= end - DateTime.MinValue ? span.Value : TimeSpan.FromMinutes(30)), end);
    }

    private void Now_Click(object sender, RoutedEventArgs e) => ShiftEnd(Now());
    private void Yesterday_Click(object sender, RoutedEventArgs e) =>
        ShiftEnd(DateTime.Today.AddDays(-1).Add((Read(ToDate, ToTime) ?? Now()).TimeOfDay));

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(ActivityName.Text)) { Error.Text = "Enter an activity name."; ActivityName.Focus(); return; }
        if (Read(FromDate, FromTime) is not { } start || Read(ToDate, ToTime) is not { } end)
        { Error.Text = "Enter both dates and times (HH:mm)."; return; }
        if (end <= start) { Error.Text = "End must be later. For overnight logs, change the end date."; return; }
        var feeling = Good.IsChecked == true ? "Good" : Neutral.IsChecked == true ? "Neutral" : Bad.IsChecked == true ? "Bad" : null;
        Commit(new ActivityEntry(_original?.Id ?? Guid.NewGuid().ToString("N"), ActivityName.Text.Trim(), start, end, feeling));
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (!_confirmDelete) { _confirmDelete = true; DeleteEntry.Content = "Confirm delete"; return; }
        Commit(null);
    }

    private void Commit(ActivityEntry? entry)
    {
        if (ActivityLog.Change(_state, _original, entry, _save) is { } error) { Error.Text = error; return; }
        if (_fromStats) RenderReport();
        else Closed?.Invoke(entry?.Start.Date);
    }

    private void Back_Click(object sender, RoutedEventArgs e) => Back();
    internal void Back()
    {
        if (Editor.IsVisible && _fromStats) RenderReport();
        else if (Report.IsVisible && _category != null) { _category = null; RenderReport(); }
        else Closed?.Invoke(null);
    }

    private void Report_Click(object sender, RoutedEventArgs e)
    {
        _fromStats = true;
        Edit(_month == ActivityLog.MonthStart(DateTime.Today) ? DateTime.Today : _month, null, name: _category);
    }

    private void Month_Click(object sender, RoutedEventArgs e)
    {
        _month = sender == MonthTitle ? ActivityLog.MonthStart(DateTime.Today) : _month.AddMonths(sender == Previous ? -1 : 1);
        RenderReport();
    }

    private void RenderReport()
    {
        Editor.Visibility = Visibility.Collapsed;
        Report.Visibility = ReportButton.Visibility = Visibility.Visible;
        Heading.Text = "Activity log";
        Recent.Visibility = Visibility.Collapsed;
        MonthTitle.Content = _month.ToString("MMMM yyyy");
        Previous.IsEnabled = _month > new DateTime(1900, 1, 1);
        Next.IsEnabled = _month < new DateTime(9998, 12, 1);
        Rows.Children.Clear();
        var totals = ActivityLog.Month(_state.Activities, _month);
        var selected = totals.FirstOrDefault(t => string.Equals(t.Name, _category, StringComparison.OrdinalIgnoreCase));
        var minutes = _category == null ? totals.Sum(t => t.Minutes) : selected?.Minutes ?? 0;
        var count = _category == null ? totals.Sum(t => t.Entries.Length) : selected?.Entries.Length ?? 0;
        Total.Text = ActivityLog.Duration(minutes);
        ReportTitle.Text = _category ?? "Time logged";
        ReportTitle.ToolTip = ReportTitle.Text;
        SessionCount.Text = count == 1 ? "1 session" : $"{count} sessions";
        if (count > 0 && _category == null) SessionCount.Text += "  ·  Share of time";
        if (count == 0)
            Rows.Children.Add(new TextBlock { Text = "No entries this month.", Margin = new Thickness(8) });
        else if (_category == null)
        {
            foreach (var t in totals)
                Row(t.Name, t.Entries.Length == 1 ? "1 session" : $"{t.Entries.Length} sessions", t.Minutes,
                    (double)t.Minutes / minutes, () => { _category = t.Name; RenderReport(); });
        }
        else if (selected != null)
        {
            foreach (var item in selected.Entries)
            {
                var range = item.Start.Date == item.End.Date ? $"{item.Start:HH:mm} – {item.End:HH:mm}" :
                    $"{item.Start:HH:mm} – {item.End:dd MMM HH:mm}";
                Row($"{item.Start:ddd, dd MMM}" + (item.Feeling == null ? "" : $"  ·  {item.Feeling}"), range,
                    item.MinutesIn(_month, _month.AddMonths(1)), 0, () => { _fromStats = true; Edit(item.Start, item); });
            }
        }
        ReportScroll.ScrollToTop();
    }

    private void Row(string title, string subtitle, long minutes, double fraction, Action open)
    {
        var duration = ActivityLog.Duration(minutes);
        var grid = new Grid { Margin = new Thickness(1, 0, 2, 6) };
        var hit = new Button { Style = (Style)FindResource("FlatButton"), ToolTip = title + " · " + subtitle };
        AutomationProperties.SetName(hit, $"{title}, {subtitle}, {duration}");
        hit.Click += (_, _) => open();
        grid.Children.Add(hit);
        var content = new StackPanel { Margin = new Thickness(12, 7, 12, 8), IsHitTestVisible = false };
        var line = new DockPanel();
        var amount = new TextBlock { Text = duration + "   ›", FontSize = 14, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(amount, Dock.Right);
        line.Children.Add(amount);
        var text = new StackPanel { Margin = new Thickness(0, 0, 6, 0) };
        text.Children.Add(new TextBlock { Text = title, FontSize = 13, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        text.Children.Add(new TextBlock { Text = subtitle, FontSize = 11.5, Foreground = (Brush)FindResource("SoftCream") });
        line.Children.Add(text);
        content.Children.Add(line);
        if (fraction > 0)
        {
            var bar = new Grid { Height = 4, Margin = new Thickness(0, 5, 0, 0) };
            bar.Children.Add(new Border { CornerRadius = new CornerRadius(2), Background = Brushes.White, Opacity = .65 });
            bar.Children.Add(new Border { CornerRadius = new CornerRadius(2), Background = Brushes.Teal, RenderTransform = new ScaleTransform(fraction, 1) });
            content.Children.Add(bar);
        }
        grid.Children.Add(content);
        Rows.Children.Add(grid);
    }
}
