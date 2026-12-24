using System.Windows;

namespace Dayframe;

public partial class CalendarHub
{
    private CalendarItem? _original;
    private string _newId = "";
    private bool _confirm;

    private void Add_Click(object sender, RoutedEventArgs e) => Edit(null);

    internal void Edit(CalendarItem? item, TaskTimeRange? range = null)
    {
        if (Busy || !_client.Connected) return;
        _original = item;
        _newId = Guid.NewGuid().ToString("N");
        _confirm = false;
        var start = range?.Start ?? item?.Start ?? _selected.AddHours(9);
        var end = range?.End ?? item?.End ?? start.AddHours(1);
        bool full = range?.AllDay ?? item?.AllDay ?? false;
        var writable = item?.Editable ?? true;
        EditTitle.Text = item == null ? "New event" : writable ? "Edit event" : "Event details";
        TitleBox.Text = item?.Title ?? "";
        StartDate.SelectedDate = start.Date;
        EndDate.SelectedDate = full ? end.Date.AddDays(-1) : end.Date;
        StartTime.Text = full ? "09:00" : start.ToString("HH:mm", Labels);
        EndTime.Text = full ? "10:00" : end.ToString("HH:mm", Labels);
        AllDay.IsChecked = full;
        Place.Text = item?.Location ?? "";
        Notes.Text = item?.Notes ?? "";
        Form.IsEnabled = writable;
        Save.Visibility = writable ? Visibility.Visible : Visibility.Collapsed;
        Delete.Visibility = item != null && writable ? Visibility.Visible : Visibility.Collapsed;
        Delete.Content = "Delete";
        Feedback.Text = !writable ? "Read only · Guest or special event."
            : item?.Recurring == true ? "Changes affect this occurrence only." : "Primary calendar · Local time";
        Home.Visibility = Visibility.Collapsed;
        Editor.Visibility = Visibility.Visible;
        FormScroll.ScrollToTop();
    }

    private void DayChanged(object sender, RoutedEventArgs e)
    {
        StartTime.Visibility = EndTime.Visibility = AllDay.IsChecked == true ? Visibility.Collapsed : Visibility.Visible;
    }

    private static bool Clock(string value, out TimeSpan time) =>
        TimeSpan.TryParseExact(value.Trim(), new[] { @"h\:mm", @"hh\:mm" }, Labels, out time) && time.TotalHours < 24;

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        _confirm = false;
        Delete.Content = "Delete";
        bool full = AllDay.IsChecked == true;
        if (string.IsNullOrWhiteSpace(TitleBox.Text)) { Feedback.Text = "Add an event title."; return; }
        if (StartDate.SelectedDate is not DateTime a || EndDate.SelectedDate is not DateTime b ||
            a.Year is < 1900 or > 2200 || b.Year is < 1900 or > 2200)
        { Feedback.Text = "Check both dates."; return; }
        if (full) b = b.AddDays(1);
        else
        {
            if (!Clock(StartTime.Text, out var s) || !Clock(EndTime.Text, out var t))
            { Feedback.Text = "Use 24-hour time, such as 14:30."; return; }
            a = a.Add(s);
            b = b.Add(t);
            if (TimeZoneInfo.Local.IsInvalidTime(a) || TimeZoneInfo.Local.IsInvalidTime(b))
            { Feedback.Text = "This time is skipped by a clock change."; return; }
        }
        if (b <= a) { Feedback.Text = "End must be after start."; return; }
        var updated = new CalendarItem(TitleBox.Text.Trim(), a, b, full, Place.Text)
            { Id = _original?.Id ?? _newId, Notes = Notes.Text };
        await Apply(updated);
    }

    private async void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (_original == null) return;
        if (!_confirm)
        {
            _confirm = true;
            Feedback.Text = _original.Recurring ? "Delete only this occurrence from Google?" : "Delete this event from Google Calendar?";
            Delete.Content = "Confirm delete";
            return;
        }
        await Apply(null);
    }

    private async Task Apply(CalendarItem? updated)
    {
        var ok = false;
        Feedback.Text = "Saving…";
        await Run(async token => { await _client.Write(_original, updated, token); ok = true; }, e => Feedback.Text = Failure(e));
        if (!ok) return;
        if (updated != null) _selected = updated.Start.Date;
        _items = [];
        _loaded = null;
        Display();
        if (_four) Planner.SetCenter(_selected);
        Editor.Visibility = Visibility.Collapsed;
        Home.Visibility = Visibility.Visible;
        await Reload();
    }
}
