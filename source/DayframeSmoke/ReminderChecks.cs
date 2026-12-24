using Dayframe;
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

internal static class ReminderChecks
{
    public static bool NotificationShown { get; private set; }
    private static void Check(bool value, string message) { if (!value) throw new Exception(message); }
    private static T Field<T>(object target, string name) => (T)target.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(target)!;

    public static void Logic(LibraryStore store)
    {
        var jan = new DateTime(2026, 1, 31, 9, 0, 0);
        var subscription = new ReminderItem { Kind = ReminderKind.Subscription, LeadDays = 3 };
        var renewal = new CalendarReminder(subscription, jan, "Renewal");
        var stages = new[] { RenewalStage.Scheduled, RenewalStage.Reminder, RenewalStage.Approaching, RenewalStage.Imminent, RenewalStage.Due, RenewalStage.Overdue };
        for (var i = 0; i < stages.Length; i++)
            Check(ReminderSchedule.CalendarRenewalStage(renewal, jan.AddDays(i - 4)) == stages[i], "Calendar renewal stage mismatch.");
        Check(ReminderSchedule.CalendarRenewalStage(renewal with { IsCompleted = true }, jan.AddDays(1)) == RenewalStage.None &&
            ReminderSchedule.CalendarRenewalStage(renewal with { IsCancellation = true }, jan) == RenewalStage.None, "Non-renewal calendar entry marked as unpaid.");
        var item = new ReminderItem { Title = "Subscription", ScheduleStart = jan, Repeat = RepeatUnit.Monthly, Amount = 250000, CancelBeforeDays = 3, LeadDays = 2 };
        ReminderSchedule.Complete(item, jan);
        Check(item.DueAt == new DateTime(2026, 2, 28, 9, 0, 0), "Month-end did not clamp to February.");
        ReminderSchedule.Complete(item, jan.AddMonths(1));
        Check(item.DueAt == new DateTime(2026, 3, 31, 9, 0, 0), "Monthly recurrence drifted from its anchor.");
        var overdue = new ReminderItem { ScheduleStart = jan, Repeat = RepeatUnit.Monthly };
        ReminderSchedule.Complete(overdue, jan.AddMonths(4));
        Check(overdue.DueAt.Month == 2, "Completing a late bill silently skipped unpaid months.");
        var birthday = new ReminderItem { ScheduleStart = new DateTime(2024, 2, 29, 9, 0, 0), Repeat = RepeatUnit.Yearly };
        Check(ReminderSchedule.Occurrence(birthday, 1).Day == 28 && ReminderSchedule.Occurrence(birthday, 4).Day == 29, "Leap-year birthday drift.");
        var quarterly = new ReminderItem { ScheduleStart = jan, Repeat = RepeatUnit.Monthly, RepeatEvery = 3 };
        Check(ReminderSchedule.Occurrence(quarterly, 1) == new DateTime(2026, 4, 30, 9, 0, 0), "Quarterly schedule failed.");
        var cancelAlert = new DateTime(2026, 3, 26, 9, 0, 0);
        Check(ReminderSchedule.NeedsAttention(item, cancelAlert), "Cancellation lead alert missing.");
        var first = ReminderSchedule.TakeNotifications(new[] { item }, cancelAlert);
        Check(first.Count == 1 && ReminderSchedule.TakeNotifications(new[] { item }, cancelAlert).Count == 0, "Notifications repeated in one day.");
        var copy = JsonSerializer.Deserialize<ReminderItem>(JsonSerializer.Serialize(item))!;
        Check(ReminderSchedule.TakeNotifications(new[] { copy }, cancelAlert).Count == 0, "Notification repeated after restart.");
        copy.SnoozeUntil = cancelAlert.AddHours(1);
        Check(!ReminderSchedule.NeedsAttention(copy, cancelAlert) && ReminderSchedule.TakeNotifications(new[] { copy }, cancelAlert.AddHours(1)).Count == 1, "Snooze did not expire correctly.");
        Check(ReminderSchedule.TakeNotifications(new[] { copy }, cancelAlert.AddDays(1)).Count == 1, "Daily catch-up alert missing.");
        copy.Enabled = false; Check(!ReminderSchedule.NeedsAttention(copy, cancelAlert.AddDays(1)), "Paused item alerted.");
        var oneTime = new ReminderItem { ScheduleStart = jan }; ReminderSchedule.Complete(oneTime, jan);
        Check(oneTime.Completed && !ReminderSchedule.NeedsAttention(oneTime, jan.AddDays(1)), "Completed one-time item alerted.");
        var oil = new ReminderItem { Kind = ReminderKind.OilChange, ScheduleStart = jan.AddYears(1), CurrentKm = 15000, NextServiceKm = 15000 };
        Check(ReminderSchedule.NeedsAttention(oil, jan), "Mileage alert did not fire before date.");
        oil.CurrentKm = 14999; Check(!ReminderSchedule.NeedsAttention(oil, jan), "Mileage alert fired too early.");
        var calendar = ReminderSchedule.InRange(item, new DateTime(2026, 3, 1), new DateTime(2026, 4, 1)).ToList();
        Check(calendar.Count == 2 && calendar.Any(e => e.IsCancellation && e.At.Day == 28) && calendar.Any(e => !e.IsCancellation && e.At.Day == 31), "Calendar omitted a cancellation or due date.");
        var earlyCancel = new ReminderItem { ScheduleStart = new DateTime(2026, 4, 2, 9, 0, 0), CancelBeforeDays = 5 };
        Check(ReminderSchedule.InRange(earlyCancel, new DateTime(2026, 3, 1), new DateTime(2026, 4, 1)).Single().IsCancellation, "Cross-month cancel deadline missing.");
        var legacy = JsonSerializer.Deserialize<AppState>("{\"Slides\":[]}")!;
        Check(legacy.Reminders.Count == 0, "Legacy library did not receive safe defaults.");
        var state = store.Load(); state.Reminders.Add(item); store.Save(state);
        Check(store.Load().Reminders.Single().History.Count == 2, "Reminder history did not persist.");
        var zip = Path.Combine(store.Root, "reminders-backup.zip"); store.ExportBackup(state, zip);
        Check(store.ImportBackup(zip).Reminders.Single().Amount == 250000, "Reminder backup omitted financial fields.");
        state.Reminders.Clear(); store.Save(state);
        Console.WriteLine("Reminder logic: recurrence, leap years, cancellation, mileage, snooze, restart deduplication, backlog, history, legacy data and backup passed.");
    }

    public static void Ui(MainWindow window, string directory)
    {
        Directory.CreateDirectory(directory);
        var state = Field<AppState>(window, "_state");
        var workspace = Field<ReminderWorkspace>(window, "_reminderWorkspace");
        var originalWidth = window.Width;
        var originalHeight = window.Height;
        state.Reminders.AddRange(new[] {
            new ReminderItem { Title = "Creative tools", Kind = ReminderKind.Subscription, ScheduleStart = DateTime.Today.AddDays(5).AddHours(9), Repeat = RepeatUnit.Monthly, Amount = 290000, CancelBeforeDays = 2, Notify = false },
            new ReminderItem { Title = "Credit card payment", Kind = ReminderKind.CreditCard, ScheduleStart = DateTime.Today.AddDays(-1).AddHours(9), Repeat = RepeatUnit.Monthly, Amount = 1500000, Notify = false },
            new ReminderItem { Title = "Oil change · city bike", Kind = ReminderKind.OilChange, ScheduleStart = DateTime.Today.AddMonths(2).AddHours(9), CurrentKm = 12450, NextServiceKm = 15000, TrackingDate = DateTime.Today.AddMonths(-4), Notify = false },
            new ReminderItem { Title = "Family birthday", Kind = ReminderKind.Birthday, ScheduleStart = DateTime.Today.AddDays(8).AddHours(9), Repeat = RepeatUnit.Yearly, Notify = false }
        });
        workspace.Refresh();
        window.SelectPage("Reminder");
        Check(window.Width == originalWidth && window.Height == originalHeight, "Tab switch exceeded the workspace size limit.");
        Check(((ContentControl)window.FindName("ReminderHost")).Visibility == Visibility.Visible, "Reminder tab is not visible.");
        Capture(window, Path.Combine(directory, "reminder.png"));
        window.Width = window.MinWidth;
        Capture(window, Path.Combine(directory, "reminder-compact.png"));
        CheckTileActions(window, workspace, state);
        window.SelectPage("LocalCalendar");
        var late = new ReminderItem { Kind = ReminderKind.Subscription, Title = "Overdue pulse test", ScheduleStart = DateTime.Today.AddDays(-1), Notify = false };
        state.Reminders.Add(late);
        var monthField = typeof(ReminderWorkspace).GetField("_month", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var shownMonth = monthField.GetValue(workspace);
        monthField.SetValue(workspace, new DateTime(late.DueAt.Year, late.DueAt.Month, 1));
        workspace.Refresh();
        var days = (System.Windows.Controls.Primitives.UniformGrid)workspace.FindName("CalendarDays");
        var lateButton = days.Children.OfType<Button>().Single(b => b.ToolTip.ToString()!.Contains(late.Title));
        Check(lateButton.Background is SolidColorBrush red && red.HasAnimatedProperties == SystemParameters.ClientAreaAnimation &&
            lateButton.ToolTip.ToString()!.Contains("Renewal overdue"), "Overdue cell warning missing.");
        state.Reminders.Remove(late);
        monthField.SetValue(workspace, shownMonth);
        workspace.Refresh();
        Check(((System.Windows.Controls.Primitives.UniformGrid)workspace.FindName("CalendarDays")).Children.Count == 42, "Calendar grid incomplete.");
        Capture(window, Path.Combine(directory, "calendar.png"));
        window.SelectPage("Focus"); Capture(window, Path.Combine(directory, "focus.png"));
        window.Width = originalWidth;

        var editor = new ReminderEditorWindow(null, ReminderKind.Subscription, DateTime.Today.AddDays(10)) { Owner = window };
        editor.Dispatcher.BeginInvoke(() =>
        {
            Field<TextBox>(editor, "_title").Text = "Subscription test";
            Field<TextBox>(editor, "_amount").Text = "450000";
            Field<TextBox>(editor, "_time").Text = "bad";
            typeof(ReminderEditorWindow).GetMethod("Save", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(editor, null);
            Check(Field<TextBlock>(editor, "_error").Text.Length > 0, "Invalid time did not show validation.");
            Capture(editor, Path.Combine(directory, "editor-validation.png"));
            Field<TextBox>(editor, "_time").Text = "09:30";
            Field<TextBlock>(editor, "_error").Text = "";
            Field<DatePicker>(editor, "_cancel").SelectedDate = DateTime.Today.AddMonths(3);
            Capture(editor, Path.Combine(directory, "editor.png"));
            typeof(ReminderEditorWindow).GetMethod("Save", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(editor, null);
        }, DispatcherPriority.ApplicationIdle);
        Check(editor.ShowDialog() == true && editor.Result.FixedCancelAt?.Date == DateTime.Today.AddMonths(3) && editor.Result.CancelBeforeDays == null && editor.Result.Amount == 450000, "Form did not accept a fixed cancellation after the next monthly renewal.");
        var trial = editor.Result.Copy();
        ReminderSchedule.Complete(trial, trial.DueAt);
        var deadline = editor.Result.FixedCancelAt!.Value;
        Check(trial.CancelAt == deadline && ReminderSchedule.InRange(trial, deadline.AddMonths(-2), deadline.AddMonths(2)).Count(e => e.IsCancellation) == 1, "Fixed cancellation moved or repeated across renewals.");
        state.Reminders.Add(editor.Result);
        var saved = editor.Result;
        saved.OccurrenceIndex = 1;
        var edit = new ReminderEditorWindow(saved, saved.Kind, DateTime.Today) { Owner = window };
        edit.Dispatcher.BeginInvoke(() =>
        {
            Field<TextBox>(edit, "_title").Text = "Renamed subscription";
            typeof(ReminderEditorWindow).GetMethod("Save", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(edit, null);
        }, DispatcherPriority.ApplicationIdle);
        Check(edit.ShowDialog() == true && edit.Result.ScheduleStart == saved.ScheduleStart && edit.Result.OccurrenceIndex == 1, "Title edit reset the recurrence anchor.");
        var serviceItem = state.Reminders.Single(i => i.Kind == ReminderKind.OilChange);
        var service = new ReminderEditorWindow(serviceItem, serviceItem.Kind, DateTime.Today, true) { Owner = window };
        service.Dispatcher.BeginInvoke(() =>
        {
            Field<TextBox>(service, "_currentKm").Text = "15010";
            Field<TextBox>(service, "_nextKm").Text = "18010";
            Field<TextBox>(service, "_amount").Text = "120000";
            Capture(service, Path.Combine(directory, "oil-editor.png"));
            typeof(ReminderEditorWindow).GetMethod("Save", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(service, null);
        }, DispatcherPriority.ApplicationIdle);
        Check(service.ShowDialog() == true && service.Result.History.Single().OdometerKm == 15010 && service.Result.NextServiceKm == 18010 && service.Result.TrackingDate == DateTime.Today, "Oil service log did not advance safely.");
        workspace.Refresh();
        window.SelectPage("Image");
        typeof(MainWindow).GetMethod("TickReminders", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(window, null);
        Check(((Button)window.FindName("ReminderSignal")).Visibility == Visibility.Visible, "Due reminder light missing on Image.");
        Capture(window, Path.Combine(directory, "image-alert.png"));
        Check(window.Height == originalHeight, "Returning to Image lost the photo height.");
        window.SelectPage("Focus");
        var tray = Field<object>(window, "_tray");
        tray.GetType().GetEvent("BalloonTipShown")!.AddEventHandler(tray, new EventHandler((_, _) => NotificationShown = true));
        var probe = new ReminderItem { Title = "Dayframe test reminder", ScheduleStart = DateTime.Now.AddMinutes(-1), Notify = true };
        state.Reminders.Add(probe);
        window.Hide();
        typeof(MainWindow).GetMethod("TickReminders", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(window, null);
        Check(!string.IsNullOrEmpty(probe.LastNotificationKey) && new LibraryStore().Load().Reminders.Single(i => i.Id == probe.Id).LastNotificationKey == probe.LastNotificationKey, "Tray reminder did not persist its notification checkpoint.");
        window.Show();
        state.Reminders.Remove(probe);
        Console.WriteLine("Reminder UI: tab routing, compact layout, calendar, validation, create/edit, oil log and image alert passed.");
    }

    private static void CheckTileActions(MainWindow window, ReminderWorkspace workspace, AppState state)
    {
        var cards = (StackPanel)workspace.FindName("ReminderCards");
        window.UpdateLayout();
        var tiles = (System.Windows.Controls.Primitives.UniformGrid)cards.Children[0];
        var viewport = (ScrollViewer)workspace.FindName("ReminderScroller");
        Check(tiles.Columns == 2 && tiles.Children.Count >= 4 && tiles.Children.Cast<Border>().Take(4).All(tile =>
            tile.ActualHeight > 0 && tile.TranslatePoint(new System.Windows.Point(0, tile.ActualHeight), viewport).Y <= viewport.ActualHeight + 1),
            "Four reminder cards must fit without scrolling.");
        var probe = new ReminderItem { Title = "Tile save check", Kind = ReminderKind.CreditCard, ScheduleStart = DateTime.Today.AddDays(-1).AddHours(9), Notify = false };
        state.Reminders.Add(probe); workspace.Refresh();
        var store = new LibraryStore();
        ContextMenu Menu() => (ContextMenu)typeof(ReminderWorkspace).GetMethod("CreateActionsMenu", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(workspace, [state.Reminders.Single(i => i.Id == probe.Id)])!;
        void Choose(string title) => Menu().Items.OfType<MenuItem>().Single(i => (string)i.Header == title).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        ReminderItem Saved() => store.Load().Reminders.Single(i => i.Id == probe.Id);
        try
        {
            tiles = (System.Windows.Controls.Primitives.UniformGrid)cards.Children[0];
            var quickPay = tiles.Children.Cast<Border>().SelectMany(b => ((Grid)b.Child).Children.OfType<Button>())
                .Single(b => Equals(b.Content, "Mark paid") && System.Windows.Automation.AutomationProperties.GetName(b).Contains(probe.Title));
            quickPay.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(Saved().Completed && Saved().History.Count == 1, "Quick payment was not saved immediately.");
            Choose("Reopen"); Check(!Saved().Completed, "Reopen was not saved immediately.");
            Choose("Pause reminders"); Check(!Saved().Enabled, "Pause was not saved immediately.");
            Choose("Resume reminders"); Check(Saved().Enabled, "Resume was not saved immediately.");
            var snooze = Menu().Items.OfType<MenuItem>().Single(i => (string)i.Header == "Snooze");
            snooze.Items.OfType<MenuItem>().Single(i => (string)i.Header == "Tomorrow at 09:00").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Check(Saved().SnoozeUntil == DateTime.Today.AddDays(1).AddHours(9), "Snooze was not saved immediately.");
            Choose("Clear snooze"); Check(Saved().SnoozeUntil == null, "Clear snooze was not saved immediately.");
            Check(Menu().Items.OfType<MenuItem>().Any(i => (string)i.Header == "Delete…"), "Delete action missing.");
            window.UpdateLayout();
            tiles = (System.Windows.Controls.Primitives.UniformGrid)cards.Children[0];
            var tileBody = tiles.Children.Cast<Border>().Select(b => (Button)((Grid)b.Child).Children[0]).Single(b => System.Windows.Automation.AutomationProperties.GetName(b).Contains(probe.Title));
            window.Dispatcher.BeginInvoke(() =>
            {
                var editor = window.OwnedWindows.OfType<ReminderEditorWindow>().Single();
                Field<TextBox>(editor, "_title").Text = "Tile edit saved";
                typeof(ReminderEditorWindow).GetMethod("Save", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(editor, null);
            }, DispatcherPriority.ApplicationIdle);
            tileBody.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(Saved().Title == "Tile edit saved", "Clicking a tile did not open and persist its editor.");
        }
        finally
        {
            state.Reminders.RemoveAll(i => i.Id == probe.Id); workspace.Refresh();
            typeof(MainWindow).GetMethod("SaveOrThrow", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, null);
        }
        Console.WriteLine("Reminder tiles: two-column layout, click-to-edit and immediate persistence for completion, reopen, pause/resume and snooze passed.");
    }

    private static void Capture(Window window, string path)
    {
        window.UpdateLayout();
        // Capture final visual state, independent of the short tab transition animation.
        foreach (var name in new[] { "Root", "SidePanel", "ReminderHost" })
            if (window.FindName(name) is UIElement element) { element.BeginAnimation(UIElement.OpacityProperty, null); element.Opacity = 1; }
        var bitmap = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(window); var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path); png.Save(stream);
    }
}
