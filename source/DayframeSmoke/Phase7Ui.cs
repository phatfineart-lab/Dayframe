using Dayframe;
using System;
using System.Collections.Generic;
using System.Globalization;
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

    /// <summary>True when a single-run text block shows less than its text: wider than the slot its parent gave it
    /// on one line (trimmed or clipped), or taller than that slot when wrapped.</summary>
    private static bool Clipped(TextBlock text)
    {
        if (!text.IsVisible || string.IsNullOrEmpty(text.Text) || text.Inlines.Count > 1) return false;
        // ActualWidth can report the full text while the layout clip hides the end, so compare with the slot.
        var slot = LayoutInformation.GetLayoutSlot(text);
        var width = slot.Width - text.Margin.Left - text.Margin.Right;
        var height = slot.Height - text.Margin.Top - text.Margin.Bottom;
        var probe = new TextBlock { Text = text.Text, FontSize = text.FontSize, FontWeight = text.FontWeight, FontFamily = text.FontFamily, FontStyle = text.FontStyle, TextWrapping = text.TextWrapping };
        if (text.TextWrapping == TextWrapping.NoWrap)
        {
            probe.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            return probe.DesiredSize.Width > width + 0.5;
        }
        probe.Measure(new Size(Math.Max(0, width), double.PositiveInfinity));
        return probe.DesiredSize.Height > height + 0.5;
    }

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
            Check(Descendants<RadioButton>((Border)window.FindName("NavigationRail")).Count() == 8, "Rail tab count changed.");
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
            var confirmPayment = Descendants<Button>(dialog).Single(b => Equals(b.Content, "Mark paid"));
            var paymentAmount = Descendants<TextBox>(dialog).Single(b => AutomationProperties.GetName(b) == "Amount paid");
            var originalAmount = paymentAmount.Text;
            paymentAmount.Text = decimal.MaxValue.ToString(CultureInfo.CurrentCulture);
            Click(confirmPayment);
            Check(ws.SubscriptionDialogOpen && AllText(dialog).Contains("Amount too large"), "Accepted an unsafe payment amount.");
            paymentAmount.Text = originalAmount;
            var locked = Path.Combine(store.Root, "library.json.tmp");
            Directory.CreateDirectory(locked);
            try
            {
                Click(confirmPayment);
                window.UpdateLayout();
                var warning = (TextBlock)ws.FindName("SubscriptionToastText");
                Check(ws.SubscriptionDialogOpen && warning.IsVisible && warning.Text.Contains("Couldn’t save") && !warning.Text.Contains("✓") &&
                    !AllText(dialog).Contains("Amount too large") &&
                    store.Load().Reminders.Single(r => r.Title == "Storage").History.Count == 0,
                    "Failed payment save looked successful or changed the library.");
                await Capture(window, captureDir, "phase7-payment-failed.png");
            }
            finally { Directory.Delete(locked); }
            Click(confirmPayment);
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
            Check(!((Border)ws.FindName("SubscriptionToast")).IsVisible, "Prior payment toast survived a new dialog.");
            await Capture(window, captureDir, "phase7-subscriptions-cancel.png");
            Click(Descendants<Button>(dialog).Single(b => Equals(b.Content, "Mark cancelled")));
            var savedStudio = store.Load().Reminders.Single(r => r.Title == "Studio");
            Check(savedStudio.BillingStatus == BillingStatus.Cancelled && savedStudio.BillingStatusFrom == today.AddDays(3), "Mark cancelled was not saved from the cancel-by date.");
            window.UpdateLayout();
            Check(AllText(content).Contains(Money(400_000m, "VND")), "Overview still counts the cancelled plan.");

            // Windows QA: the confirmation toast sits under the list instead of covering it.
            var toast = (Border)ws.FindName("SubscriptionToast");
            Check(toast.IsVisible && toast.TranslatePoint(new Point(0, 0), scroller).Y >= scroller.ActualHeight - 0.5, "The toast covers the subscription list.");
            Check(window.Width == 420 && window.Height == 440, "The toast changed the window size.");
            await Capture(window, captureDir, "after-cancel.png");

            // Windows QA: the cancelled card shows when billing stops, never Cancel by or the 20 Dec renewal.
            ((RadioButton)ws.FindName("RemindersSwitch")).IsChecked = true;
            window.UpdateLayout();
            var studioCard = Descendants<FrameworkElement>((Panel)ws.FindName("ReminderCards")).First(f => f.ContextMenu != null && AllText(f).Contains("Studio"));
            var studioText = AllText(studioCard);
            Check(!studioText.Contains("Cancel by") && !studioText.Contains("Renews") && studioText.Contains("No more renewals") &&
                  studioText.Contains("Cancels " + today.AddDays(3).ToString("dd MMM", CultureInfo.CurrentCulture)),
                $"Cancelled Studio card still shows Cancel by or a renewal: {studioText}");
            await Capture(window, captureDir, "after-cancel-card.png");

            void CheckStoppedCard(FrameworkElement tile, ReminderItem plan)
            {
                var actions = tile.ContextMenu!.Items.OfType<MenuItem>().Select(m => m.Header?.ToString()).ToList();
                Check(actions.Contains("View / edit details") && !actions.Any(a => a is "Done" or "Snooze" or "Mark paid"),
                    "Stopped renewal still has a completion or snooze action.");
                Check(!AutomationProperties.GetName(tile).Contains(", due ") &&
                    !Convert.ToString(tile.ToolTip)!.Contains(plan.DueAt.ToString("dd MMM yyyy", CultureInfo.CurrentCulture)),
                    "Stopped renewal still announced as due.");
                ws.OpenMarkPaid(plan);
                Check(!ws.SubscriptionDialogOpen, "Payment dialog opened for a stopped renewal.");
            }
            CheckStoppedCard(studioCard, live.Reminders.Single(r => r.Title == "Studio"));
            var debt = Sub("Last period", 25m, "USD", RepeatUnit.Daily, 1, -1);
            SubscriptionLedger.SetBilling(debt, BillingStatus.Cancelled, today);
            live.Reminders.Add(debt);
            save.Invoke(window, null);
            FrameworkElement DebtCard()
            {
                ws.Refresh();
                window.UpdateLayout();
                return Descendants<FrameworkElement>((Panel)ws.FindName("ReminderCards")).Single(f =>
                    f.ContextMenu != null && AllText(f).Contains("Last period"));
            }
            var done = DebtCard().ContextMenu!.Items.OfType<MenuItem>().Single(m => Equals(m.Header, "Done"));
            done.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            CheckStoppedCard(DebtCard(), live.Reminders.Single(r => r.Title == "Last period"));
            done.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            var reloaded = new LibraryStore().Load().Reminders;
            var last = reloaded.Single(r => r.Title == "Last period");
            var stopped = reloaded.Single(r => r.Title == "Studio");
            Check(last.History.Count == 1 && last.History[0].DueAt.Date == today.AddDays(-1) && last.OccurrenceIndex == 1 &&
                stopped.History.Count == 0 && stopped.OccurrenceIndex == 0 &&
                SubscriptionLedger.History(reloaded).Single().Totals.Single(t => t.Currency == "USD").Total == 25m,
                "Reloaded payment history included a stopped renewal or lost the previous debt.");
            live.Reminders.RemoveAll(r => r.Title == "Last period");
            save.Invoke(window, null);
            ws.Refresh();

            // Windows QA: a subscription made in Quick Add keeps its billing through Pause / Resume reminders and a reload.
            var quick = window.OpenQuickAdd(fromHotkey: false);
            ((RadioButton)quick.FindName("ReminderMode")).IsChecked = true;
            ((TextBox)quick.FindName("TitleBox")).Text = "New subscription";
            ((ComboBox)quick.FindName("ReminderKindBox")).SelectedValue = ReminderKind.Subscription;
            ((DatePicker)quick.FindName("ReminderDatePicker")).SelectedDate = today.AddDays(6);
            ((ComboBox)quick.FindName("ReminderTimeBox")).Text = "09:00";
            Check(quick.Submit(), "Quick Add did not create the subscription.");
            var created = live.Reminders.Single(r => r.Title == "New subscription");
            Check(created.BillingStatus == BillingStatus.Active && store.Load().Reminders.Single(r => r.Title == "New subscription").BillingStatus == BillingStatus.Active,
                "A new subscription was saved with unknown billing.");
            created.Amount = 20m; created.Currency = "USD";
            save.Invoke(window, null);
            CurrencyTotal Usd(System.Collections.Generic.IEnumerable<ReminderItem> items) => SubscriptionLedger.Build(items, DateTime.Now).Totals.Single(t => t.Currency == "USD");
            var before = Usd(live.Reminders);
            Check(before.Monthly == 30m && before.Yearly == 360m, $"New subscription not counted: {before}.");
            void Toggle(string label)
            {
                ws.Refresh(); window.UpdateLayout();
                var card = Descendants<FrameworkElement>((Panel)ws.FindName("ReminderCards")).First(f => f.ContextMenu != null && AllText(f).Contains("New subscription"));
                var option = card.ContextMenu.Items.OfType<MenuItem>().Single(m => Equals(m.Header, label));
                option.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            }
            Toggle("Pause reminders");
            var paused = store.Load().Reminders.Single(r => r.Title == "New subscription");
            Check(!paused.Enabled && paused.BillingStatus == BillingStatus.Active && SubscriptionLedger.StateOf(paused, DateTime.Now) == SubscriptionState.Active,
                "Pause reminders changed the billing of a new subscription.");
            Check(Usd(live.Reminders) == before && Usd(store.Load().Reminders) == before, "Pause reminders changed the monthly or yearly total.");
            Check(SubscriptionLedger.Build(store.Load().Reminders, DateTime.Now).NeedsConfirmation.Count == 0, "A paused new subscription asked for confirmation.");
            // Paused plans leave Upcoming. Resume through All, just as a user would.
            Click((Button)ws.FindName("AllFilter"));
            Toggle("Resume reminders");
            var resumed = store.Load().Reminders.Single(r => r.Title == "New subscription");
            Check(resumed.Enabled && resumed.BillingStatus == BillingStatus.Active && Usd(store.Load().Reminders) == before, "Resume reminders changed billing or totals.");
            live.Reminders.RemoveAll(r => r.Title == "New subscription");

            // Windows QA: an older plan paused before Phase 7 still needs confirmation (D3), and its note is not cut off.
            live.Reminders.Add(new ReminderItem { Title = "Design suite from 2025", Kind = ReminderKind.Subscription, Amount = 450_000m, Currency = "VND", Repeat = RepeatUnit.Monthly, ScheduleStart = today.AddDays(12).AddHours(9), Enabled = false });
            save.Invoke(window, null);
            ws.ShowSubscriptions("Overview");
            window.UpdateLayout();
            var noteText = Descendants<TextBlock>(content).Single(t => t.Text.StartsWith("Needs confirmation", StringComparison.Ordinal));
            Check(noteText.Text.EndsWith("not counted", StringComparison.Ordinal) && !Clipped(noteText), $"Needs confirmation note is cut off: {noteText.Text}");
            await Capture(window, captureDir, "phase7-subscriptions-needs-confirmation.png");
            live.Reminders.RemoveAll(r => r.Title == "Design suite from 2025");
            save.Invoke(window, null);
            Click((Button)ws.FindName("HistoryTab"));
            window.UpdateLayout();
            var cut = Descendants<TextBlock>(content).Where(Clipped).Select(t => t.Text).ToList();
            Check(cut.Count == 0, "History text is cut off: " + string.Join(" | ", cut));
            Click((Button)ws.FindName("OverviewTab"));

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
            // Windows QA: the preview after scrolling shows every moment, the due date and Save as preset together.
            var presetLink = Field<Button>(editor, "_presetLink");
            form.ScrollToEnd();
            editor.UpdateLayout();
            bool InView(FrameworkElement element)
            {
                var top = element.TranslatePoint(new Point(0, 0), form).Y;
                return top >= -0.5 && top + element.ActualHeight <= form.ViewportHeight + 0.5;
            }
            Check(InView(Field<StackPanel>(editor, "_preview")) && InView(presetLink), "Scrolled Alerts preview does not show the full preview and the preset button.");
            await Capture(editor, captureDir, "phase7-preview-extra.png");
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
        Console.WriteLine("Phase 7 UI: 420 × 440 layout, payment failure and retry, stopped renewal actions, last debt paid once, reloaded history, pause/resume, legacy billing, backup and alert preview passed.");
    }
}
