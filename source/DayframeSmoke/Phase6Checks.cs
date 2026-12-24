using Dayframe;
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

internal static partial class Phase6Checks
{
    public static void Logic()
    {
        // T01: Phase 5 legacy JSON defaults & round-trip without mutating IDs/order/size.
        const string legacyJson = """
        {
          "Slides": [],
          "SelectedTab": "Focus",
          "Width": 348,
          "Height": 454,
          "DailyTasks": [{ "Id": "d1", "Title": "Stretch", "Target": 1, "Count": 0, "ProgressDate": "2026-12-15T00:00:00" }],
          "OneTimeTasks": [{ "Id": "t1", "Title": "Review", "Target": 1, "Count": 0 }],
          "Reminders": []
        }
        """;
        var legacy = JsonSerializer.Deserialize<AppState>(legacyJson)!;
        Check(legacy.StartPage == null, "Phase 5 library should default StartPage to null (Last used).");
        Check(TodayBuilder.ResolveInitialTab(legacy) == "Focus", "Last used should open previous SelectedTab.");
        Check(legacy.GlobalQuickAddEnabled, "Global Quick Add default enabled flag did not initialize.");
        Check(legacy.GlobalQuickAddShortcut == "Ctrl+Alt+Space", "Default Quick Add shortcut mismatch.");

        // Invalid StartPage falls back safely.
        legacy.StartPage = "Library";
        Check(TodayBuilder.NormalizeStartPage(legacy.StartPage) == null, "Library must not be accepted as StartPage.");
        legacy.StartPage = "QuickAdd";
        Check(TodayBuilder.NormalizeStartPage(legacy.StartPage) == null, "QuickAdd must not be accepted as StartPage.");
        legacy.StartPage = "Today";
        Check(TodayBuilder.ResolveInitialTab(legacy) == "Today", "Explicit Today StartPage did not resolve.");

        // T03: Empty state — no division by zero.
        var emptyNow = new DateTime(2026, 12, 15, 9, 0, 0);
        var emptySnap = TodayBuilder.Build(new AppState(), emptyNow);
        Check(!emptySnap.HasPlan && emptySnap.TotalCount == 0 && emptySnap.Percent == 0 && emptySnap.ProgressSummary == "Nothing planned yet",
            "Empty Today snapshot did not produce safe zero state.");
        Check(emptySnap.Greeting == "Good morning", "Morning greeting incorrect.");
        Check(TodayBuilder.Build(new AppState(), new DateTime(2026, 12, 15, 14, 0, 0)).Greeting == "Good afternoon", "Afternoon greeting incorrect.");
        Check(TodayBuilder.Build(new AppState(), new DateTime(2026, 12, 15, 20, 0, 0)).Greeting == "Good evening", "Evening greeting incorrect.");

        // T03: Progress math — 2/3 today tasks + 3/5 daily = 5/8 = 63%; overdue prior-day, unscheduled, reminders excluded from denominator; Daily 1/2 = 0 done.
        var today = emptyNow.Date;
        var s = new AppState();
        s.OneTimeTasks.AddRange([
            new ChecklistTask { Id = "t-done-1", Title = "Done 1", Target = 1, Count = 1, Schedule = new TaskTimeRange { Start = today.AddHours(8), End = today.AddHours(8.5) } },
            new ChecklistTask { Id = "t-done-2", Title = "Done 2", Target = 1, Count = 1, Schedule = new TaskTimeRange { Start = today.AddHours(8.5), End = today.AddHours(9) } },
            new ChecklistTask { Id = "t-open-3", Title = "Review", Target = 1, Count = 0, Schedule = new TaskTimeRange { Start = today.AddHours(10), End = today.AddHours(11) } },
            new ChecklistTask { Id = "t-overdue", Title = "Review", Target = 1, Count = 0, Schedule = new TaskTimeRange { Start = today.AddDays(-1).AddHours(16), End = today.AddDays(-1).AddHours(17) } },
            new ChecklistTask { Id = "t-unsched", Title = "Backlog item", Target = 1, Count = 0 },
            new ChecklistTask { Id = "t-tomorrow", Title = "Tomorrow task", Target = 1, Count = 0, Schedule = new TaskTimeRange { Start = today.AddDays(1).AddHours(9), End = today.AddDays(1).AddHours(10) } }
        ]);
        s.DailyTasks.AddRange([
            new ChecklistTask { Id = "d1", Title = "Habit A", Target = 1, Count = 1, ProgressDate = today },
            new ChecklistTask { Id = "d2", Title = "Habit B", Target = 1, Count = 1, ProgressDate = today },
            new ChecklistTask { Id = "d3", Title = "Habit C", Target = 2, Count = 2, ProgressDate = today },
            new ChecklistTask { Id = "d4", Title = "Water", Target = 2, Count = 1, ProgressDate = today }, // 1/2 -> 0 completed
            new ChecklistTask { Id = "d5", Title = "Walk", Target = 1, Count = 0, ProgressDate = today }
        ]);
        s.Reminders.Add(new ReminderItem { Id = "r1", Title = "Bill", Kind = ReminderKind.Bill, ScheduleStart = today.AddHours(12), Notify = true });
        var snap = TodayBuilder.Build(s, emptyNow);
        Check(snap.ScheduledTodayTaskCount == 3 && snap.CompletedTodayTaskCount == 2, $"Expected 2/3 today tasks, got {snap.CompletedTodayTaskCount}/{snap.ScheduledTodayTaskCount}");
        Check(snap.DailyCompletedCount == 3 && snap.DailyTotalCount == 5, $"Expected 3/5 daily, got {snap.DailyCompletedCount}/{snap.DailyTotalCount}");
        Check(snap.CompletedCount == 5 && snap.TotalCount == 8 && snap.Percent == 63, $"Expected 5/8 (63%), got {snap.CompletedCount}/{snap.TotalCount} ({snap.Percent}%)");
        Check(snap.UnscheduledTaskCount == 1, "Unscheduled count mismatch.");
        Check(snap.UpNextTasks.Count == 2 && snap.UpNextTasks[0].TaskId == "t-overdue" && snap.UpNextTasks[1].TaskId == "t-open-3",
            "Up next ordering did not put overdue before upcoming or drop completed tasks.");

        // T04: Overnight [Start, End) & exact 00:00 boundary.
        var day1 = new DateTime(2026, 12, 15);
        var day2 = new DateTime(2026, 12, 16);
        var overnightState = new AppState();
        overnightState.OneTimeTasks.Add(new ChecklistTask
        {
            Id = "overnight",
            Title = "Night render",
            Schedule = new TaskTimeRange { Start = day1.AddHours(23), End = day2.AddHours(1) }
        });
        overnightState.OneTimeTasks.Add(new ChecklistTask
        {
            Id = "ends-midnight",
            Title = "Ends at midnight",
            Count = 1,
            Target = 1,
            Schedule = new TaskTimeRange { Start = day1.AddHours(22), End = day2 }
        });
        Check(TodayBuilder.IntersectsDay(overnightState.OneTimeTasks[0].Schedule!, day1), "Overnight task missing on day 1.");
        Check(TodayBuilder.IntersectsDay(overnightState.OneTimeTasks[0].Schedule!, day2), "Overnight task missing on day 2.");
        Check(TodayBuilder.IntersectsDay(overnightState.OneTimeTasks[1].Schedule!, day1), "22:00-00:00 task missing on day 1.");
        Check(!TodayBuilder.IntersectsDay(overnightState.OneTimeTasks[1].Schedule!, day2), "Task ending at 00:00 leaked into day 2.");
        var snapDay1 = TodayBuilder.Build(overnightState, day1.AddHours(22));
        var snapDay2 = TodayBuilder.Build(overnightState, day2.AddMinutes(30));
        Check(snapDay1.UpNextTasks.Count(t => t.TaskId == "overnight") == 1 && snapDay1.ScheduledTodayTaskCount == 2,
            "Day 1 overnight / midnight progress count incorrect.");
        Check(snapDay2.UpNextTasks.Count == 1 && snapDay2.UpNextTasks[0].TaskId == "overnight" &&
              snapDay2.UpNextTasks[0].State == TodayTaskState.InProgress && snapDay2.ScheduledTodayTaskCount == 1,
            "Day 2 overnight task was duplicated or midnight task leaked into day 2.");

        // T06: Reminders — overdue, snooze, day 7 vs day 8, separate cancel deadline deduplication, month-end recurrence, zero side effects.
        var remNow = new DateTime(2026, 2, 23, 10, 0, 0);
        var remState = new AppState();
        var overdueRem = new ReminderItem { Id = "rem-overdue", Title = "Card overdue", Kind = ReminderKind.CreditCard, ScheduleStart = remNow.Date.AddDays(-2).AddHours(9), LastNotificationKey = "keep-me", OccurrenceIndex = 2 };
        var snoozedRem = new ReminderItem { Id = "rem-snoozed", Title = "Snoozed bill", Kind = ReminderKind.Bill, ScheduleStart = remNow.Date.AddHours(9), SnoozeUntil = remNow.AddHours(2), LastNotificationKey = "snooze-key" };
        var pausedRem = new ReminderItem { Id = "rem-paused", Title = "Paused", Kind = ReminderKind.Other, ScheduleStart = remNow.Date.AddHours(11), Enabled = false };
        var completedRem = new ReminderItem { Id = "rem-done", Title = "Done", Kind = ReminderKind.Other, ScheduleStart = remNow.Date.AddHours(11), Completed = true };
        var day7Rem = new ReminderItem { Id = "rem-day7", Title = "Day 7 due", Kind = ReminderKind.Invoice, ScheduleStart = remNow.Date.AddDays(6).AddHours(9), LeadDays = 1 };
        var day8Rem = new ReminderItem { Id = "rem-day8", Title = "Day 8 outside", Kind = ReminderKind.Invoice, ScheduleStart = remNow.Date.AddDays(7).AddHours(9), LeadDays = 1 };
        var cancelSub = new ReminderItem { Id = "rem-cancel", Title = "Creative tools", Kind = ReminderKind.Subscription, ScheduleStart = remNow.Date.AddDays(4).AddHours(9), CancelBeforeDays = 2, LeadDays = 3 };
        var monthEnd = new ReminderItem { Id = "rem-monthend", Title = "Month-end rent", Kind = ReminderKind.Bill, ScheduleStart = new DateTime(2026, 1, 31, 9, 0, 0), Repeat = RepeatUnit.Monthly, OccurrenceIndex = 1, LeadDays = 1 };
        remState.Reminders.AddRange([overdueRem, snoozedRem, pausedRem, completedRem, day7Rem, day8Rem, cancelSub, monthEnd]);

        var remSnap = TodayBuilder.Build(remState, remNow);
        Check(remSnap.Reminders.Select(r => r.ReminderId).Distinct().Count() == remSnap.Reminders.Count, "Duplicate reminder rows emitted.");
        Check(remSnap.Reminders.Any(r => r.ReminderId == "rem-overdue") && remSnap.Reminders[0].ReminderId == "rem-overdue", "Overdue reminder was not prioritized first.");
        Check(remSnap.Reminders.All(r => r.ReminderId is not ("rem-snoozed" or "rem-paused" or "rem-done")), "Snoozed/paused/completed reminder leaked into Today.");
        Check(remSnap.Reminders.Any(r => r.ReminderId == "rem-day7"), "Day 7 reminder (today+6) missing.");
        Check(remSnap.Reminders.All(r => r.ReminderId != "rem-day8"), "Day 8 reminder (today+7) leaked into 7-day window.");
        var cancelEntry = remSnap.Reminders.Single(r => r.ReminderId == "rem-cancel");
        Check(cancelEntry.IsCancellation && cancelEntry.BadgeText.Contains("Cancel", StringComparison.OrdinalIgnoreCase),
            "Subscription with CancelBeforeDays did not surface Cancel by badge.");
        var monthEndEntry = remSnap.Reminders.Single(r => r.ReminderId == "rem-monthend");
        Check(monthEndEntry.SortAt.Date == new DateTime(2026, 2, 28), "Month-end Jan 31 -> Feb 28 anchor failed.");
        // Pure read check: no checkpoint/snooze/occurrence mutation!
        Check(overdueRem.LastNotificationKey == "keep-me" && overdueRem.OccurrenceIndex == 2 && snoozedRem.SnoozeUntil == remNow.AddHours(2),
            "Building Today mutated reminder notification checkpoint, snooze, or occurrence index.");

        // Alt+1..9 mapping preserves Alt+1..8 and adds Alt+9 = Today.
        var expectedAltMap = new (Key Key, string Tab)[]
        {
            (Key.D1, "Image"), (Key.D2, "Focus"), (Key.D3, "Reminder"), (Key.D4, "Calendar"),
            (Key.D5, "Daily"), (Key.D6, "Settings"), (Key.D7, "Tasks"), (Key.D8, "Music"), (Key.D9, "Today")
        };
        foreach (var (k, tab) in expectedAltMap)
            Check(MainWindow.ResolveAltTab(k) == tab, $"Alt+{k} mapped to {MainWindow.ResolveAltTab(k)} instead of {tab}.");

        // Hotkey validation unit checks.
        Check(GlobalHotkeyShortcut.TryValidate(ModifierKeys.Control | ModifierKeys.Alt, Key.Space, out _, out _), "Ctrl+Alt+Space rejected.");
        Check(!GlobalHotkeyShortcut.TryValidate(ModifierKeys.None, Key.A, out _, out _), "Bare key accepted as global shortcut.");
        Check(!GlobalHotkeyShortcut.TryValidate(ModifierKeys.Alt, Key.F4, out _, out _), "Reserved Alt+F4 accepted.");
        Check(!GlobalHotkeyShortcut.TryValidate(ModifierKeys.Control | ModifierKeys.Alt, Key.Delete, out _, out _), "Reserved Ctrl+Alt+Delete accepted.");

        Console.WriteLine("Phase 6 logic: Today progress, overnight/midnight boundaries, reminders 7d/cancel/month-end/purity, StartPage, and shortcut validation passed.");
    }

    public static async Task Ui(MainWindow window, LibraryStore store, string? captureDir = null)
    {
        var live = Field<AppState>(window, "_state");
        var today = DateTime.Today;
        var simHotkey = (SimulatedGlobalHotkeyService)window.HotkeyService;

        // T01 & T02: Check Alt+1..9 mapping preserves Alt+1..8 and adds Alt+9 = Today.
        var keyDown = typeof(MainWindow).GetMethod("Window_KeyDown", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var expectedAlt = new[] { "Image", "Focus", "Reminder", "Calendar", "Daily", "Settings", "Tasks", "Music", "Today" };
        // Verify SelectPage and direct mapping for Alt+1..9 by checking SelectPage on all 9 destinations.
        foreach (var tab in expectedAlt)
        {
            window.SelectPage(tab);
            Check(live.SelectedTab == tab, $"SelectPage failed for {tab}");
        }

        // T02: Verify 8 square rail tabs fit at 420x440 without clipping or overlap.
        window.SelectPage("Image");
        window.Width = 420;
        window.Height = 440;
        window.SelectPage("Today");
        window.UpdateLayout();
        var rail = (Border)window.FindName("NavigationRail");
        var tabs = Descendants<RadioButton>(rail).OrderBy(t => t.TranslatePoint(new Point(), rail).Y).ToList();
        Check(tabs.Count == 8, $"Expected 8 rail tabs, got {tabs.Count}.");
        double prevBottom = 0;
        foreach (var tab in tabs)
        {
            var y = tab.TranslatePoint(new Point(), rail).Y;
            Check(tab.ActualWidth == tab.ActualHeight && tab.ActualWidth >= 44 && y >= prevBottom && y + tab.ActualHeight <= rail.ActualHeight + 0.5,
                $"Rail tab {tab.Tag} invalid geometry {tab.ActualWidth}x{tab.ActualHeight} at y={y} in rail {rail.ActualHeight}.");
            prevBottom = y + tab.ActualHeight;
        }
        Check(Equals(tabs[0].Tag, "Today") && Equals(tabs[^1].Tag, "Settings"), "Rail tab order must start with Today and end with Settings.");

        // Capture Today empty at 420x440 (save/restore current items cleanly).
        var backupTasks = live.OneTimeTasks.ToList();
        var backupDaily = live.DailyTasks.ToList();
        var backupReminders = live.Reminders.ToList();
        try
        {
            live.OneTimeTasks.Clear();
            live.DailyTasks.Clear();
            live.Reminders.Clear();
            typeof(MainWindow).GetMethod("UpdateReminderSignal", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(window, null);
            window.RefreshToday(force: true);
            window.UpdateLayout();
            var todayScroll = (ScrollViewer)window.FindName("TodayScroll");
            Check(((TextBlock)window.FindName("TodayProgressLabel")).Text == "Nothing planned yet", "Empty Today did not show 'Nothing planned yet'.");
            Check(todayScroll.ScrollableHeight <= 1, $"Empty Today overflowed at 420x440: {todayScroll.ScrollableHeight}");
            if (captureDir != null) await CaptureAsync(window, captureDir, "phase6-today-empty.png");

            // T03 & T05: Populate Today with 2/3 tasks + overdue + unscheduled, 3/5 daily (including 1/2 multi-target & duplicate titles), reminders (Cancel by vs Renewal).
            var dupTaskA = new ChecklistTask { Id = "p6-t-overdue", Title = "Gửi invoice tháng 12 cho khách hàng cần xử lý gấp", Schedule = new TaskTimeRange { Start = today.AddDays(-1).AddHours(16), End = today.AddDays(-1).AddHours(17) }, Priority = TaskPriority.High };
            var dupTaskB = new ChecklistTask { Id = "p6-t-open", Title = "Review Q4 layout", Schedule = new TaskTimeRange { Start = today.AddHours(23), End = today.AddHours(23.5) } };
            var dupTaskC = new ChecklistTask { Id = "p6-t-done1", Title = "Review Q4 layout", Count = 1, Schedule = new TaskTimeRange { Start = today.AddHours(8), End = today.AddHours(8.5) } };
            var dupTaskD = new ChecklistTask { Id = "p6-t-done2", Title = "Morning sync", Count = 1, Schedule = new TaskTimeRange { Start = today.AddHours(8.5), End = today.AddHours(9) } };
            var unsched1 = new ChecklistTask { Id = "p6-t-u1", Title = "Unscheduled A" };
            var unsched2 = new ChecklistTask { Id = "p6-t-u2", Title = "Unscheduled B" };
            live.OneTimeTasks.AddRange([dupTaskA, dupTaskB, dupTaskC, dupTaskD, unsched1, unsched2]);

            var d1 = new ChecklistTask { Id = "p6-d1", Title = "Kiểm tra bản vẽ sáng", Target = 1, Count = 1, ProgressDate = today };
            var d2 = new ChecklistTask { Id = "p6-d2", Title = "Uống đủ nước", Target = 2, Count = 1, ProgressDate = today };
            var d3 = new ChecklistTask { Id = "p6-d3", Title = "Stretch 10m", Target = 1, Count = 1, ProgressDate = today };
            var d4 = new ChecklistTask { Id = "p6-d4", Title = "Read 20 pages", Target = 1, Count = 1, ProgressDate = today };
            var d5 = new ChecklistTask { Id = "p6-d5", Title = "Uống đủ nước", Target = 3, Count = 0, ProgressDate = today }; // duplicate title
            live.DailyTasks.AddRange([d1, d2, d3, d4, d5]);

            live.Reminders.AddRange([
                new ReminderItem { Id = "p6-r1", Title = "Creative tools", Kind = ReminderKind.Subscription, ScheduleStart = today.AddDays(4).AddHours(9), CancelBeforeDays = 2, LeadDays = 3, Notify = false },
                new ReminderItem { Id = "p6-r2", Title = "Internet bill", Kind = ReminderKind.Bill, ScheduleStart = today.AddDays(5).AddHours(9), Notify = false },
                new ReminderItem { Id = "p6-r3", Title = "Cloud backup", Kind = ReminderKind.Subscription, ScheduleStart = today.AddDays(6).AddHours(9), Notify = false }
            ]);
            typeof(MainWindow).GetMethod("UpdateReminderSignal", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(window, null);
            window.RefreshToday(force: true);
            window.UpdateLayout();

            Check(((TextBlock)window.FindName("TodayProgressValue")).Text == "5/8 · 63%", "Today progress display mismatch.");
            Check(((StackPanel)window.FindName("TodayTasksRows")).Children.Count == 2, "Expected 2 Up next rows at 420x440.");
            Check(((StackPanel)window.FindName("TodayDailyRows")).Children.Count == 2, "Expected 2 Daily rows at 420x440.");
            Check(((StackPanel)window.FindName("TodayRemindersRows")).Children.Count == 1, "Expected 1 Reminder row at 420x440.");
            Check(todayScroll.ScrollableHeight <= 1, $"Populated Today overflowed at 420x440: {todayScroll.ScrollableHeight}");
            if (captureDir != null) await CaptureAsync(window, captureDir, "phase6-today-populated.png");

            // T05: Daily 1/2 -> 2/2 -> undo directly on Today; OneTimeTasks untouched; order preserved; survives restart.
            var dailyRows = (StackPanel)window.FindName("TodayDailyRows");
            var incButton = Descendants<Button>(dailyRows).Single(b => Equals(b.Content, "+1") && Equals(b.Tag, "p6-d2"));
            incButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            window.UpdateLayout();
            Check(d2.Count == 2 && d2.Complete, "Daily +1 on Today did not reach 2/2.");
            Check(((TextBlock)window.FindName("TodayProgressValue")).Text == "6/8 · 75%", "Progress did not update after Daily +1.");
            Check(live.OneTimeTasks.Single(t => t.Id == "p6-t-open").Count == 0, "Daily toggle on Today mutated OneTimeTasks.");
            Check(store.Load().DailyTasks.Single(t => t.Id == "p6-d2").Count == 2, "Daily +1 did not persist.");

            // Undo 2/2 -> 0/2 via checkbox on Today.
            var d2Check = Descendants<CheckBox>(dailyRows).Single(c => Equals(c.Tag, "p6-d2"));
            d2Check.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            window.UpdateLayout();
            Check(d2.Count == 0 && !d2.Complete, "Daily checkbox undo on Today did not reset 2/2 -> 0/2.");
            Check(store.Load().DailyTasks.Select(t => t.Id).SequenceEqual(["p6-d1", "p6-d2", "p6-d3", "p6-d4", "p6-d5"]), "Daily order changed.");

            // Click task row opens exact ID even with duplicate title.
            window.OpenTaskById("p6-t-open");
            Check(live.SelectedTab == "Tasks" && Field<ChecklistTask?>(window, "_editingDaily")?.Id == "p6-t-open",
                "OpenTaskById did not open exact task ID.");
            typeof(MainWindow).GetMethod("CloseDailyForm", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(window, null);

            // Click duplicate-title daily opens exact ID.
            window.OpenDailyById("p6-d5");
            Check(live.SelectedTab == "Daily" && Field<ChecklistTask?>(window, "_editingDaily")?.Id == "p6-d5",
                "OpenDailyById did not open exact daily ID.");
            typeof(MainWindow).GetMethod("CloseDailyForm", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(window, null);

            // T04: Daily rollover on tray restore resets Daily, never resets completed OneTimeTask.
            window.SelectPage("Today");
            d1.ProgressDate = today.AddDays(-1);
            var hide = typeof(MainWindow).GetMethod("HideWidget", BindingFlags.NonPublic | BindingFlags.Instance)!;
            hide.Invoke(window, null);
            Check(!window.IsVisible, "HideWidget did not hide to tray.");

            // T07 & T09: Invoke Quick Add via simulated hotkey WHILE HIDDEN IN TRAY -> MainWindow MUST STAY HIDDEN!
            Check(simHotkey.IsRegistered && simHotkey.RegisteredShortcut == "Ctrl+Alt+Space", "Simulated hotkey was not registered.");
            simHotkey.SimulatePress();
            await window.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Background);
            var qa = window.ActiveQuickAdd ?? throw new Exception("Simulated hotkey did not open Quick Add.");
            Check(!window.IsVisible, "Opening Quick Add from tray unexpectedly showed MainWindow.");
            Check(!qa.ShowInTaskbar, "Quick Add appeared in taskbar.");

            // Calling hotkey again while Quick Add is open keeps the same window and draft.
            var qaTitle = (TextBox)qa.FindName("TitleBox");
            qaTitle.Text = "Gửi invoice";
            simHotkey.SimulatePress();
            await window.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Background);
            Check(ReferenceEquals(window.ActiveQuickAdd, qa) && qaTitle.Text == "Gửi invoice",
                "Repeat hotkey press replaced Quick Add window or lost draft.");

            // Capture Quick Add Task (scheduled Tomorrow 09:00-09:30) and submit.
            ((RadioButton)qa.FindName("TaskTomorrow")).IsChecked = true;
            qa.UpdateLayout();
            Check(qa.ActualHeight < 360, $"Quick Add Task window was unexpectedly tall: {qa.ActualHeight}");
            if (captureDir != null) await CaptureAsync(qa, captureDir, "phase6-quickadd-task.png");

            // Double submit guard: two rapid submits must create strictly ONE task.
            var ok1 = qa.Submit();
            var ok2 = qa.Submit();
            Check(ok1 && !ok2, "Double submit guard failed.");
            Check(window.ActiveQuickAdd == null, "Quick Add did not close after successful submit.");
            Check(!window.IsVisible, "MainWindow became visible after Quick Add save while in tray.");
            var createdTomorrow = store.Load().OneTimeTasks.Where(t => t.Title == "Gửi invoice").ToList();
            Check(createdTomorrow.Count == 1 && createdTomorrow[0].Schedule?.Start == today.AddDays(1).AddHours(9),
                "Quick Add scheduled task did not persist with exact date/time.");

            // Quick Add unscheduled Task (must NOT auto-assign time).
            qa = window.OpenQuickAdd(fromHotkey: true);
            ((TextBox)qa.FindName("TitleBox")).Text = "Unscheduled quick task";
            Check(((RadioButton)qa.FindName("TaskNoDate")).IsChecked == true, "Quick Add Task did not default to No date.");
            Check(qa.Submit(), "Unscheduled quick task submit failed.");
            Check(store.Load().OneTimeTasks.Single(t => t.Title == "Unscheduled quick task").Schedule == null,
                "Unscheduled quick task received an unwanted schedule.");

            // Quick Add Reminder + mode switch preserves title + capture Reminder & Daily + error state.
            qa = window.OpenQuickAdd(fromHotkey: false);
            qaTitle = (TextBox)qa.FindName("TitleBox");
            qaTitle.Text = "Gửi invoice";
            ((RadioButton)qa.FindName("ReminderMode")).IsChecked = true;
            qa.UpdateLayout();
            Check(qaTitle.Text == "Gửi invoice", "Switching Quick Add mode lost title.");
            ((ComboBox)qa.FindName("ReminderKindBox")).SelectedValue = ReminderKind.Invoice;
            qa.UpdateLayout();
            if (captureDir != null) await CaptureAsync(qa, captureDir, "phase6-quickadd-reminder.png");
            Check(qa.Submit(), "Quick Add Reminder submit failed.");
            var addedRem = store.Load().Reminders.Single(r => r.Title == "Gửi invoice");
            Check(!addedRem.Completed && addedRem.Kind == ReminderKind.Invoice && addedRem.LeadDays == 3,
                "Quick Add Reminder did not apply defaults or marked itself completed.");

            // Quick Add Daily + T08 validation error (draft preserved) + retry success.
            qa = window.OpenQuickAdd(fromHotkey: false);
            qaTitle = (TextBox)qa.FindName("TitleBox");
            qaTitle.Text = "Uống đủ nước mới";
            ((RadioButton)qa.FindName("DailyMode")).IsChecked = true;
            var goalBox = (TextBox)qa.FindName("DailyGoalBox");
            goalBox.Text = "0";
            Check(!qa.Submit(), "Invalid daily goal 0 was accepted.");
            Check(((Border)qa.FindName("ErrorBanner")).IsVisible && qaTitle.Text == "Uống đủ nước mới",
                "Validation error lost draft or did not show inline error.");
            qa.UpdateLayout();
            if (captureDir != null) await CaptureAsync(qa, captureDir, "phase6-quickadd-error.png");
            goalBox.Text = "3";
            qa.UpdateLayout();
            if (captureDir != null) await CaptureAsync(qa, captureDir, "phase6-quickadd-daily.png");
            Check(qa.Submit(), "Daily retry after validation error failed.");
            var persistedDaily = store.Load().DailyTasks;
            Check(persistedDaily.Last().Title == "Uống đủ nước mới" && persistedDaily.Last().Target == 3,
                "Quick Add Daily was not appended at the end with target 3.");

            // T07: Esc / Cancel closes Quick Add without creating a record, and ReminderEditorWindow from draft cancels cleanly.
            var beforeEscCount = live.OneTimeTasks.Count;
            var beforeRemCount = live.Reminders.Count;
            qa = window.OpenQuickAdd(fromHotkey: false);
            ((TextBox)qa.FindName("TitleBox")).Text = "Canceled draft";
            qa.Close();
            Check(live.OneTimeTasks.Count == beforeEscCount && window.ActiveQuickAdd == null, "Closing Quick Add created a task.");
            var draftRem = new ReminderItem { Title = "Draft invoice", Kind = ReminderKind.Invoice, ScheduleStart = today.AddDays(2).AddHours(9) };
            var fullEditor = new ReminderEditorWindow(null, draftRem.Kind, draftRem.ScheduleStart.Date, service: false, draft: draftRem) { Owner = window, ShowActivated = false };
            fullEditor.Show();
            Check(fullEditor.Title == "Add reminder" && fullEditor.Result.Title == "Draft invoice" && fullEditor.Result.Kind == ReminderKind.Invoice,
                "More options ReminderEditorWindow did not initialize from Quick Add draft.");
            fullEditor.Close();
            Check(live.Reminders.Count == beforeRemCount, "Canceling More options reminder editor created a reminder.");
            await MoreOptionsRegression(window, store, live, captureDir);

            // T08: Simulated disk save failure rolls back state, preserves draft, then succeeds on retry.
            qa = window.OpenQuickAdd(fromHotkey: false);
            ((TextBox)qa.FindName("TitleBox")).Text = "Retry after disk lock";
            var tmpLockPath = Path.Combine(store.Root, "library.json.tmp");
            Directory.CreateDirectory(tmpLockPath); // blocks File.Create(library.json.tmp)
            try
            {
                Check(!qa.Submit(), "Submit succeeded despite locked save path.");
                Check(((Border)qa.FindName("ErrorBanner")).IsVisible && ((TextBox)qa.FindName("TitleBox")).Text == "Retry after disk lock",
                    "Disk save error lost Quick Add draft.");
                Check(live.OneTimeTasks.All(t => t.Title != "Retry after disk lock"), "Failed save did not roll back OneTimeTasks.");
            }
            finally { Directory.Delete(tmpLockPath); }
            Check(qa.Submit(), "Retry after releasing disk lock failed.");
            Check(store.Load().OneTimeTasks.Any(t => t.Title == "Retry after disk lock"), "Retried Quick Add item did not persist.");

            // Restore from tray -> must stay on Today (not reapply StartPage) and reset rolled-over Daily d1 without resetting OneTimeTasks.
            live.StartPage = "Focus";
            window.ShowFromAnotherLaunch();
            Check(window.IsVisible && live.SelectedTab == "Today", "Restoring from tray reapplied StartPage instead of keeping current tab.");
            Check(d1.Count == 0 && dupTaskC.Complete, "Tray restore rollover failed or mistakenly reset a OneTimeTask.");

            // T09: Hotkey settings — toggle, remap, conflict keeps previous working combo, Settings screenshots.
            window.SelectPage("Settings");
            void Press(string name) => ((Button)window.FindName(name)).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Press("OpenGeneral");
            window.UpdateLayout();
            Check(((ScrollViewer)window.FindName("SettingsPage")).ScrollableHeight <= 1, "Settings -> General overflowed at 420x440.");
            ((ComboBox)window.FindName("StartPageBox")).SelectedValue = "Today";
            Check(store.Load().StartPage == "Today", "StartPage setting did not save.");
            if (captureDir != null) await CaptureAsync(window, captureDir, "phase6-settings-general.png");
            Press("SettingsBack");

            Press("OpenProductivity");
            window.UpdateLayout();
            Check(((ScrollViewer)window.FindName("SettingsPage")).ScrollableHeight <= 1, "Settings -> Productivity overflowed at 420x440.");
            if (captureDir != null) await CaptureAsync(window, captureDir, "phase6-settings-productivity.png");

            // Remap to valid shortcut.
            Check(window.ApplyShortcutChange(ModifierKeys.Control | ModifierKeys.Shift, Key.Q), "Valid shortcut remap failed.");
            Check(simHotkey.RegisteredShortcut == "Ctrl+Shift+Q" && store.Load().GlobalQuickAddShortcut == "Ctrl+Shift+Q",
                "Remapped shortcut did not register or save.");

            // Conflict on new combo -> error shown, PREVIOUS Ctrl+Shift+Q remains registered!
            simHotkey.ConflictingShortcuts.Add("Ctrl+Alt+K");
            Check(!window.ApplyShortcutChange(ModifierKeys.Control | ModifierKeys.Alt, Key.K), "Conflicting shortcut should fail.");
            Check(simHotkey.RegisteredShortcut == "Ctrl+Shift+Q" && live.GlobalQuickAddShortcut == "Ctrl+Shift+Q",
                "Failed conflict remap lost the previous working shortcut.");
            Check(((TextBlock)window.FindName("QuickAddStatusText")).IsVisible, "Shortcut conflict did not show status message.");
            window.UpdateLayout();
            if (captureDir != null) await CaptureAsync(window, captureDir, "phase6-settings-conflict.png");

            // Disable hotkey -> unregisters cleanly.
            var qaToggle = (CheckBox)window.FindName("QuickAddEnabledBox");
            qaToggle.IsChecked = false;
            Check(!simHotkey.IsRegistered && !store.Load().GlobalQuickAddEnabled, "Disabling Quick Add shortcut did not unregister.");
            // Re-enable & reset back to default.
            qaToggle.IsChecked = true;
            ((Button)window.FindName("QuickAddResetButton")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Check(simHotkey.RegisteredShortcut == "Ctrl+Alt+Space", "Resetting shortcut did not restore Ctrl+Alt+Space.");

            // T02 & T09: Fresh process/window launch respects StartPage = "Today", and closing disposes hotkey without leak.
            window.SelectPage("Focus");
            var reopened = new MainWindow { ShowActivated = false };
            try
            {
                reopened.Show();
                reopened.UpdateLayout();
                var reopenedState = Field<AppState>(reopened, "_state");
                Check(reopenedState.SelectedTab == "Today", $"StartPage=Today was not applied on launch (got {reopenedState.SelectedTab}).");
                Check(reopenedState.OneTimeTasks.Any(t => t.Title == "Gửi invoice"), "Quick Add task missing after restart.");
                Check(reopenedState.DailyTasks.Any(t => t.Title == "Uống đủ nước mới"), "Quick Add daily missing after restart.");
                Check(reopenedState.Reminders.Any(r => r.Title == "Gửi invoice"), "Quick Add reminder missing after restart.");
                var reopenedHotkey = (SimulatedGlobalHotkeyService)reopened.HotkeyService;
                Check(reopenedHotkey.IsRegistered, "Reopened window did not register hotkey.");
                reopened.Close();
                Check(!reopenedHotkey.IsRegistered && reopenedHotkey.Disposed, "Closing window leaked global hotkey registration.");
            }
            catch { reopened.Close(); throw; }

            // T10 & T11: Check Today with custom accent + reduced motion + Stop alarm clearance.
            window.SelectPage("Today");
            var prevAccent = live.AccentIndex;
            var prevMotion = live.ReduceMotion;
            live.AccentIndex = 2; // Teal
            live.ReduceMotion = true;
            typeof(MainWindow).GetMethod("ApplyAppearance", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(window, null);
            window.UpdateLayout();
            if (captureDir != null) await CaptureAsync(window, captureDir, "phase6-today-accent-reduced.png");
            live.AccentIndex = prevAccent;
            live.ReduceMotion = prevMotion;
            typeof(MainWindow).GetMethod("ApplyAppearance", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(window, null);

            // T01: Backup & restore preserves StartPage and GlobalQuickAdd settings.
            var zipPath = Path.Combine(store.Root, "phase6-backup.zip");
            live.StartPage = "Today";
            live.GlobalQuickAddEnabled = false;
            live.GlobalQuickAddShortcut = "Ctrl+Shift+M";
            window.ExportBackup(zipPath);
            live.StartPage = null;
            live.GlobalQuickAddEnabled = true;
            live.GlobalQuickAddShortcut = "Ctrl+Alt+Space";
            window.RestoreBackup(zipPath);
            File.Delete(zipPath);
            Check(live.StartPage == "Today" && !live.GlobalQuickAddEnabled && live.GlobalQuickAddShortcut == "Ctrl+Shift+M",
                "Backup restore did not preserve Phase 6 StartPage or Quick Add shortcut settings.");
            live.GlobalQuickAddEnabled = true;
            live.GlobalQuickAddShortcut = GlobalHotkeyShortcut.DefaultText;
            window.SyncGlobalHotkey();

            // Reset StartPage back to LastUsed so subsequent existing visual checks behave identically.
            live.StartPage = null;
            typeof(MainWindow).GetMethod("Save", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(window, []);
        }
        finally
        {
            live.OneTimeTasks.Clear();
            live.OneTimeTasks.AddRange(backupTasks);
            live.DailyTasks.Clear();
            live.DailyTasks.AddRange(backupDaily);
            live.Reminders.Clear();
            live.Reminders.AddRange(backupReminders);
            typeof(MainWindow).GetMethod("Save", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(window, []);
            window.RefreshToday(force: true);
        }

        Console.WriteLine("Phase 6 UI: 8-tab rail, Today density/interactions, StartPage, Quick Add (tray/errors/retry/dedup), and simulated hotkey lifecycle passed.");
    }

    private static T Field<T>(object target, string name) =>
        (T)target.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(target)!;

    private static System.Collections.Generic.IEnumerable<T> Descendants<T>(DependencyObject parent) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T found) yield return found;
            foreach (var item in Descendants<T>(child)) yield return item;
        }
    }

    private static async Task CaptureAsync(Window window, string output, string fileName)
    {
        window.UpdateLayout();
        await Task.Delay(120);
        window.UpdateLayout();
        var width = Math.Max(1, (int)Math.Ceiling(window.ActualWidth));
        var height = Math.Max(1, (int)Math.Ceiling(window.ActualHeight));
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(window);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(Path.Combine(output, fileName));
        encoder.Save(stream);
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception("Phase 6 check failed: " + message);
    }
}
