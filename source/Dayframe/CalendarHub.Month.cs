using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Button = System.Windows.Controls.Button;
using Brushes = System.Windows.Media.Brushes;
using HorizontalAlignment = System.Windows.HorizontalAlignment;

namespace Dayframe;

internal sealed record CalendarItem(string Title, DateTime Start, DateTime End, bool AllDay, string? Location = null)
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public string Version { get; init; } = "";
    public string Notes { get; init; } = "";
    public bool Editable { get; init; } = true;
    public bool Recurring { get; init; }
    public bool On(DateTime date) => Start < date.AddDays(1) && (End > date || Start >= date);
    public string When(DateTime date)
    {
        if (AllDay) return "All day";
        var a = Start < date ? "00:00" : Start.ToString("HH:mm");
        var b = End >= date.AddDays(1) ? "24:00" : End.ToString("HH:mm");
        return End > Start ? a + " – " + b : a;
    }
}

public partial class CalendarHub
{
    private static readonly CultureInfo Labels = CultureInfo.InvariantCulture;
    private static readonly SolidColorBrush Blue = new(System.Windows.Media.Color.FromRgb(45, 84, 181));
    private DateTime _selected = DateTime.Today;
    private DateTime _today = DateTime.Today;
    private IReadOnlyList<CalendarItem> _items = [];
    private DateTime FirstCell
    {
        get
        {
            var first = new DateTime(_selected.Year, _selected.Month, 1);
            return first.AddDays(-((int)first.DayOfWeek + 6) % 7);
        }
    }

    private void InitMonth()
    {
        foreach (var day in new[] { "Mo", "Tu", "We", "Th", "Fr", "Sa", "Su" })
            Weekdays.Children.Add(new TextBlock { Text = day, HorizontalAlignment = HorizontalAlignment.Center });
        SizeChanged += (_, _) => Days.Height = Math.Clamp(150 + (ActualHeight - 376) * 0.45, 150, 360);
        Draw();
    }

    private void Draw()
    {
        Month.Text = _selected.ToString("MMMM yyyy", Labels);
        Heading.Text = _selected.ToString("ddd, d MMM", Labels);
        Prev.IsEnabled = _selected.Year > 1900 || _selected.Month > 1;
        Next.IsEnabled = _selected.Year < 2200 || _selected.Month < 12;
        Days.Children.Clear();
        var first = FirstCell;
        for (var i = 0; i < 42; i++)
        {
            var date = first.AddDays(i);
            var count = _items.Count(e => e.On(date));
            var selected = date == _selected;
            var text = new TextBlock
            {
                Text = date.Day.ToString(), FontSize = 12, Margin = new Thickness(0,0,0,4),
                FontWeight = selected || date == _today || count > 0 ? FontWeights.SemiBold : FontWeights.Normal,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            };
            var grid = new Grid();
            grid.Children.Add(text);
            if (count > 0)
                grid.Children.Add(new Border { Background = selected ? Brushes.White : Blue, Width = count > 1 ? 10 : 4,
                    Height = 3, CornerRadius = new CornerRadius(2), VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0,0,0,0) });
            var cell = new Button
            {
                Content = grid, Tag = date, Style = (Style)FindResource("Day"),
                IsEnabled = date.Year is >= 1900 and <= 2200,
                Background = selected ? Blue : Brushes.Transparent,
                BorderBrush = date == _today ? Blue : Brushes.Transparent,
                Foreground = selected ? Brushes.White : (System.Windows.Media.Brush)FindResource(date.Month == _selected.Month ? "Cream" : "Muted")
            };
            var label = date.ToString("D", Labels) + (count == 0 ? "" : $" · {count} event" + (count == 1 ? "" : "s"));
            AutomationProperties.SetName(cell, label);
            cell.ToolTip = label;
            cell.Click += (_, _) => SelectDate(date);
            Days.Children.Add(cell);
        }

        Agenda.Children.Clear();
        Scroller.ScrollToTop();
        foreach (var item in _items.Where(x => x.On(_selected)).OrderByDescending(x => x.AllDay).ThenBy(x => x.Start))
        {
            var row = new DockPanel { Margin = new Thickness(0,0,2,1) };
            row.Children.Add(new Border { Background = Blue, Width = 3, CornerRadius = new CornerRadius(2), Margin = new Thickness(0,2,6,1) });
            row.Children.Add(new TextBlock { Text = item.When(_selected), Width = 89, FontSize = 11.5,
                Foreground = (System.Windows.Media.Brush)FindResource("Muted") });
            var title = new StackPanel();
            title.Children.Add(new TextBlock { Text = string.IsNullOrWhiteSpace(item.Title) ? "(No title)" : item.Title,
                FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
            if (!string.IsNullOrWhiteSpace(item.Location)) title.Children.Add(new TextBlock { Text = item.Location, FontSize = 11, TextWrapping = TextWrapping.Wrap });
            row.Children.Add(title);
            var open = new Button { Foreground = (System.Windows.Media.Brush)FindResource("Cream"), Style = (Style)FindResource("Day"), BorderBrush = Brushes.Transparent, Content = row };
            AutomationProperties.SetName(open, item.Title + " " + item.When(_selected));
            open.Click += (_, _) => Edit(item);
            Agenda.Children.Add(open);
        }
        if (Agenda.Children.Count == 0) ShowMessage(EmptyMessage);
    }

    private void ShowMessage(string message)
    {
        Agenda.Children.Clear();
        Agenda.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, Foreground = (System.Windows.Media.Brush)FindResource("SoftCream") });
    }

    private void Prev_Click(object sender, RoutedEventArgs e) => SelectDate(_selected.AddMonths(-1));
    private void Next_Click(object sender, RoutedEventArgs e) => SelectDate(_selected.AddMonths(1));
    private void Today_Click(object sender, RoutedEventArgs e) => SelectDate(DateTime.Today);
}
