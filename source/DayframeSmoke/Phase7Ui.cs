using Dayframe;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// Phase 7 UI on the isolated desktop with a temporary library: Reminders/Subscriptions switch at
// 420 × 440, Alerts editor, Overview, Upcoming, Mark paid, History, Mark cancelled and empty state.
internal static partial class Phase7Checks
{
    private static T Field<T>(object target, string name) =>
        (T)target.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(target)!;

    private static IEnumerable<T> Descendants<T>(DependencyObject parent) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T found) yield return found;
            foreach (var item in Descendants<T>(child)) yield return item;
        }
    }

    private static string AllText(DependencyObject root) =>
        string.Join("\n", Descendants<TextBlock>(root).Where(t => t.IsVisible).Select(t => string.IsNullOrEmpty(t.Text) ? new System.Windows.Documents.TextRange(t.ContentStart, t.ContentEnd).Text : t.Text));

    private static void Click(ButtonBase button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    private static async Task Capture(Window window, string? folder, string name)
    {
        window.UpdateLayout();
        await Task.Delay(150);
        window.UpdateLayout();
        if (folder == null) return;
        foreach (var element in new[] { "ReminderHost" })
            if (window.FindName(element) is UIElement e) { e.BeginAnimation(UIElement.OpacityProperty, null); e.Opacity = 1; }
        var bitmap = new RenderTargetBitmap(Math.Max(1, (int)Math.Ceiling(window.ActualWidth)), Math.Max(1, (int)Math.Ceiling(window.ActualHeight)), 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(window);
        var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(Path.Combine(folder, name));
        png.Save(stream);
    }

    public static async Task Ui(MainWindow window, LibraryStore store, string? captureDir)
    {
        Check(Path.GetFileName(store.Root).StartsWith("DayframeSmoke-", StringComparison.Ordinal), "Phase 7 UI must run on a temporary library.");
        var live = Field<AppState>(window, "_state");
        var ws = Field<ReminderWorkspace>(window, "_reminderWorkspace");
        var save = typeof(MainWindow).GetMethod("SaveOrThrow", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var backup = live.Reminders.ToList();
        var today = DateTime.Today;
        string Money(decimal v, string c) => SubscriptionLedger.Money(v, c);
        try
        {
            live.Reminders.Clear();
            ReminderItem Sub(string title, decimal? price, string currency, RepeatUnit repeat, int every, int inDays)
            {
                var item = new ReminderItem { Title = title, Kind = ReminderKind.Subscription, Amount = price, Currency = currency, Repeat = repeat, RepeatEvery = every, ScheduleStart = today.AddDays(inDays).AddHours(9), Notify = false };
                AlertPlan.Apply(item, new AlertPreset { Kind = ReminderKind.Subscription });
                return item;
            }
            var studio = Sub("Studio", 300_000m, "VND", RepeatUnit.Monthly, 1, 5);
            studio.FixedCancelAt = today.AddDays(3).AddHours(9);
            var storage = Sub("Storage", 1_200_000m, "VND", RepeatUnit.Yearly, 1, 10);
            var tools = Sub("Tools", 900_000m, "VND", RepeatUnit.Monthly, 3, 62);
            var audio = Sub("Audio", 10m, "USD", RepeatUnit.Monthly, 1, 7);
            var card = new ReminderItem { Title = "Thẻ tín dụng · kỳ tháng 12", Kind = ReminderKind.CreditCard, Amount = 2_500_000m, ScheduleStart = today.AddDays(-1).AddHours(9), Repeat = RepeatUnit.Monthly, Notify = false };
            live.Reminders.AddRange([card, studio, audio, storage, tools]);
            save.Invoke(window, null);

            window.Width = 420; window.Height = 440;
            window.SelectPage("Reminder");
            ws.Refresh();
            window.UpdateLayout();
            var pageSwitch = (Border)ws.FindName("PageSwitch");
            Check(pageSwitch.IsVisible && ((RadioButton)ws.FindName("RemindersSwitch")).IsChecked == true && !((TextBlock)ws.FindName("PageTitle")).IsVisible,
                "Reminder tab did not show the Reminders / Subscriptions switch.");
            Check(AllText((Panel)ws.FindName("ReminderCards")).Contains("Next alert") || AllText((Panel)ws.FindName("ReminderCards")).Contains("Cancel by"),
                "Reminder cards did not show the next alert or attention state.");
            await Capture(window, captureDir, "phase7-reminders.png");

            // Switching keeps the window size and the nine rail tabs; the choice persists.
            ((RadioButton)ws.FindName("SubscriptionsSwitch")).IsChecked = true;
            window.UpdateLayout();
            Check(window.Width == 420 && window.Height == 440, "Switching to Subscriptions changed the window size.");
            Check(live.ReminderPage == "Subscriptions" && store.Load().ReminderPage == "Subscriptions", "Subscriptions page choice was not saved.");
            Check(Descendants<RadioButton>((Border)window.FindName("NavigationRail")).Count() == 9, "Rail tab count changed.");
            var content = (StackPanel)ws.FindName("SubscriptionContent");
            var scroller = (ScrollViewer)ws.FindName("SubscriptionScroller");
            var text = AllText(content);
            Check(text.Contains(Money(700_000m, "VND")) && text.Contains(Money(8_400_000m, "VND")) && text.Contains(Money(1_500_000m, "VND") + " VND"),
                $"Overview VND figures missing:\n{text}");
            Check(text.Contains("10/mo") && text.Contains("120/yr") && text.Contains("Due in the next 30 days"), $"Overview USD line or 30-day line missing:\n{text}");
            Check(text.Contains("Cancel by") && text.Contains("Studio") && text.Contains("Audio"), "Renewal list missing at 420 × 440.");
            Check(scroller.ScrollableHeight <= 1, $"Overview overflowed at 420 × 440 ({scroller.ScrollableHeight}).");
            await Capture(window, captureDir, "phase7-subscriptions-overview.png");

            window.Height = 660; window.UpdateLayout(); ws.Refresh(); window.UpdateLayout();
            Check(AllText(content).Contains("Top 3 + Other"), "Tall Overview did not show the cost bars.");
            await Capture(window, captureDir, "phase7-subscriptions-overview-tall.png");
            window.Height = 440; window.UpdateLayout(); ws.Refresh();

            // Upcoming: Renew / Cancel by rows with Edit and Mark paid; no payment action on a cancellation deadline.
            Click((Button)ws.FindName("UpcomingTab"));
            window.UpdateLayout();
            var buttons = Descendants<Button>(content).ToList();
            Check(buttons.Count(b => AutomationProperties.GetName(b).StartsWith("Mark paid · ", StringComparison.Ordinal)) == 3, "Upcoming should offer Mark paid on the three renewals only.");
            Check(AllText(content).Contains("Cancel by") && buttons.Count(b => AutomationProperties.GetName(b).StartsWith("Edit ", StringComparison.Ordinal)) == 4, "Upcoming rows lack Cancel by or Edit.");
            await Capture(window, captureDir, "phase7-subscriptions-upcoming.png");

            // Mark paid Storage early: anchor kept, price unchanged, 30-day VND drops to Studio only.
            Click(buttons.Single(b => AutomationProperties.GetName(b) == "Mark paid · Storage"));
            window.UpdateLayout();
            Check(ws.SubscriptionDialogOpen, "Mark paid confirmation did not open.");
            await Capture(window, captureDir, "phase7-subscriptions-mark-paid.png");
            var dialog = (Border)ws.FindName("SubscriptionDialog");
            Click(Descendants<Button>(dialog).Single(b => Equals(b.Content, "Mark paid")));
            window.UpdateLayout();
            var savedStorage = store.Load().Reminders.Single(r => r.Title == "Storage");
            Check(!ws.SubscriptionDialogOpen && savedStorage.History.Single().Amount == 1_200_000m && savedStorage.DueAt == today.AddDays(10).AddHours(9).AddYears(1) && savedStorage.Amount == 1_200_000m,
                "Mark paid did not persist a confirmed payment on the original anchor.");
            var afterPay = SubscriptionLedger.Build(live.Reminders, DateTime.Now).Totals.Single(t => t.Currency == "VND");
            Check(afterPay.DueSoon == 300_000m && afterPay.Monthly == 700_000m, "Mark paid changed the running cost or left Storage due.");

            Click((Button)ws.FindName("HistoryTab"));
            window.UpdateLayout();
            Check(AllText(content).Contains(Money(1_200_000m, "VND") + " VND") && AllText(content).Contains("Storage"), "History did not list the payment.");
            await Capture(window, captureDir, "phase7-subscriptions-history.png");

            // Mark cancelled from the cancel-by date: leaves totals, history kept, never automatic.
            Check(live.Reminders.Single(r => r.Title == "Studio").BillingStatus == null, "Cancel by changed billing on its own.");
            Click((Button)ws.FindName("OverviewTab"));
            ws.OpenMarkCancelled(live.Reminders.Single(r => r.Title == "Studio"));
            window.UpdateLayout();
            await Capture(window, captureDir, "phase7-subscriptions-cancel.png");
            Click(Descendants<Button>(dialog).Single(b => Equals(b.Content, "Mark cancelled")));
            var savedStudio = store.Load().Reminders.Single(r => r.Title == "Studio");
            Check(savedStudio.BillingStatus == BillingStatus.Cancelled && savedStudio.BillingStatusFrom == today.AddDays(3), "Mark cancelled was not saved from the cancel-by date.");
            window.UpdateLayout();
            Check(AllText(content).Contains(Money(400_000m, "VND")), "Overview still counts the cancelled plan.");

            // Backup and restore keep billing, history and alert checkpoints.
            var zip = Path.Combine(store.Root, "phase7-backup.zip");
            window.ExportBackup(zip);
            var removed = live.Reminders.Single(r => r.Title == "Storage");
            live.Reminders.Remove(removed);
            window.RestoreBackup(zip);
            File.Delete(zip);
            var restored = live.Reminders.Single(r => r.Title == "Storage");
            Check(restored.History.Count == 1 && restored.AlertDays is [7, 3, 1] && live.Reminders.Single(r => r.Title == "Studio").BillingStatus == BillingStatus.Cancelled,
                "Backup restore lost subscription history, billing or alert settings.");

            // Alerts editor: collapsed summary, chips, preview of the next three moments.
            var editor = new ReminderEditorWindow(null, ReminderKind.Subscription, today.AddDays(20), presets: live.AlertPresets, savePreset: _ => true) { Owner = window, ShowActivated = false };
            editor.Show();
            Check(AllText(editor).Contains("7d · 3d · 1d · Due"), "Collapsed Alerts summary missing.");
            editor.SetAlertsOpen(true);
            editor.UpdateLayout();
            var form = Descendants<ScrollViewer>(editor).First();
            Field<WrapPanel>(editor, "_chips").BringIntoView();
            editor.UpdateLayout();
            form.ScrollToVerticalOffset(form.VerticalOffset + 120);
            Check(Field<StackPanel>(editor, "_preview").Children.Count == 5, "Preview did not list three alerts and the due moment.");
            await Capture(editor, captureDir, "phase7-editor-alerts.png");
            Field<TextBox>(editor, "_addDay").Text = "14";
            Click(Descendants<Button>(editor).Single(b => Equals(b.Content, "+ Add day")));
            Check(Field<List<int>>(editor, "_days").SequenceEqual([14, 7, 3, 1]), "Adding an alert day failed.");
            Field<TextBox>(editor, "_addDay").Text = "7";
            Click(Descendants<Button>(editor).Single(b => Equals(b.Content, "+ Add day")));
            Check(Field<List<int>>(editor, "_days").Count == 4 && Field<TextBlock>(editor, "_error").Text.Contains("already"), "Duplicate alert day was accepted.");
            editor.Close();

            // A Phase 6 reminder opens in Classic and switches only when asked.
            var classic = new ReminderItem { Title = "Legacy bill", Kind = ReminderKind.Bill, ScheduleStart = today.AddDays(9).AddHours(9), LeadDays = 3 };
            var classicEditor = new ReminderEditorWindow(classic, classic.Kind, today) { Owner = window, ShowActivated = false };
            classicEditor.Show();
            Check(Field<StackPanel>(classicEditor, "_classicPanel").Visibility == Visibility.Visible && AllText(classicEditor).Contains("Classic"), "Existing reminder did not stay Classic.");
            Click(Field<Button>(classicEditor, "_useSmart"));
            Check(Field<StackPanel>(classicEditor, "_smartPanel").Visibility == Visibility.Visible, "Switching to smart alerts failed.");
            classicEditor.Close();

            // Empty state.
            live.Reminders.RemoveAll(r => r.Kind == ReminderKind.Subscription);
            ws.Refresh(); window.UpdateLayout();
            Check(AllText(content).Contains("No subscriptions yet"), "Empty subscriptions state missing.");
            await Capture(window, captureDir, "phase7-subscriptions-empty.png");
        }
        finally
        {
            if (ws.SubscriptionDialogOpen) ws.CloseSubscriptionDialog();
            live.Reminders.Clear();
            live.Reminders.AddRange(backup);
            live.ReminderPage = null;
            window.Width = 420; window.Height = 440;
            save.Invoke(window, null);
            window.SelectPage("Today");
        }
        Console.WriteLine("Phase 7 UI: Reminders/Subscriptions switch at 420 × 440, Overview, Upcoming, Mark paid, History, cancel, backup, Alerts editor, Classic switch and empty state passed.");
    }
}
