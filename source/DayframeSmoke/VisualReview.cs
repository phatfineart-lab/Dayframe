using Dayframe;
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

internal static partial class VisualReview
{
    public static void Run(string dataDir, string output, bool galleryOnly = false, bool windowOnly = false, bool calendarOnly = false)
    {
        Directory.CreateDirectory(output);
        var store = new LibraryStore();
        // Start with the size previously forced by Music, and verify the compact migration on launch.
        var state = new AppState { Width = 348, Height = 640, SelectedTab = "Reminder", AlwaysOnTop = false, LayoutRevision = 1 };
        state.Slides.Add(new Slide { Kind = SlideKind.Quote, Text = "Make room for the little things that make life beautiful.", Attribution = "A thought for today" });
        var background = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../Dayframe/Assets/GlassBokeh.png"));
        state.Slides.Add(store.ImportPhoto(background));
        store.Save(state);
        var app = new App(); app.InitializeComponent();
        var window = new MainWindow { ShowActivated = false };
        Exception? failure = null;
        window.Loaded += async (_, _) =>
        {
            try
            {
                await Task.Delay(250);
                var work = SystemParameters.WorkArea;
                if (Math.Abs(window.Left - Math.Max(work.Left, work.Right - window.ActualWidth - 16)) > 1 ||
                    Math.Abs(window.Top - Math.Max(work.Top, work.Bottom - window.ActualHeight - 16)) > 1 ||
                    !Field<MediaPlayer>(window, "_music").IsMuted)
                    throw new Exception("Test window was not in the quiet corner or music was not muted.");
                var live = Field<AppState>(window, "_state");
                if (galleryOnly) { await CheckGallery(window, live, store, output, background); return; }
                var workspace = Field<ReminderWorkspace>(window, "_reminderWorkspace");
                if (window.Width != 420 || window.Height != 454 || live.LayoutRevision != 2) throw new Exception("The old forced height was not restored to compact size.");
                if (windowOnly) { await CheckWindow(window, live, store, output); return; }
                await CheckCalendarHub(window, live, output);
                if (calendarOnly) return;
                CompactLayoutChecks.Ui(window);
                window.SelectPage("Reminder");
                await Shot(window, output, "01-reminder-empty");
                window.SelectPage("Image"); window.Width = 420; window.Height = 440; window.SelectPage("Reminder");
                window.Width = window.MinWidth;
                await Shot(window, output, "02-reminder-compact");
                live.Reminders.AddRange(new[] {
                    new ReminderItem { Title = "Creative tools", Kind = ReminderKind.Subscription, ScheduleStart = DateTime.Today.AddDays(5).AddHours(9), Repeat = RepeatUnit.Monthly, Amount = 290000, CancelBeforeDays = 2, Notify = false },
                    new ReminderItem { Title = "Credit card payment", Kind = ReminderKind.CreditCard, ScheduleStart = DateTime.Today.AddDays(-1).AddHours(9), Repeat = RepeatUnit.Monthly, Amount = 1500000, Notify = false },
                    new ReminderItem { Title = "City bike · oil change", Kind = ReminderKind.OilChange, ScheduleStart = DateTime.Today.AddMonths(2).AddHours(9), CurrentKm = 12450, NextServiceKm = 15000, TrackingDate = DateTime.Today.AddMonths(-4), Notify = false },
                    new ReminderItem { Title = "Family birthday", Kind = ReminderKind.Birthday, ScheduleStart = DateTime.Today.AddDays(8).AddHours(9), Repeat = RepeatUnit.Yearly, Notify = false }
                });
                workspace.Refresh(); await Shot(window, output, "03-reminder-populated");
                var searchButton = (Button)workspace.FindName("SearchToggle");
                searchButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var query = (TextBox)workspace.FindName("SearchBox");
                query.Text = "bike";
                window.UpdateLayout();
                if (!query.IsVisible || ((System.Windows.Controls.Primitives.UniformGrid)((StackPanel)workspace.FindName("ReminderCards")).Children[0]).Children.Count != 1)
                    throw new Exception("Reminder search did not narrow the list.");
                searchButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (query.Text.Length != 0 || query.IsVisible) throw new Exception("Closing search did not clear it.");
                var tileGrid = (System.Windows.Controls.Primitives.UniformGrid)((StackPanel)workspace.FindName("ReminderCards")).Children[0];
                var firstTile = (Grid)((Border)tileGrid.Children[0]).Child;
                ((Button)firstTile.Children[1]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var actionMenu = ((Button)firstTile.Children[0]).ContextMenu;
                await Task.Delay(180);
                if (actionMenu?.IsOpen != true) throw new Exception("Reminder tile action menu did not open.");
                Capture(actionMenu, Path.Combine(output, "03b-reminder-actions.png")); actionMenu.IsOpen = false;
                window.SelectPage("LocalCalendar"); await Shot(window, output, "04-calendar");
                window.Width = window.MinWidth; await Shot(window, output, "05-calendar-compact");
                window.SelectPage("Focus"); await Shot(window, output, "06-focus");
                var choices = (System.Windows.Controls.Primitives.UniformGrid)window.FindName("TimerChoices");
                ((Button)window.FindName("AddTimerToggle")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                ((TextBox)window.FindName("TimerLabelBox")).Text = "Workout";
                ((Button)choices.Children[2]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                ((Button)window.FindName("ConfirmTimer")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (store.Load().Timers.Last() is not { Label: "Workout", Minutes: 15, Runtime.EndsAtUtc: not null })
                    throw new Exception("Named timer did not save and start.");
                ((Button)window.FindName("PomodoroStartButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Shot(window, output, "phase3-focus");
                if (((ScrollViewer)window.FindName("PanelScroller")).ScrollableHeight > 0)
                    throw new Exception("Two timers and Pomodoro do not fit at 420 × 440.");
                ((Button)window.FindName("PomodoroStartButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                ((Button)window.FindName("FocusPreferences")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                window.UpdateLayout();
                if (!((Expander)window.FindName("FocusSettingsExpander")).IsExpanded || !((TextBox)window.FindName("FocusMinutesBox")).IsVisible)
                    throw new Exception("Focus shortcut did not open lengths and presets.");
                ((Expander)window.FindName("FocusSettingsExpander")).IsExpanded = false;
                window.SelectPage("Focus");
                ((Button)choices.Children[0]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (store.Load().Timers.Last() is not { Minutes: 5, Runtime.EndsAtUtc: not null })
                    throw new Exception("Quick timer did not start directly.");
                window.SelectPage("Daily");
                var nameBox = (TextBox)window.FindName("DailyName");
                var targetBox = (TextBox)window.FindName("DailyTarget");
                var add = (Button)window.FindName("DailyAdd");
                var newTask = (Button)window.FindName("DailyNew");
                newTask.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                nameBox.Text = "15-minute workout";
                add.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                newTask.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                nameBox.Text = "Create accounts";
                targetBox.Text = "2";
                add.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                window.UpdateLayout();
                var list = (ItemsControl)window.FindName("DailyList");
                var step = Descendants<Button>(list).Single(b => Equals(b.Content, "+1") && b.IsVisible);
                step.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                window.UpdateLayout();
                Descendants<CheckBox>(list).First().RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
                var saved = store.Load();
                if (!saved.DailyTasks.First().Complete || saved.DailyTasks.Last().Count != 1) throw new Exception("Daily progress did not survive reload.");
                var rail = (Border)window.FindName("NavigationRail");
                var tabs = Descendants<RadioButton>(rail).OrderBy(t => t.TranslatePoint(new Point(), rail).Y).ToList();
                double previousBottom = 0;
                foreach (var tab in tabs)
                {
                    var y = tab.TranslatePoint(new Point(), rail).Y;
                    if (tab.ActualWidth != tab.ActualHeight || tab.ActualWidth < 44 || y < previousBottom ||
                        y + tab.ActualHeight > rail.ActualHeight) throw new Exception("Rail tab is clipped or overlaps its neighbor.");
                    previousBottom = y + tab.ActualHeight;
                }
                if (tabs.Count != 8) throw new Exception("Missing tab at minimum height.");
                void EditSecond()
                {
                    window.UpdateLayout();
                    Descendants<Button>(list).Single(b => Equals(b.ToolTip, "Edit task") && b.DataContext == live.DailyTasks[1])
                        .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }
                var id = live.DailyTasks[1].Id;
                EditSecond();
                nameBox.Text = "Create client accounts";
                targetBox.Text = "3";
                add.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var edited = store.Load().DailyTasks[1];
                if (edited.Title != nameBox.Text || edited.Target != 3 || edited.Count != 1 || edited.Id != id)
                    throw new Exception("Editing lost progress or failed to persist.");
                EditSecond();
                targetBox.Text = "0";
                add.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (!((TextBlock)window.FindName("DailyError")).IsVisible) throw new Exception("Invalid goal accepted.");
                Descendants<Button>((Border)window.FindName("DailyForm")).Single(b => Equals(b.Content, "Cancel")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (store.Load().DailyTasks[1].Target != 3) throw new Exception("Cancel modified the task.");
                foreach (var title in new[] { "Read a chapter", "Walk outside", "Practice Spanish", "Write a journal entry", "Stretch", "Review invoices" })
                {
                    newTask.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    nameBox.Text = title;
                    add.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }
                window.UpdateLayout();
                var scroll = (ScrollViewer)window.FindName("DailyScroll");
                if (window.Width != 420 || window.Height != 440 || scroll.ScrollableHeight > 0)
                    throw new Exception($"Eight daily tasks did not fit at minimum size: {window.Width}x{window.Height}, overflow {scroll.ScrollableHeight}");
                await Shot(window, output, "daily-tasks");
                live.DailyTasks[1].ProgressDate = DateTime.Today.AddDays(-1);
                window.SelectPage("Daily");
                if (store.Load().DailyTasks[1].Count != 0) throw new Exception("Daily progress was not reset for the new day.");
                CheckTaskOrder(window, live, store);
                window.SelectPage("Tasks");
                newTask.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (((FrameworkElement)window.FindName("GoalEditor")).IsVisible) throw new Exception("One-time form showed a daily goal.");
                nameBox.Text = "Book the bike service";
                add.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                window.UpdateLayout();
                Descendants<CheckBox>(list).Single().RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
                live.OneTimeTasks.Single().ProgressDate = DateTime.Today.AddDays(-1);
                window.SelectPage("Tasks");
                var reopened = new MainWindow { ShowActivated = false };
                try
                {
                    reopened.Show(); reopened.UpdateLayout();
                    if (!reopened.LocalBack.IsVisible || reopened.CalendarTab.IsChecked != true)
                        throw new Exception("Reopened local tasks must be in the Calendar section.");
                    var reopenedList = (ItemsControl)reopened.FindName("DailyList");
                    if (reopenedList.Items.Count != 1 || !((ChecklistTask)reopenedList.Items[0]).Complete)
                        throw new Exception("One-time completion did not survive rollover and reopen.");
                    reopened.SelectPage("Daily"); reopened.UpdateLayout();
                    if (!reopenedList.Items.Cast<ChecklistTask>().Select(t => t.Id).SequenceEqual(live.DailyTasks.Select(t => t.Id)))
                        throw new Exception("Reopening the widget lost daily row order.");
                }
                finally { reopened.Close(); }
                await Shot(window, output, "one-time-tasks");
                await CheckFourDays(window, live, store, output);
                await CheckTaskArchive(window, live, store, output);
                await CheckMusic(window, live, store, output);
                window.Width = 420; window.Height = 440;
                window.SelectPage("Settings");
                await Task.Delay(800);
                await Shot(window, output, "settings");
                void Press(string name) => ((Button)window.FindName(name)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                foreach (var group in new[] { "General", "Photos", "Data", "Music", "Productivity", "Appearance" })
                {
                    Press("Open" + group);
                    window.UpdateLayout();
                    if (!((FrameworkElement)window.FindName(group + "Group")).IsVisible ||
                        ((ScrollViewer)window.FindName("SettingsPage")).ScrollableHeight > 1)
                        throw new Exception("Missing or overflowing Settings group " + group);
                    await Shot(window, output, "phase4-" + group);
                    Press("SettingsBack");
                }
                Press("OpenAppearance");
                var swatches = (System.Windows.Controls.Primitives.UniformGrid)window.FindName("AccentChoices");
                ((RadioButton)swatches.Children[2]).IsChecked = true;
                ((RadioButton)window.FindName("ComfortableDensity")).IsChecked = true;
                var motion = (CheckBox)window.FindName("MotionBox");
                motion.IsChecked = false; motion.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
                var savedAppearance = new LibraryStore().Load();
                if (savedAppearance.AccentIndex != 2 || !savedAppearance.Comfortable || !savedAppearance.ReduceMotion ||
                    (double)window.FindResource("TimerRowHeight") != 58d)
                    throw new Exception("Appearance swatches did not persist.");
                await Shot(window, output, "phase4-custom");
                var reloaded = new MainWindow { ShowActivated = false };
                try
                {
                    reloaded.Show();
                    reloaded.SelectPage("Settings");
                    ((Button)reloaded.FindName("OpenAppearance")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    var reloadedChoices = (System.Windows.Controls.Primitives.UniformGrid)reloaded.FindName("AccentChoices");
                    if (((RadioButton)reloadedChoices.Children[2]).IsChecked != true ||
                        ((CheckBox)reloaded.FindName("MotionBox")).IsChecked != false ||
                        ((RadioButton)reloaded.FindName("ComfortableDensity")).IsChecked != true)
                        throw new Exception("Reopened settings did not reflect the saved choices.");
                }
                finally { reloaded.Close(); }
                ((RadioButton)swatches.Children[0]).IsChecked = true;
                ((RadioButton)window.FindName("CompactDensity")).IsChecked = true;
                motion.IsChecked = true; motion.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
                Press("SettingsBack");
                Press("OpenMusic");
                await CheckLyricsConnection(window, output);
                Press("SettingsBack");
                Press("OpenProductivity");
                ((Expander)window.FindName("FocusSettingsExpander")).IsExpanded = true;
                ((ScrollViewer)window.FindName("SettingsPage")).ScrollToEnd(); await Shot(window, output, "07-focus-settings");
                ((Expander)window.FindName("FocusSettingsExpander")).IsExpanded = false;
                ((ScrollViewer)window.FindName("SettingsPage")).ScrollToTop();
                window.SelectPage("Image"); window.Width = 500; window.Height = 570;
                window.SelectPage("Focus"); await Shot(window, output, "07b-focus-default");
                window.SelectPage("LocalCalendar"); await Shot(window, output, "07c-calendar-default");
                var demoDue = new ReminderItem { Title = "Renewal today", Kind = ReminderKind.Subscription, ScheduleStart = DateTime.Today.AddHours(9), Notify = false };
                var demoLate = new ReminderItem { Title = "Past renewal", Kind = ReminderKind.Subscription, ScheduleStart = DateTime.Today.AddDays(-1).AddHours(9), Notify = false };
                live.Reminders.Add(demoDue); live.Reminders.Add(demoLate); workspace.Refresh();
                await Shot(window, output, "calendar-glass-warning");
                // Physical desktop pixels are unavailable on a non-input desktop.
                var glass = (Slider)window.FindName("GlassSlider");
                var originalGlass = glass.Value;
                glass.Value = 75;
                if (Math.Abs(((Grid)window.FindName("BackdropArtwork")).Opacity - .25) > .001)
                    throw new Exception("Glass opacity did not follow the setting.");
                glass.Value = 0;
                if (((Grid)window.FindName("BackdropArtwork")).Opacity != 1)
                    throw new Exception("Opaque background was not restored.");
                glass.Value = originalGlass;
                Console.WriteLine("Glass opacity passed. Physical screen sampling skipped on private desktop.");
                live.Reminders.Remove(demoDue); live.Reminders.Remove(demoLate); workspace.Refresh();
                window.SelectPage("Image");
                typeof(MainWindow).GetMethod("SetChromeVisible", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(window, new object[] { true, false });
                await Shot(window, output, "08-image-quote");
                typeof(MainWindow).GetField("_index", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(window, 1);
                typeof(MainWindow).GetMethod("DisplayCurrent", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(window, new object[] { false });
                typeof(MainWindow).GetMethod("SetChromeVisible", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(window, new object[] { true, false });
                await Shot(window, output, "09-image-hover");
                typeof(MainWindow).GetMethod("SetChromeVisible", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(window, new object[] { false, false });
                await Shot(window, output, "09b-image-only");
                var editor = new ReminderEditorWindow(live.Reminders[0], ReminderKind.Subscription, DateTime.Today) { Owner = window, ShowActivated = false };
                editor.Show(); await Shot(editor, output, "10-editor");
                var datePicker = Field<DatePicker>(editor, "_due");
                ((System.Windows.Controls.Primitives.DatePickerTextBox)datePicker.Template.FindName("PART_TextBox", datePicker)).Focus();
                await Shot(editor, output, "10b-date-focus");
                var testDate = DateTime.Today.AddDays(15);
                datePicker.Text = testDate.ToShortDateString();
                if (datePicker.SelectedDate?.Date != testDate.Date) throw new Exception("Themed DatePicker did not parse typed dates.");
                datePicker.IsDropDownOpen = true;
                await Task.Delay(180);
                var popup = (System.Windows.Controls.Primitives.Popup)datePicker.Template.FindName("PART_Popup", datePicker);
                if (popup.Child is not Calendar popupCalendar) throw new Exception("DatePicker popup did not contain its calendar.");
                Capture(popupCalendar, Path.Combine(output, "14-date-popup.png"));
                popupCalendar.SelectedDate = testDate.AddDays(1);
                if (datePicker.SelectedDate?.Date != testDate.AddDays(1).Date) throw new Exception("DatePicker popup selection failed.");
                datePicker.IsDropDownOpen = false;
                var kindBox = Field<ComboBox>(editor, "_kind"); kindBox.IsDropDownOpen = true;
                await Task.Delay(150);
                var kindPopup = (System.Windows.Controls.Primitives.Popup)kindBox.Template.FindName("PART_Popup", kindBox);
                Capture((FrameworkElement)kindPopup.Child, Path.Combine(output, "15-type-dropdown.png"));
                kindBox.IsDropDownOpen = false;
                var form = Descendants<ScrollViewer>(editor).First(); form.ScrollToEnd(); await Shot(editor, output, "11-editor-details"); editor.Close();
                await CheckGallery(window, live, store, output, background);
                await Phase6Checks.Ui(window, store, output);
                await Phase7Checks.Ui(window, store, output);
                await Phase8Ui.Run(window, store, output);
                Phase8Checks.Restore(window, store, live);
                await CheckActivityLog(window, live, store, output);
                var quote = new QuoteEditorWindow("Make room for what matters.", "A thought for today") { Owner = window, ShowActivated = false };
                quote.Show(); await Shot(quote, output, "13-quote-editor"); quote.Close();
            }
            catch (Exception ex) { failure = ex; }
            finally { window.Close(); app.Shutdown(); }
        };
        app.Run(window);
        if (failure != null) throw failure;
        Console.WriteLine("Visual review captures saved to " + output);
    }
    private static T Field<T>(object target, string name) => (T)target.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(target)!;

    private static System.Collections.Generic.IEnumerable<T> Descendants<T>(DependencyObject parent) where T : DependencyObject
    {
        for (int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++) { var child=VisualTreeHelper.GetChild(parent,i); if(child is T found) yield return found; foreach(var item in Descendants<T>(child)) yield return item; }
    }
    private static async Task CheckFourDays(MainWindow window, AppState state, LibraryStore store, string output)
    {
        T Find<T>(string name) where T : FrameworkElement => (T)window.FindName(name);
        void Click(Button b) => b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var today = DateTime.Today;
        var planner = Find<TaskCalendarView>("TaskPlanner");
        var toggle = Find<Button>("TaskViewToggle");
        Click(toggle); window.UpdateLayout();
        if (planner.FirstDay != today.AddDays(-1) || !planner.IsVisible) throw new Exception("Wrong initial four days.");
        var dates = (Grid)planner.FindName("DayHead");
        if (dates.Children.OfType<StackPanel>().Count() != 4) throw new Exception("Missing date header.");
        void Nav(string button) => Click((Button)planner.FindName(button));
        Nav("NextButton"); if (planner.FirstDay != today.AddDays(3)) throw new Exception("Forward navigation failed.");
        Nav("BackButton"); Nav("BackButton"); if (planner.FirstDay != today.AddDays(-5)) throw new Exception("Back navigation failed.");
        Nav("TodayButton");
        var name = Find<TextBox>("DailyName"); var save = Find<Button>("DailyAdd");
        var startDate = Find<DatePicker>("TaskStartDate"); var endDate = Find<DatePicker>("TaskEndDate");
        var start = Find<ComboBox>("TaskStartTime"); var end = Find<ComboBox>("TaskEndTime");
        var allDay = Find<CheckBox>("AllDayTask");
        void Add(string title, DateTime day, string from, DateTime last, string to, bool all = false)
        {
            Click(Find<Button>("DailyNew")); name.Text = title;
            startDate.SelectedDate = day; endDate.SelectedDate = last; start.Text = from; end.Text = to;
            allDay.IsChecked = all; allDay.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent)); Click(save);
        }
        Add("Review", today, "10:00", today, "09:00");
        if (!Find<TextBlock>("DailyError").IsVisible) throw new Exception("Reversed range accepted.");
        end.Text = "11:30"; Click(save);
        Add("Design", today, "10:30", today, "11:15");
        Add("Read", today.AddDays(-1), "09:15", today.AddDays(-1), "10:00");
        Add("Workshop", today.AddDays(1), "10:00", today.AddDays(1), "12:00");
        Add("Outline", today.AddDays(2), "09:45", today.AddDays(2), "10:45");
        // Harder overlap shapes than a staggered pair: "Sync" starts on the same minute as "Outline",
        // so it has only its own edge to show a title in, and "Notes" makes the cluster three deep.
        Add("Sync", today.AddDays(2), "09:45", today.AddDays(2), "10:15");
        Add("Notes", today.AddDays(2), "10:00", today.AddDays(2), "10:40");
        Add("Site visit", today, "00:00", today, "00:00", true);
        Add("Night shift", today, "23:45", today.AddDays(1), "00:30");
        window.UpdateLayout();
        var timeline = (Canvas)planner.FindName("Timeline");
        Button[] Blocks(string title) => timeline.Children.OfType<Button>().Where(b => b.Tag is ChecklistTask t && t.Title == title).ToArray();
        if (Blocks("Night shift").Length != 2 || Blocks("Book the bike service").Length != 0) throw new Exception("Midnight or unscheduled layout failed.");
        // Overlapping chips stagger instead of splitting the column evenly, so the front one stays
        // readable. Both halves of that bargain are pinned: the front keeps most of the width, and the
        // one behind keeps a visible edge wide enough to click, hover or drag.
        var review = Blocks("Review").Single(); var design = Blocks("Design").Single();
        if (review.Content is not StackPanel reviewTitle || reviewTitle.Children.Count != 1)
            throw new Exception("An overlapping task obscures the secondary time line.");
        var column = (timeline.ActualWidth - 34) / 4;
        var exposed = Canvas.GetLeft(design) - Canvas.GetLeft(review);
        if (exposed < 16) throw new Exception($"A staggered chip left only {exposed:F0}px of the event behind it.");
        if (design.Width < column * 0.6) throw new Exception($"Front chip kept {design.Width:F0}px of a {column:F0}px column.");
        if (Canvas.GetLeft(design) + design.Width > Canvas.GetLeft(review) + column + 1) throw new Exception("A chip spilled past its day column.");

        var scroll = (ScrollViewer)planner.FindName("HoursScroll");
        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
        scroll.ScrollToVerticalOffset(8.75 * planner.HourHeight);
        await Shot(window, output, "phase3-tasks");
        var badge = timeline.Children.OfType<Button>().Single(b => Equals(b.Content, "+2"));
        if (Blocks("Outline").Single().Content == null || badge.ContextMenu.Items.Count != 5)
            throw new Exception("Overlap group missing its primary title or task actions.");
        Click(badge);
        if (!badge.ContextMenu.IsOpen) throw new Exception("Overlap list did not open.");
        badge.ContextMenu.IsOpen = false;
        ((MenuItem)badge.ContextMenu.Items[4]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        window.UpdateLayout();
        // Three deep on a ~68px column cannot give every chip a full edge and still leave the front at
        // 66%, so the front chip's floor wins and the edges narrow evenly. Pin which one gives first.
        var cluster = new[] { "Outline", "Sync", "Notes" }.Select(t => Blocks(t).Single()).OrderBy(Canvas.GetLeft).ToArray();
        if (cluster.Select(Canvas.GetLeft).Distinct().Count() != 3) throw new Exception("A three-deep cluster did not stagger into three positions.");
        for (int n = 1; n < cluster.Length; n++)
        {
            var edge = Canvas.GetLeft(cluster[n]) - Canvas.GetLeft(cluster[n - 1]);
            if (edge < 12) throw new Exception($"A three-deep cluster left only {edge:F0}px of the chip behind.");
        }
        var deepest = cluster[^1];
        if (deepest.Width < column * 0.4) throw new Exception($"Front chip of a three-deep cluster kept {deepest.Width:F0}px of a {column:F0}px column.");
        if (Canvas.GetLeft(deepest) + deepest.Width > Canvas.GetLeft(cluster[0]) + column + 1) throw new Exception("A three-deep chip spilled past its day column.");

        // "Outline" and "Sync" start on the same minute, so nothing of Outline's name can show: it must
        // draw as bar and fill rather than print the two letters that fit. "Sync" starts 15 minutes
        // before "Notes", which is enough clear band to keep its name, and the front chip always does.
        if (Blocks("Outline").Single().Content != null)
            throw new Exception("A chip with no room for its name still printed clipped text.");
        if (Blocks("Sync").Single().Content == null || Blocks("Notes").Single().Content == null)
            throw new Exception("A chip with room for its name lost it.");
        if (Blocks("Review").Single().Content == null)
            throw new Exception("A staggered chip lost the name it had room for in its clear band.");
        var allGrid = (Grid)planner.FindName("AllDayGrid");
        if (!Descendants<Button>(allGrid).Any(b => b.Tag is ChecklistTask t && t.Title == "Site visit")) throw new Exception("Missing all-day task.");
        await Shot(window, output, "tasks-four-days");
        if (window.Width != 420 || window.Height != 440 || scroll.ScrollableWidth != 0 || Math.Abs(scroll.VerticalOffset - 8.75 * planner.HourHeight) > 1)
            throw new Exception("Calendar expanded or failed to scroll to the test interval.");
        CheckEventDrags(planner, timeline, scroll, store);
        Click(review);
        if (name.Text != "Review" || start.Text != "10:00" || end.Text != "11:30") throw new Exception("Clicking event did not restore its times.");
        await Shot(window, output, "tasks-time-editor");
        end.Text = "11:45"; Click(save);
        var disk = store.Load();
        if (!disk.TaskCalendarMode || disk.OneTimeTasks.Single(t => t.Title == "Review").Schedule?.End != today.AddHours(11.75)) throw new Exception("Calendar edit or view preference lost.");
        var reopened = new MainWindow { ShowActivated = false };
        try
        {
            reopened.Show(); reopened.UpdateLayout();
            var restored = (TaskCalendarView)reopened.FindName("TaskPlanner");
            if (!restored.IsVisible || !((Canvas)restored.FindName("Timeline")).Children.OfType<Button>().Any(b =>
                b.Tag is ChecklistTask t && t.Title == "Review" && t.Schedule?.End == today.AddHours(11.75)))
                throw new Exception("Opening the widget lost the scheduled event or calendar mode.");
            if (!((Canvas)restored.FindName("Timeline")).Children.OfType<TaskBlockButton>().Any(b =>
                b.Tag is ChecklistTask { Title: "Read", Schedule: { } r } && r.Start == today.AddHours(9.5) && r.End == today.AddHours(11)))
                throw new Exception("Opening the widget lost a dragged or resized event.");
        }
        finally { reopened.Close(); }
        Click(Blocks("Review").Single());
        var use = Find<CheckBox>("UseSchedule"); use.IsChecked = false; use.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent)); Click(save);
        if (store.Load().OneTimeTasks.Single(t => t.Title == "Review").Schedule != null || Blocks("Review").Length != 0) throw new Exception("Removing a time range failed.");
        await CheckUnscheduledTray(window, planner, timeline, store, output);
        await CheckZoomAndPriority(window, planner, timeline, scroll, store, state, output);
        var victim = Blocks("Review").Single();
        Click(victim);
        var delete = Find<Button>("EditorDelete");
        if (!delete.IsVisible) throw new Exception("Task editor hides its delete action.");
        await AnswerDelete(window, () => Click(delete), false);
        if (store.Load().OneTimeTasks.All(t => t.Title != "Review")) throw new Exception("Cancel deleted a task.");
        Click(Descendants<Button>(Find<Border>("DailyForm")).Single(b => Equals(b.Content, "Cancel")));
        var menu = victim.ContextMenu;
        menu.PlacementTarget = victim;
        menu.IsOpen = true;
        var remove = menu.Items.OfType<MenuItem>().Single(item => Equals(item.Header, "Delete task…"));
        await AnswerDelete(window, () => remove.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)), true);
        menu.IsOpen = false;
        if (Blocks("Review").Length != 0 || store.Load().OneTimeTasks.Any(t => t.Title == "Review"))
            throw new Exception("Calendar deletion did not update the grid and storage.");
        Click(toggle);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string className, string title);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern IntPtr GetDlgItem(IntPtr window, int id);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

    private static async Task AnswerDelete(MainWindow window, Action open, bool yes)
    {
        var thread = GetWindowThreadProcessId(new System.Windows.Interop.WindowInteropHelper(window).Handle, out var process);
        var answer = Task.Run(async () =>
        {
            for (var attempt = 0; attempt < 100; attempt++)
            {
                IntPtr dialog = IntPtr.Zero;
                while ((dialog = FindWindowEx(IntPtr.Zero, dialog, "#32770", "Remove task")) != IntPtr.Zero)
                {
                    int id = yes ? 6 : 7;
                    if (GetWindowThreadProcessId(dialog, out var pid) == thread && pid == process &&
                        GetDlgItem(dialog, id) != IntPtr.Zero && PostMessage(dialog, 0x111, (IntPtr)id, IntPtr.Zero)) return;
                }
                await Task.Delay(30);
            }
            throw new Exception("Calendar action did not open its confirmation.");
        });
        open();
        await answer;
    }

    /// <summary>The tray of tasks with no time, and dragging one onto the grid to schedule it.</summary>
    private static async Task CheckUnscheduledTray(MainWindow window, TaskCalendarView planner, Canvas timeline, LibraryStore store, string output)
    {
        void Call(string name, params object[] args) =>
            typeof(TaskCalendarView).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(planner, args);
        var bar = (Border)planner.FindName("TrayBar");
        var list = (ItemsControl)planner.FindName("TrayList");
        var scroll = (ScrollViewer)planner.FindName("TrayScroll");
        planner.UpdateLayout();
        // "Review" lost its range just above and "Book the bike service" never had one.
        var waiting = list.Items.Cast<ChecklistTask>().Select(t => t.Title).OrderBy(t => t).ToArray();
        if (!bar.IsVisible || !waiting.SequenceEqual(["Book the bike service", "Review"]))
            throw new Exception("Unscheduled tray did not list the tasks with no time: " + string.Join(", ", waiting));

        ((Button)planner.FindName("TrayToggle")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        planner.UpdateLayout();
        if (!scroll.IsVisible) throw new Exception("Unscheduled tray did not expand.");
        await Shot(window, output, "tasks-unscheduled-tray");
        // Again at the shipped default height, not just at the minimum.
        window.SelectPage("Image"); window.Width = 500; window.Height = 454; window.SelectPage("Tasks");
        await Shot(window, output, "tasks-unscheduled-tray-default");
        window.SelectPage("Image"); window.Width = 420; window.Height = 440; window.SelectPage("Tasks");
        planner.UpdateLayout();

        var task = list.Items.Cast<ChecklistTask>().Single(t => t.Title == "Review");
        ((ScrollViewer)planner.FindName("HoursScroll")).ScrollToVerticalOffset(0);
        planner.UpdateLayout();
        var colWidth = (timeline.ActualWidth - 34) / 4;
        Call("BeginTrayDrag", task, new Point(10, 10), false);
        if (Field<object?>(planner, "_blockDrag") == null) throw new Exception("Tray drag did not start.");
        var target = timeline.TranslatePoint(new Point(34 + colWidth * 2.5, 2 * planner.HourHeight), planner);
        Call("UpdateEventDrag", target);
        if (scroll.IsVisible) throw new Exception("Tray stayed open over the grid during a drag.");
        if (!timeline.Children.OfType<Button>().Any(b => b.Tag is ChecklistTask { Title: "Review" }))
            throw new Exception("Dragging from the tray did not preview the task on the grid.");
        // Captured without awaiting: a drag left running would let its auto-scroll timer page the grid.
        Capture(window, Path.Combine(output, "tasks-unscheduled-drag.png"));
        Call("FinishEventDrag", target);

        var dropped = store.Load().OneTimeTasks.Single(t => t.Title == "Review").Schedule;
        var expected = planner.FirstDay.AddDays(2).AddHours(2);
        if (dropped == null || dropped.Start != expected || dropped.End != expected.AddMinutes(30) || dropped.AllDay)
            throw new Exception($"Tray drop did not schedule the task: {dropped?.Label ?? "none"}.");
        planner.UpdateLayout();
        if (list.Items.Cast<ChecklistTask>().Any(t => t.Title == "Review"))
            throw new Exception("A scheduled task stayed in the unscheduled tray.");
        Console.WriteLine("Unscheduled tray: listing, expanding and drag-to-schedule passed.");
    }

    /// <summary>The music page: adding files, the playlist, and the shuffle and repeat settings.
    /// Nothing is ever played — the seeded files hold no audio and the check never presses play.</summary>
    /// <summary>Ctrl+wheel zoom and the option that colours tasks by priority. The zoom is driven
    /// through ZoomAt rather than a synthesised wheel event, which would carry no Ctrl modifier, and
    /// the grid is handed back at 48px an hour so later checks measure the sizes they expect.</summary>
    private static async Task CheckZoomAndPriority(MainWindow window, TaskCalendarView planner, Canvas timeline,
        ScrollViewer scroll, LibraryStore store, AppState state, string output)
    {
        Button[] Blocks(string title) => timeline.Children.OfType<Button>().Where(b => b.Tag is ChecklistTask t && t.Title == title).ToArray();
        T Find<T>(string name) where T : FrameworkElement => (T)window.FindName(name);
        void Click(Button b) => b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        int Labels() => timeline.Children.OfType<TextBlock>().Count(t => t.Text.EndsWith(":00"));
        bool Zoom(double viewportY, double notches) => (bool)typeof(TaskCalendarView)
            .GetMethod("ZoomAt", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(planner, [viewportY, notches])!;
        Color Hex(string hex) => (Color)ColorConverter.ConvertFromString(hex);
        Color Fill(string title) => ((SolidColorBrush)Blocks(title).Single().Background).Color;

        if (planner.HourHeight != 48 || timeline.Height != 48 * 24 || Labels() != 24)
            throw new Exception($"The calendar opened at {planner.HourHeight}px an hour with {Labels()} hour labels.");
        // The wheel gesture itself, decided apart from the event so a test can reach it: a plain
        // wheel has to fall through to the ScrollViewer, and a Ctrl wheel has to be claimed and
        // converted from a delta of 120 per notch.
        bool Wheel(System.Windows.Input.ModifierKeys keys, double delta) => (bool)typeof(TaskCalendarView)
            .GetMethod("Wheel", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(planner, [keys, delta, 100.0])!;
        if (Wheel(System.Windows.Input.ModifierKeys.None, 120) || planner.HourHeight != 48)
            throw new Exception("A wheel with no Ctrl was taken by the grid instead of scrolling it.");
        if (Wheel(System.Windows.Input.ModifierKeys.Control, 0))
            throw new Exception("A wheel that reported no movement was still claimed.");
        if (!Wheel(System.Windows.Input.ModifierKeys.Control, 120) || planner.HourHeight != 56)
            throw new Exception($"A Ctrl wheel notch left the grid at {planner.HourHeight}px an hour.");
        if (!Wheel(System.Windows.Input.ModifierKeys.Control, -120) || planner.HourHeight != 48)
            throw new Exception($"A Ctrl wheel notch back left the grid at {planner.HourHeight}px an hour.");
        // A precision wheel's partial notch is the grid's gesture too, before it has added up to a
        // step: claiming it is what stops the day scrolling under a zoom gesture.
        if (!Wheel(System.Windows.Input.ModifierKeys.Control, 12))
            throw new Exception("A partial notch was left to scroll the day instead of zooming it.");
        // Those partial notches have to add up through the handler itself, not only through ZoomAt.
        for (var n = 0; n < 8; n++) Wheel(System.Windows.Input.ModifierKeys.Control, 12);
        if (planner.HourHeight <= 48)
            throw new Exception("Partial notches through the wheel handler never added up to a step.");
        // Reversing direction drops what was carried rather than spending the next notch on it.
        Wheel(System.Windows.Input.ModifierKeys.Control, 12);
        var climbed = planner.HourHeight;
        if (!Wheel(System.Windows.Input.ModifierKeys.Control, -120) || planner.HourHeight >= climbed)
            throw new Exception($"A notch against a carried remainder did not take the grid down from {climbed}px an hour.");
        planner.HourHeight = 48;
        var review = Blocks("Review").Single();
        double top = Canvas.GetTop(review), height = review.Height;
        scroll.ScrollToVerticalOffset(400);
        scroll.UpdateLayout();
        var anchored = (scroll.VerticalOffset + 100) / planner.HourHeight;
        if (!Zoom(100, 1)) throw new Exception("A wheel notch did not change the zoom.");
        scroll.UpdateLayout();
        if (planner.HourHeight != 56 || timeline.Height != 56 * 24)
            throw new Exception($"A notch left the grid at {planner.HourHeight}px an hour over {timeline.Height}px.");
        // The whole point of anchoring: the hour under the pointer is the one that stays put.
        if (Math.Abs((scroll.VerticalOffset + 100) / planner.HourHeight - anchored) > 0.02)
            throw new Exception("Zooming moved the hour that was under the pointer.");
        var grown = Blocks("Review").Single();
        if (Math.Abs(Canvas.GetTop(grown) - top * 56 / 48) > 1 || Math.Abs(grown.Height - height * 56 / 48) > 1.5)
            throw new Exception("Chips did not rescale with the zoom.");
        for (var n = 0; n < 40; n++) Zoom(100, 1);
        if (planner.HourHeight != 192 || Zoom(100, 1))
            throw new Exception($"Zooming in stopped at {planner.HourHeight}px an hour.");
        for (var n = 0; n < 40; n++)
        {
            Zoom(100, -1);
            // Whole 4px steps keep the hour rules and quarter-hour chip edges on whole pixels.
            if (planner.HourHeight % 4 != 0)
                throw new Exception($"A zoom step landed on {planner.HourHeight}px an hour, off the 4px grid.");
        }
        if (planner.HourHeight != 28 || Zoom(100, -1))
            throw new Exception($"Zooming out stopped at {planner.HourHeight}px an hour.");
        // A precision wheel sends a fraction of a notch at a time. Those have to add up to a step,
        // or zooming would be dead on that hardware: every event would round back to where it was.
        planner.HourHeight = 48;
        for (var n = 0; n < 6; n++) Zoom(100, 0.2);
        if (planner.HourHeight <= 48) throw new Exception("Fractional wheel notches never added up to a zoom step.");
        for (var n = 0; n < 6; n++) Zoom(100, -0.2);
        if (planner.HourHeight > 48) throw new Exception("Fractional notches the other way never gave the zoom back.");
        // Back to the floor through the wheel, not the property, so the saved level follows it there.
        for (var n = 0; n < 40; n++) Zoom(100, -1);
        if (planner.HourHeight != 28) throw new Exception($"The wheel left the grid at {planner.HourHeight}px an hour.");
        // Below this floor a half-hour chip would hit the 13px minimum height, and tasks that merely
        // sit back to back would overlap in pixels and stagger as if they clashed in time.
        if (planner.HourHeight / 2 <= 13) throw new Exception("The zoom floor lets a half-hour chip hit the minimum height.");
        if (Labels() != 12) throw new Exception($"Zoomed out the grid still drew {Labels()} hour labels.");
        // The canvas carries its own height now, and a day at this zoom is shorter than a tall
        // widget's viewport. Unpinned, WPF centres it in the slot: blank gaps above and below,
        // nothing scrollable, and nothing for the pointer anchor to hold on to.
        var viewport = scroll.Height;
        scroll.Height = 24 * planner.HourHeight + 120;
        planner.UpdateLayout();
        if (Math.Abs(timeline.TranslatePoint(new Point(0, 0), scroll).Y) > 0.5)
            throw new Exception("A viewport taller than the day left the grid floating instead of pinned to its top.");
        scroll.Height = viewport;
        planner.UpdateLayout();
        scroll.UpdateLayout();
        await Shot(window, output, "tasks-zoomed-out");
        if (state.TaskHourHeight != 28) throw new Exception("The zoom level never reached the widget's own state.");
        typeof(MainWindow).GetMethod("Save", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(window, []);
        if (store.Load().TaskHourHeight != 28) throw new Exception("The zoom level was not saved to the library.");
        state.TaskHourHeight = 7;
        store.Save(state);
        if (store.Load().TaskHourHeight != 28) throw new Exception("A hand-edited zoom level was not clamped on load.");
        planner.HourHeight = 5000; if (planner.HourHeight != 192) throw new Exception("An absurd zoom level was not clamped.");
        planner.HourHeight = 1; if (planner.HourHeight != 28) throw new Exception("A zoom level under the floor was not clamped.");
        // Infinite has a nearer stop; only a value that is no number at all has none.
        planner.HourHeight = double.PositiveInfinity; if (planner.HourHeight != 192) throw new Exception("An infinite zoom level did not clamp to the ceiling.");
        planner.HourHeight = double.NegativeInfinity; if (planner.HourHeight != 28) throw new Exception("A negative infinite zoom level did not clamp to the floor.");
        planner.HourHeight = double.NaN; if (planner.HourHeight != 48) throw new Exception("A nonsense zoom level did not fall back to the default.");
        state.TaskHourHeight = 48;
        store.Save(state);
        planner.UpdateLayout();

        // Overlapping chips are often the same colour once priority drives it, so each staggered chip
        // keeps a hairline between itself and the one behind.
        var cluster = new[] { "Outline", "Sync", "Notes" }.Select(t => Blocks(t).Single()).OrderBy(Canvas.GetLeft).ToArray();
        foreach (var chip in cluster.Skip(1))
            if (!timeline.Children.OfType<System.Windows.Shapes.Rectangle>().Any(r => r.Width == 1 &&
                    Math.Abs(Canvas.GetLeft(r) - (Canvas.GetLeft(chip) - 1)) < 0.01 && Math.Abs(Canvas.GetTop(r) - Canvas.GetTop(chip)) < 0.01))
                throw new Exception("A staggered chip has no seam dividing it from the chip behind it.");

        var picker = Find<ComboBox>("TaskPriorityBox");
        Click(Blocks("Review").Single());
        if (Find<StackPanel>("PriorityEditor").Visibility != Visibility.Visible || Find<StackPanel>("GoalEditor").Visibility != Visibility.Collapsed)
            throw new Exception("A one-time task's editor did not offer priority in place of the daily goal.");
        if (!Equals(picker.SelectedItem, TaskPriority.None)) throw new Exception("A task with no priority did not open on None.");
        // The glass combo template hard-codes its content margins, so the room a label actually gets
        // is not the width set on the box. "Medium" is the longest of them and was clipping.
        picker.SelectedItem = TaskPriority.Medium;
        window.UpdateLayout();
        var site = (ContentPresenter)picker.Template.FindName("ContentSite", picker);
        var widest = new FormattedText("Medium", System.Globalization.CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight, new Typeface("Segoe UI"), picker.FontSize, Brushes.Black,
            VisualTreeHelper.GetDpi(picker).PixelsPerDip);
        // The presenter takes the width the text asks for, so it is narrower than that only when the
        // box has squeezed it — and a string in a ContentPresenter has no ellipsis, it just cuts.
        Console.WriteLine($"Priority box {picker.ActualWidth:F0}px wide, label \"Medium\" wants {widest.Width:F1}px and got {site.ActualWidth:F1}px.");
        if (site.ActualWidth < widest.Width - 0.5)
            throw new Exception($"The priority box squeezed a {widest.Width:F1}px label into {site.ActualWidth:F1}px, so the longest one clips.");
        // And proof that check can fail: at the width this box used to have, the label is squeezed.
        var editor = Find<StackPanel>("PriorityEditor");
        var roomy = editor.Width;
        editor.Width = 84;
        window.UpdateLayout();
        if (site.ActualWidth >= widest.Width - 0.5)
            throw new Exception("The clipping check stopped noticing a box too narrow for its labels.");
        editor.Width = roomy;
        window.UpdateLayout();
        picker.SelectedItem = TaskPriority.None;
        picker.SelectedItem = TaskPriority.High;
        Click(Find<Button>("DailyAdd"));
        if (store.Load().OneTimeTasks.Single(t => t.Title == "Review").Priority != TaskPriority.High)
            throw new Exception("Priority was not saved with the task.");
        var byTask = Fill("Review");
        if (byTask == Hex("#FAD2CF")) throw new Exception("A task was coloured by priority before the option was turned on.");

        var option = Find<CheckBox>("PriorityColourBox");
        option.IsChecked = true;
        planner.UpdateLayout();
        if (Fill("Review") != Hex("#FAD2CF") || Fill("Workshop") != Hex("#DCE1E6"))
            throw new Exception("Turning the option on did not colour chips by priority.");
        if (((SolidColorBrush)Blocks("Review").Single().BorderBrush).Color != Hex("#C5221F"))
            throw new Exception("A high-priority chip kept its old accent.");
        if (!state.TaskColorByPriority || !store.Load().TaskColorByPriority) throw new Exception("The colour option was not saved.");
        // Tray rows paint through the view's own converters, so they have to follow the same mapping,
        // including for a priority no version of the app ever wrote.
        var fill = (TaskChipBrush)planner.FindResource("TaskFill");
        if (!fill.ByPriority) throw new Exception("Tray rows were left colouring by task.");
        var unscheduled = store.Load().OneTimeTasks.First(t => t.Schedule == null);
        if (((SolidColorBrush)fill.Convert(unscheduled, typeof(Brush), null!, System.Globalization.CultureInfo.InvariantCulture)).Color != Hex("#DCE1E6"))
            throw new Exception("An unscheduled task's tray row did not follow its priority.");
        if (((SolidColorBrush)fill.Convert(new ChecklistTask { Priority = (TaskPriority)9 }, typeof(Brush), null!,
                System.Globalization.CultureInfo.InvariantCulture)).Color != Hex("#DCE1E6"))
            throw new Exception("A priority outside the palette was not handled.");
        var stray = new ChecklistTask { Title = "Stray", Priority = (TaskPriority)9, Id = null! };
        stray.Normalize(null);
        if (stray.Priority != TaskPriority.None) throw new Exception("A stored priority outside the enum was not normalised.");
        if (string.IsNullOrEmpty(stray.Id)) throw new Exception("A task stored with no id did not get one.");
        // Colouring by task reads the id, so a task that never went through Normalize must not throw.
        if (((SolidColorBrush)fill.Convert(new ChecklistTask { Id = null! }, typeof(Brush), null!,
                System.Globalization.CultureInfo.InvariantCulture)).Color != Hex("#DCE1E6"))
            throw new Exception("A task with no id could not be coloured.");
        scroll.ScrollToVerticalOffset(9 * planner.HourHeight);
        scroll.UpdateLayout();
        await Shot(window, output, "tasks-priority-colours");
        await CheckPriorityRamp(window, planner, timeline, scroll, state, output);

        // Both preferences have to be honoured by the next launch, which applies them before the tray
        // holds any rows: the one path where the converters are switched with nothing bound to them.
        state.TaskHourHeight = 64;
        typeof(MainWindow).GetMethod("Save", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(window, []);
        var relaunched = new MainWindow { ShowActivated = false };
        try
        {
            relaunched.Show();
            relaunched.UpdateLayout();
            var next = (TaskCalendarView)relaunched.FindName("TaskPlanner");
            var grid = (Canvas)next.FindName("Timeline");
            if (!next.ColourByPriority || next.HourHeight != 64 || grid.Height != 64 * 24)
                throw new Exception($"A fresh launch opened at {next.HourHeight}px an hour with priority colours {next.ColourByPriority}.");
            if (((SolidColorBrush)grid.Children.OfType<Button>().First(b => b.Tag is ChecklistTask { Title: "Review" }).Background).Color != Hex("#FAD2CF"))
                throw new Exception("A fresh launch did not colour chips by priority.");
        }
        finally { relaunched.Close(); }
        state.TaskHourHeight = 48;
        planner.HourHeight = 48;
        typeof(MainWindow).GetMethod("Save", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(window, []);
        option.IsChecked = false;
        planner.UpdateLayout();
        if (Fill("Review") != byTask) throw new Exception("Turning the option off did not restore the task's own colour.");
        if (fill.ByPriority || store.Load().TaskColorByPriority) throw new Exception("The colour option was not turned off everywhere.");
        Console.WriteLine("Calendar zoom: anchored Ctrl+wheel steps, both stops, saved level and priority colours passed.");
        await CheckTaskColours(window, planner, store, state, output);
    }

    /// <summary>Captures the whole priority ramp in one frame, the same frame with the option off,
    /// and a zoomed-out frame that holds timed chips — the three states a review cannot judge from
    /// the ordinary calendar captures, where the ramp is scrolled out of view. The tasks are added
    /// and removed again so later checks see the dataset they were written for.</summary>
    private static async Task CheckPriorityRamp(MainWindow window, TaskCalendarView planner, Canvas timeline,
        ScrollViewer scroll, AppState state, string output)
    {
        void Refresh() => typeof(MainWindow).GetMethod("RefreshDaily", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(window, []);
        var day = planner.FirstDay.AddDays(1);
        // One of each priority, stacked clear of each other, plus a second High overlapping the first:
        // two chips of identical colour, which is what the seam between staggered chips is there for.
        var ramp = new[]
        {
            ("Nothing urgent", TaskPriority.None, 13.0), ("Low job", TaskPriority.Low, 14.0),
            ("Medium job", TaskPriority.Medium, 15.0), ("Urgent job", TaskPriority.High, 16.0),
            ("Urgent too", TaskPriority.High, 16.25), ("Quick call", TaskPriority.Low, 17.25),
            // The same quarter-hour stagger in Vietnamese: "Ổn định" stacks a mark over a capital
            // and "ị" hangs a dot below, so this pair tests both edges of the band at once.
            ("Ổn định gấp", TaskPriority.High, 40.0), ("Việc khác", TaskPriority.Medium, 40.25)
        };
        foreach (var (title, level, hour) in ramp)
            state.OneTimeTasks.Add(new ChecklistTask
            {
                Title = title, Priority = level,
                // The last one is half an hour: the shortest chip the grid draws, and the one that
                // reaches the 13px floor first as the zoom comes down.
                // Past 24 hours falls onto the next day, which is how the Vietnamese pair lands in
                // the same band one column over.
                Schedule = new TaskTimeRange { Start = day.AddHours(hour), End = day.AddHours(hour + (title == "Quick call" ? 0.5 : 0.75)) }
            });
        Refresh();
        planner.UpdateLayout();
        var chips = timeline.Children.OfType<Button>().Where(b => b.Tag is ChecklistTask t && ramp.Any(r => r.Item1 == t.Title)).ToArray();
        if (chips.Length != ramp.Length) throw new Exception($"The priority ramp drew {chips.Length} of {ramp.Length} chips.");
        // A name that cannot fit its band is dropped, so the Vietnamese pair must still leave a chip
        // behind to click, drag and read a tooltip from.
        if (!chips.Any(b => ((ChecklistTask)b.Tag).Title == "Ổn định gấp"))
            throw new Exception("The accented-capital task lost its chip, not just its name.");
        if (((SolidColorBrush)chips.Single(b => ((ChecklistTask)b.Tag).Title == "Low job").Background).Color
            != (Color)ColorConverter.ConvertFromString("#D3E3FD")) throw new Exception("The Low step is not the colour the palette says.");
        // Where a chip in front reaches into the one behind, the covered line is dropped, not cut:
        // "Urgent too" starts inside "Urgent job"'s time band but clear of its name.
        var back = chips.Single(b => ((ChecklistTask)b.Tag).Title == "Urgent job");
        var front = chips.Single(b => ((ChecklistTask)b.Tag).Title == "Urgent too");
        if (((StackPanel)back.Content).Children.Count != 1)
            throw new Exception("A chip whose time line is covered still printed it, where it can only be cut mid-string.");
        if (((TextBlock)((StackPanel)back.Content).Children[0]).Text != "Urgent job")
            throw new Exception("A chip with a clear name band lost its name.");
        // The band that holds a name is the line's em size, but its ink reaches past that at both
        // ends — descenders below, and stacked accents above once the lift borrows that air. Whatever
        // the rule decides for a given name, the invariant is that no ink crosses either edge: the
        // name is either inside its clear band or not drawn at all. Measured from the real glyphs.
        void NoClippedName(Button behind, Button front, string what)
        {
            if (behind.Content is not StackPanel panel || panel.Children.Count == 0 ||
                panel.Children[0] is not TextBlock label) return;
            var ink = new FormattedText(label.Text, System.Globalization.CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight, new Typeface(label.FontFamily, label.FontStyle, label.FontWeight, label.FontStretch),
                label.FontSize, Brushes.Black, VisualTreeHelper.GetDpi(label).PixelsPerDip)
                .BuildGeometry(new Point(0, 0)).Bounds;
            var top = label.TranslatePoint(new Point(0, 0), timeline).Y;
            Console.WriteLine($"{what}: name ink sits {top + ink.Top - Canvas.GetTop(behind):F1}px below its own chip top and ends {Canvas.GetTop(front) - (top + ink.Bottom):F1}px above the chip in front.");
            if (top + ink.Top < Canvas.GetTop(behind) - 0.1)
                throw new Exception($"{what}: lifting the name cut its accents against the top of its own chip.");
            if (top + ink.Bottom > Canvas.GetTop(front) + 0.1)
                throw new Exception($"{what}: the name's ink runs {top + ink.Bottom - Canvas.GetTop(front):F1}px under the chip in front.");
        }
        NoClippedName(back, front, "Urgent job");
        var accented = chips.Single(b => ((ChecklistTask)b.Tag).Title == "Ổn định gấp");
        NoClippedName(accented, chips.Single(b => ((ChecklistTask)b.Tag).Title == "Việc khác"), "Ổn định gấp");
        // An accented capital's ink is taller than the 12px a quarter-hour overlap leaves at the
        // default zoom, so the name behind is dropped rather than cut. One step of the zoom the user
        // just asked for is enough room to print it, which is the answer to give them.
        if (accented.Content != null)
            Console.WriteLine("An accented name fits its band at 48px an hour after all.");
        planner.HourHeight = 56;
        planner.UpdateLayout();
        Button At56(string title) => timeline.Children.OfType<Button>().Single(b => b.Tag is ChecklistTask t && t.Title == title);
        if (At56("Ổn định gấp").Content == null)
            throw new Exception("One zoom step did not give an accented name enough room to print.");
        NoClippedName(At56("Ổn định gấp"), At56("Việc khác"), "Ổn định gấp at 56px an hour");
        double? Fit(string text, double band) => (double?)typeof(TaskCalendarView)
            .GetMethod("TitleFit", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(planner, [new TextBlock { Text = text, FontSize = 10.5, FontWeight = FontWeights.SemiBold, FontFamily = new FontFamily("Segoe UI") }, band]);
        // A 14px band is what a quarter-hour stagger gives at 56px an hour, and it used to be left
        // unmeasured: ink deeper than it was printed straight under the chip in front.
        if (Fit("مرحبا", 14) is not >= 1)
            throw new Exception($"Ink reaching past a 14px band was not lifted clear of it: {Fit("مرحبا", 14)?.ToString() ?? "name dropped"}.");
        if (Fit("Urgent job", 12) is not >= 1)
            throw new Exception("A name with room to be lifted was not lifted.");
        if (Fit("Ổn định gấp", 12) != null)
            throw new Exception("An accented name with no room for its ink was kept rather than dropped.");
        if (Fit("Sync", 48) != 0)
            throw new Exception("A name with the whole chip to itself was lifted anyway.");
        planner.HourHeight = 48;
        planner.UpdateLayout();
        // The front chip is too narrow for a whole range, so it shows its start rather than "16:15-1...".
        var time = ((StackPanel)front.Content).Children.OfType<TextBlock>().Last().Text;
        if (((StackPanel)front.Content).Children.Count != 2 || time != "16:15")
            throw new Exception($"A narrow front chip printed its time as \"{time}\".");
        scroll.ScrollToVerticalOffset(13 * planner.HourHeight);
        scroll.UpdateLayout();
        await Shot(window, output, "tasks-priority-ramp");
        var option = (CheckBox)window.FindName("PriorityColourBox");
        option.IsChecked = false;
        scroll.ScrollToVerticalOffset(13 * planner.HourHeight);
        scroll.UpdateLayout();
        await Shot(window, output, "tasks-priority-off");
        option.IsChecked = true;
        // Zoomed right out with the morning tasks and the ramp both in frame, which is the only way to
        // see whether a chip at the floor still carries a readable name.
        planner.HourHeight = 28;
        scroll.ScrollToVerticalOffset(9 * planner.HourHeight);
        scroll.UpdateLayout();
        await Shot(window, output, "tasks-zoomed-chips");
        // The last two unobserved states: the seam between two same-coloured chips at the zoom floor,
        // and a half-hour chip at 14px.
        scroll.ScrollToVerticalOffset(12 * planner.HourHeight);
        scroll.UpdateLayout();
        await Shot(window, output, "tasks-zoomed-overlap");
        planner.HourHeight = 48;
        state.OneTimeTasks.RemoveAll(t => ramp.Any(r => r.Item1 == t.Title));
        Refresh();
        if (timeline.Children.OfType<Button>().Any(b => b.Tag is ChecklistTask t && ramp.Any(r => r.Item1 == t.Title)))
            throw new Exception("The priority ramp was left behind on the grid.");
    }

    private static async Task CheckMusic(MainWindow window, AppState state, LibraryStore store, string output)
    {
        object? Call(string name, params object[] args) =>
            typeof(MainWindow).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(window, args);
        void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        window.SelectPage("Music");
        var empty = (FrameworkElement)window.FindName("MusicEmpty");
        window.UpdateLayout();
        var volume = (Slider)window.FindName("MusicVolume");
        var readout = (TextBlock)window.FindName("MusicVolumePercent");
        var track = (System.Windows.Controls.Primitives.Track)volume.Template.FindName("PART_Track", volume);
        if (!volume.IsMoveToPointEnabled || track.ActualWidth <= track.Thumb.ActualWidth)
            throw new Exception("Volume track cannot seek directly on a click.");
        foreach (var fraction in new[] { .25, .75, .5 })
        {
            var x = track.Thumb.ActualWidth / 2 + fraction * (track.ActualWidth - track.Thumb.ActualWidth);
            volume.Value = track.ValueFromPoint(new Point(x, track.ActualHeight / 2));
            window.UpdateLayout();
            if (Math.Abs(Field<MediaPlayer>(window, "_music").Volume - fraction) > .01 ||
                readout.Text != $"{fraction:0%}") throw new Exception("Volume position, audio level and percent disagree.");
        }
        await Task.Delay(850);
        if (Math.Abs(store.Load().MusicVolume - .5) > .01) throw new Exception("Volume did not persist.");
        if (!empty.IsVisible) throw new Exception("Empty music page did not explain how to add tracks.");
        await Shot(window, output, "music-empty");
        window.SelectPage("Image"); window.Width = 500; window.Height = 454; window.SelectPage("Music");
        await Shot(window, output, "music-empty-default");

        var folder = Path.Combine(store.Root, "Music", "Evening");
        Directory.CreateDirectory(folder);
        foreach (var title in new[] { "Morning Light", "Rain on the Window", "Slow Train", "Paper Lanterns", "Blue Hour" })
            File.WriteAllText(Path.Combine(folder, title + ".mp3"), "");
        File.WriteAllText(Path.Combine(folder, "cover.jpg"), "");
        var found = MusicQueue.FindInFolder(folder).ToList();
        if (found.Count != 5) throw new Exception($"Folder scan picked up {found.Count} files instead of five music files.");
        if ((int)Call("AddMusic", found)! != 5) throw new Exception("Adding a folder did not add every track.");
        if ((int)Call("AddMusic", found)! != 0) throw new Exception("Adding the same folder twice duplicated tracks.");

        window.UpdateLayout();
        var list = (ItemsControl)window.FindName("MusicList");
        if (list.Items.Count != 5 || empty.IsVisible) throw new Exception("Music list did not show the added tracks.");
        if (store.Load().MusicTracks.Count != 5) throw new Exception("The playlist was not saved.");

        var repeat = (Button)window.FindName("MusicRepeatButton");
        Click((Button)window.FindName("MusicShuffleButton"));
        Click(repeat);
        var saved = store.Load();
        if (!saved.MusicShuffle || saved.MusicRepeat != RepeatMode.All) throw new Exception("Shuffle or repeat was not saved.");
        await Shot(window, output, "music-playlist-default");
        window.SelectPage("Image"); window.Width = 420; window.Height = 440; window.SelectPage("Music");
        await Shot(window, output, "music-playlist");
        var lyricTrack = state.MusicTracks[0];
        var lyricFile = Path.ChangeExtension(lyricTrack.Path, ".lrc");
        File.WriteAllText(lyricFile, "[00:00.50]A kettle sings in the kitchen\n[00:04.00]The blue hour leaves the room\n[00:08.25]One by one the windows brighten\n[00:12.00]Morning settles on the sill");
        var openLyrics = (Button)window.FindName("OpenLyrics");
        var lyricBack = (Button)window.FindName("LyricsBack");
        Click(openLyrics);
        if (((TextBlock)window.FindName("LyricsTitle")).Text != lyricTrack.DisplayName ||
            ((StackPanel)window.FindName("LyricsLines")).Children.Count != 4) throw new Exception("Sidecar was not read for the selected song.");
        var wav = Path.Combine(folder, "Lyrics fixture.wav");
        using (var sound = new BinaryWriter(File.Create(wav)))
        {
            var pcm = new byte[16000 * 14]; // 14 s of silent mono 8 kHz PCM.
            sound.Write("RIFF"u8); sound.Write(36 + pcm.Length); sound.Write("WAVEfmt "u8); sound.Write(16);
            sound.Write((short)1); sound.Write((short)1); sound.Write(8000); sound.Write(16000);
            sound.Write((short)2); sound.Write((short)16); sound.Write("data"u8); sound.Write(pcm.Length); sound.Write(pcm);
        }
        // Cue a valid silent track to exercise the same reader/transport relationship as real playback.
        lyricTrack.Path = wav;
        File.Copy(lyricFile, Path.ChangeExtension(wav, ".lrc"));
        Call("PlayTrack", lyricTrack.Id, false);
        await Task.Delay(180);
        Field<MediaPlayer>(window, "_music").Position = TimeSpan.FromSeconds(5);
        Call("UpdateMusicClock");
        if (((TextBlock)((StackPanel)window.FindName("LyricsLines")).Children[1]).FontWeight != FontWeights.Bold)
            throw new Exception("Synced line did not follow the playback position.");
        await Shot(window, output, "lyrics-reader");
        Click((Button)window.FindName("LyricsSourcesButton"));
        await Shot(window, output, "lyrics-sources");
        var chosen = new LyricMatch("Test", "Fixture artist", "", 15, "Saved words", null, false);
        Call("LyricsMatch_Click", new Button { DataContext = chosen }, new RoutedEventArgs());
        if (store.Load().MusicTracks.Single(t => t.Id == lyricTrack.Id).Lyrics?.Text != "Saved words")
            throw new Exception("Source selection did not persist on the correct track.");
        Click(lyricBack);
        if (!openLyrics.IsVisible || window.ActualHeight != 440 || window.ActualWidth != 420)
            throw new Exception("Reader back navigation changed the widget layout.");
        Click(openLyrics);
        if (((TextBlock)((StackPanel)window.FindName("LyricsLines")).Children[0]).Text != "Saved words")
            throw new Exception("Reopening lyrics did not show the saved source.");
        window.SelectPage("Focus"); window.SelectPage("Music");
        if (!openLyrics.IsVisible) throw new Exception("Switching tabs did not restore the Music player.");
        Console.WriteLine("Lyrics: sidecar, synced playback, song selection, persistent lyrics, Back and tab navigation passed.");
        Click(repeat); Click(repeat);
        if (store.Load().MusicRepeat != RepeatMode.Off) throw new Exception("Repeat did not cycle back round to off.");

        Click(Descendants<Button>(list).First(b => Equals(b.ToolTip, "Remove from playlist")));
        window.UpdateLayout();
        if (store.Load().MusicTracks.Count != 4 || list.Items.Count != 4) throw new Exception("Removing a track was not saved.");

        var reopened = new MainWindow { ShowActivated = false };
        try
        {
            reopened.Show(); reopened.SelectPage("Music"); reopened.UpdateLayout();
            if (((ItemsControl)reopened.FindName("MusicList")).Items.Count != 4)
                throw new Exception("Reopening the widget lost the playlist.");
        }
        finally { reopened.Close(); }
        Console.WriteLine("Music page: folder add, duplicate guard, shuffle, repeat cycle, removal and reload passed.");
    }

    private static async Task CheckLyricsConnection(MainWindow window, string output)
    {
        var expander = (Expander)window.FindName("LyricsSettings");
        expander.IsExpanded = true;
        var url = (TextBox)window.FindName("CockpitBase");
        var key = (PasswordBox)window.FindName("CockpitKey");
        var test = (Button)window.FindName("LyricsTestConnection");
        var status = (TextBlock)window.FindName("CockpitStatus");
        using var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        int port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
        url.Text = $"http://127.0.0.1:{port}/v1";
        key.Password = "fixture";
        foreach (bool accepted in new[] { true, false })
        {
            using var timeout = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(5));
            test.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (test.IsEnabled) throw new Exception("Test connection did not show its pending state.");
            using var peer = await listener.AcceptTcpClientAsync(timeout.Token);
            using var wire = peer.GetStream();
            using var reader = new StreamReader(wire, System.Text.Encoding.ASCII, false, 1024, true);
            if (await reader.ReadLineAsync(timeout.Token) != "GET /v1/models HTTP/1.1")
                throw new Exception("Test connection used an unexpected route.");
            bool authenticated = false;
            while (await reader.ReadLineAsync(timeout.Token) is { Length: > 0 } header)
                authenticated |= header == "Authorization: Bearer fixture";
            if (!authenticated) throw new Exception("Test connection did not use the displayed key.");
            string body = accepted ? "{\"data\":[{\"id\":\"sample\"}]}" : "{}";
            string code = accepted ? "200 OK" : "401 Unauthorized";
            await wire.WriteAsync(System.Text.Encoding.ASCII.GetBytes($"HTTP/1.1 {code}\r\nContent-Type: application/json\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n{body}"), timeout.Token);
            while (!test.IsEnabled) await Task.Delay(10, timeout.Token);
            if (!status.Text.Contains(accepted ? "Connected" : "Access denied"))
                throw new Exception("Test connection reported the wrong outcome.");
            if (accepted) await Shot(window, output, "lyrics-test-connection");
        }
        expander.IsExpanded = false;
        Console.WriteLine("Test connection UI: authenticated metadata request, pending state, success and 401 passed.");
    }

    private static void CheckEventDrags(TaskCalendarView planner, Canvas timeline, ScrollViewer scroll, LibraryStore store)
    {
        var today = DateTime.Today;
        var all = (Grid)planner.FindName("AllDayGrid");
        var colWidth = (timeline.ActualWidth - 34) / 4;
        void Call(string name, params object[] args) =>
            typeof(TaskCalendarView).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(planner, args);
        TaskBlockButton Block(string title, int day = 0)
        {
            planner.UpdateLayout();
            return timeline.Children.OfType<TaskBlockButton>().Where(b => ((ChecklistTask)b.Tag).Title == title)
                .OrderBy(b => b.Day).ElementAt(day);
        }
        void Check(string title, DateTime start, DateTime end, bool allDay = false)
        {
            var r = store.Load().OneTimeTasks.Single(t => t.Title == title).Schedule!;
            if (r.Start != start || r.End != end || r.AllDay != allDay)
                throw new Exception($"Drag {title}: expected {start}–{end}, got {r.Start}–{r.End}.");
        }
        Point Begin(TaskBlockButton block, double fraction)
        {
            planner.UpdateLayout();
            if (block.ActualHeight < 2 || !planner.IsAncestorOf(block)) throw new Exception($"Drag test block not laid out: {((ChecklistTask)block.Tag).Title}.");
            var local = new Point(block.ActualWidth / 2, Math.Clamp(block.ActualHeight * fraction, 1, block.ActualHeight - 1));
            var down = block.TranslatePoint(local, planner);
            Call("BeginEventDrag", block, local, false);
            if (Field<object?>(planner, "_blockDrag") == null) throw new Exception("Calendar drag did not start.");
            return down;
        }
        void Drag(string title, double fraction, int columns, int minutes)
        {
            var down = Begin(Block(title), fraction);
            var to = new Point(down.X + columns * colWidth, down.Y + minutes * planner.HourHeight / 60);
            Call("UpdateEventDrag", to); Call("FinishEventDrag", to);
        }

        var a = today.AddDays(-1).AddHours(9.25);
        var b = today.AddDays(-1).AddHours(10);
        var down = Begin(Block("Read"), .5);
        var gridLine = timeline.Children.OfType<System.Windows.Shapes.Rectangle>().First();
        var heading = ((Grid)planner.FindName("DayHead")).Children[1];
        Call("UpdateEventDrag", new Point(down.X + colWidth, down.Y + 24));
        if (!timeline.Children.Contains(gridLine) || !planner.IsAncestorOf(heading))
            throw new Exception("Drag preview rebuilt the calendar grid or day header.");
        Check("Read", a, b); // A preview must never save a partial edit.
        Call("CancelEventDrag");
        Check("Read", a, b);
        Drag("Read", .5, 1, 30);   Check("Read", today.AddHours(9.75), today.AddHours(10.5));
        Drag("Read", 0, 0, -15);   Check("Read", today.AddHours(9.5), today.AddHours(10.5));
        Drag("Read", 1, 0, 30);    Check("Read", today.AddHours(9.5), today.AddHours(11));
        down = Begin(Block("Read"), .5);
        Call("UpdateEventDrag", new Point(down.X, down.Y + 24));
        Call("FinishEventDrag", new Point(-50, -50));
        Check("Read", today.AddHours(9.5), today.AddHours(11));
        var first = Block("Night shift"); var second = Block("Night shift", 1);
        if (!first.CanResizeStart || first.CanResizeEnd || second.CanResizeStart || !second.CanResizeEnd)
            throw new Exception("Midnight split exposes artificial resize handles.");
        scroll.ScrollToTop(); planner.UpdateLayout();
        down = Begin(second, .5);
        var to = new Point(down.X, down.Y + 24);
        Call("UpdateEventDrag", to); Call("FinishEventDrag", to);
        Check("Night shift", today.AddDays(1).AddMinutes(15), today.AddDays(1).AddHours(1));

        var visit = Descendants<TaskBlockButton>(all).Single(b => ((ChecklistTask)b.Tag).Title == "Site visit");
        down = Begin(visit, .5);
        to = new Point(down.X + colWidth, down.Y);
        Call("UpdateEventDrag", to); Call("FinishEventDrag", to);
        Check("Site visit", today.AddDays(1), today.AddDays(2), true);
        scroll.ScrollToVerticalOffset(420); planner.UpdateLayout();
        visit = Descendants<TaskBlockButton>(all).Single(b => ((ChecklistTask)b.Tag).Title == "Site visit");
        Begin(visit, .5);
        to = timeline.TranslatePoint(new Point(34 + colWidth * 2.5, 10.5 * planner.HourHeight), planner);
        Call("UpdateEventDrag", to); Call("FinishEventDrag", to);
        Check("Site visit", today.AddDays(1).AddHours(10.5), today.AddDays(1).AddHours(11.5));
        Begin(Block("Site visit"), .5);
        to = all.TranslatePoint(new Point(34 + colWidth * 1.5, 8), planner);
        Call("UpdateEventDrag", to); Call("FinishEventDrag", to);
        Check("Site visit", today, today.AddDays(1), true);
        Console.WriteLine("Task calendar: move, both resize edges, cancel, outside drop, cross-midnight and all-day gestures passed.");
    }

    private static void CheckTaskOrder(MainWindow window, AppState state, LibraryStore store)
    {
        var list = (ItemsControl)window.FindName("DailyList");
        var scroll = (ScrollViewer)window.FindName("DailyScroll");
        void Drag(int from, int to, bool cancel = false)
        {
            window.UpdateLayout();
            var source = (FrameworkElement)list.ItemContainerGenerator.ContainerFromIndex(from);
            var target = (FrameworkElement)list.ItemContainerGenerator.ContainerFromIndex(to);
            var grip = Descendants<System.Windows.Controls.Primitives.Thumb>(source).Single();
            var point = target.TranslatePoint(new Point(12, to > from ? target.ActualHeight - 1 : 1), scroll);
            grip.RaiseEvent(new System.Windows.Controls.Primitives.DragStartedEventArgs(4, 4));
            var start = new Point(4, 4);
            var movement = scroll.TranslatePoint(point, grip) - start;
            grip.RaiseEvent(new System.Windows.Controls.Primitives.DragDeltaEventArgs(movement.X, movement.Y));
            if (!((Border)window.FindName("TaskDropLine")).IsVisible) throw new Exception("Drop marker did not appear.");
            var screenMovement = scroll.PointToScreen(point) - grip.PointToScreen(start);
            grip.RaiseEvent(new System.Windows.Controls.Primitives.DragCompletedEventArgs(screenMovement.X, screenMovement.Y, cancel));
        }
        var expected = state.DailyTasks.Select(t => t.Id).ToList();
        var first = expected[0];
        Drag(0, 7);
        expected.RemoveAt(0); expected.Add(first);
        if (!store.Load().DailyTasks.Select(t => t.Id).SequenceEqual(expected)) throw new Exception("Dropping at end failed.");
        Drag(7, 1, true);
        if (!store.Load().DailyTasks.Select(t => t.Id).SequenceEqual(expected)) throw new Exception("Canceled drag changed order.");
        Drag(7, 1);
        expected.RemoveAt(7); expected.Insert(1, first);
        var saved = store.Load().DailyTasks;
        if (!saved.Select(t => t.Id).SequenceEqual(expected) || !saved[1].Complete) throw new Exception("Dropping above row lost order or progress.");
    }

    private static async Task Shot(Window window, string directory, string name)
    {
        await Task.Delay(220); window.UpdateLayout();
        var bitmap = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96,96,PixelFormats.Pbgra32);
        bitmap.Render(window); var png=new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bitmap)); using var stream=File.Create(Path.Combine(directory,name+".png")); png.Save(stream);
    }
    private static void Capture(FrameworkElement element, string path)
    {
        element.UpdateLayout();
        var bitmap = new RenderTargetBitmap((int)element.ActualWidth, (int)element.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(element); var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bitmap)); using var stream = File.Create(path); png.Save(stream);
    }
}
