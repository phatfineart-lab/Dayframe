using Dayframe;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

internal sealed class Phase8Ui(MainWindow window, AppState state, string library, string output)
{
    private static readonly DateOnly Today = new(2026, 12, 15);
    private const string Workout = "15-minute workout";
    private const string Water = "Drink water";
    private DateTime now = Today.ToDateTime(new TimeOnly(23, 59));
    private HabitView View => window.HabitPanel;
    private ScrollViewer ListViewport => View.IsMonth ? View.MonthScroll : View.WeekScroll;

    public static async Task Run(MainWindow window, LibraryStore store, string output)
    {
        Check(Path.GetFileName(store.Root).StartsWith("DayframeSmoke-", StringComparison.Ordinal),
            "Habit UI tests need a temporary library.");
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var state = (AppState)typeof(MainWindow).GetField("_state", flags)!.GetValue(window)!;
        var save = typeof(MainWindow).GetMethod("SaveOrThrow", flags)!;
        var test = new Phase8Ui(window, state, Path.Combine(store.Root, "library.json"), output);
        var tasks = state.DailyTasks;
        var reminders = state.Reminders;
        var clock = window.DailyClock;
        var original = (window.Width, window.Height, state.SelectedTab);
        var oneTime = JsonSerializer.Serialize(state.OneTimeTasks);
        try
        {
            window.Width = 420;
            window.Height = 440;
            window.DailyClock = () => test.now;
            state.DailyTasks = ConceptTasks();
            state.Reminders = [];
            window.SelectPage("Daily");
            window.UpdateLayout();
            save.Invoke(window, null); // Flush the tab preference before checking read-only navigation.
            await test.Concept();
            test.CheckIns();
            test.Removal();
            await test.EmptyAndLongLists();
            save.Invoke(window, null);
            test.QuickAddAtMidnight();
            test.CalendarBoundaries();
            Check(JsonSerializer.Serialize(state.OneTimeTasks) == oneTime, "Daily actions changed one-time tasks.");
        }
        finally
        {
            window.ActiveQuickAdd?.Close();
            window.DailyClock = clock;
            state.DailyTasks = tasks;
            state.Reminders = reminders;
            if (!window.IsVisible) window.ShowFromAnotherLaunch();
            window.Width = original.Width;
            window.Height = original.Height;
            window.SelectPage(original.SelectedTab);
            save.Invoke(window, null);
        }
        Console.WriteLine("Phase 8 UI: compact week, month and calendars, empty and long lists, Checklist, Today, deletion, save rollback and midnight Quick Add passed.");
    }

    private static List<ChecklistTask> ConceptTasks()
    {
        var tasks = new List<ChecklistTask>();
        void Add(string title, int target, int count, int[] done, params (int Day, int Count)[] partial)
        {
            var history = new HabitHistory { Start = new DateOnly(2026, 11, 1) };
            for (int day = 1; day <= 30; day++)
                if (tasks.Count == 0 ? day is >= 5 and <= 16 : (day + tasks.Count) % 4 != 0)
                    history.Days[new DateOnly(2026, 11, day)] = new HabitProgress(target, target);
            foreach (var day in done)
                history.Days[new DateOnly(2026, 12, day)] = new HabitProgress(target, target);
            foreach (var day in partial)
                history.Days[new DateOnly(2026, 12, day.Day)] = new HabitProgress(day.Count, target);
            tasks.Add(new ChecklistTask
            {
                Title = title, Target = target, Count = count, ProgressDate = Today.ToDateTime(TimeOnly.MinValue), Habit = history
            });
        }
        Add(Workout, 1, 1, [1, 2, 4, 6, 8, 9, 10, 11, 12, 13, 14]);
        Add(Water, 3, 2, [1, 2, 3, 4, 6, 7, 8, 10, 11, 12, 13, 14], (5, 1), (9, 2));
        Add("Read a chapter", 1, 1, [1, 2, 4, 5, 7, 8, 9, 11, 12, 13, 14]);
        Add("Create accounts", 2, 1, [1, 3, 5, 9, 11, 12, 14], (4, 1), (10, 1), (13, 1));
        Add("Walk outside", 1, 1, [2, 3, 4, 5, 9, 10, 13, 14]);
        Add("Write a journal entry", 1, 0, [1, 2, 3, 4, 6, 7, 9, 11, 12, 13]);
        return tasks;
    }

    private async Task Concept()
    {
        var placement = (window.Left, window.Top, window.Topmost);
        Check(window.ChecklistSwitch.IsChecked == true && window.DailyNew.IsVisible && window.DailyList.IsVisible &&
              window.DailySummary.Text.Contains("3 of 6 done"), "Daily did not open to the populated Checklist.");
        await Capture("checklist");
        var savedAt = File.GetLastWriteTimeUtc(library);
        var before = JsonSerializer.Serialize(state.DailyTasks);
        Week();
        CheckWeekDates();
        CheckRows();
        Expect(View, "Completed today", "3/6", "2 in progress", "Last 7 days", "Not yet");
        Expect(Row(Workout), "8-day streak");
        Expect(Row(Water), "5-day streak", "2/3");
        var descriptions = Visible<Grid>(Row(Water)).Where(c => c.ToolTip is string).Select(AutomationProperties.GetName).ToList();
        Check(descriptions.Count == 7 && descriptions.First().Contains("Dec 9, 2026") &&
              descriptions.Last().Contains("Dec 15, 2026 (today) · Partial · 2/3"), "Missing weekly cell dates or results.");
        await Capture("week");

        Click(window.HabitPeriodButton);
        Check(View.IsMonth && !View.MonthNext.IsEnabled, "Chart allowed a future month.");
        CheckRows();
        Expect(View, "December 2026");
        Expect(Row(Workout), "12/15", "80%");
        Expect(Row("Create accounts"), "7/15", "47%");
        Expect(Row("Write a journal entry"), "10/15", "67%");
        await Capture("month");
        Click(View.MonthPrevious);
        Expect(Row(Workout), "12/30", "40%");
        Click(Row(Workout));
        Expect(View, "November 2026", "12/30");
        Click(View.DetailNext);
        Back();
        Check(View.IsMonth && !View.IsDetail && !View.MonthPrevious.IsEnabled, "Back lost the original chart month.");
        Expect(View, "November 2026");
        Click(View.MonthTitle);
        Expect(View, "December 2026");
        Click(window.HabitPeriodButton);
        Check(!View.IsMonth, "Last 7 days did not return to the weekly table.");

        Click(Row(Workout));
        Check(View.IsDetail && !Day(16).IsEnabled, "Detail allowed a future result.");
        Expect(View, "Streak", "Best", "8 days", "12 days", "This month", "12/15", "Completed");
        CheckCalendar(31, 5, 1);
        await Capture("workout");
        Click(Day(1));
        PressDayKey(Key.Left);
        Check(HasDayFocus(30) && View.MonthLabel.Text == "November", "Left lost focus across a month boundary.");
        PressDayKey(Key.Right);
        Check(HasDayFocus(1) && View.MonthLabel.Text == "This month", "Right did not return to December.");
        PressDayKey(Key.Down);
        Check(HasDayFocus(8), "Down did not advance one week.");
        PressDayKey(Key.Down);
        PressDayKey(Key.Right);
        Check(HasDayFocus(15), "Arrow navigation entered a future date.");
        Click(Day(3));
        Check(View.SelectedDate.Text == "Thu, Dec 3" && View.SelectedResult.Text == "Missed" &&
              Day(3).IsTabStop && !Day(15).IsTabStop, "Selecting a past day did not update the calendar result.");
        Click(View.DetailPrevious);
        Check(!View.DetailPrevious.IsEnabled, "Calendar can navigate before tracking began.");
        Click(Day(30));
        CheckCalendar(30, 6, 6);
        Check(View.MonthLabel.Text == "November" && View.SelectedResult.Text == "Missed", "Wrong past month label or selection.");
        Expect(View, "12/30", "8 days", "12 days", "Nov 30");
        await Capture("six-rows");
        Back();
        Check(!View.IsDetail && !View.IsMonth, "Back did not restore the week.");
        Click(Row(Water));
        Expect(View, "5 days", "7 days", "Dec 15", "Partial", "2/3");
        await Capture("partial");
        Click(Day(5));
        Expect(View, "Dec 5", "Partial", "1/3");
        Back();
        Check(placement == (window.Left, window.Top, window.Topmost), "Habit navigation moved the window or changed pin.");
        Check(File.GetLastWriteTimeUtc(library) == savedAt && before == JsonSerializer.Serialize(state.DailyTasks),
            "Read-only habit navigation wrote to the library or modified progress.");
        Click(View.CheckInButton);
        Check(window.ChecklistSwitch.IsChecked == true && window.DailyList.IsVisible, "Check in did not open Checklist.");
    }

    private void CheckIns()
    {
        var id = state.DailyTasks[1].Id;
        bool Matches(FrameworkElement button) => button.DataContext is ChecklistTask task && task.Id == id;
        Button Plus() => Visible<Button>(window.DailyList).Single(b => Matches(b) && Equals(b.Content, "+1"));
        CheckBox Toggle() => Visible<CheckBox>(window.DailyList).Single(Matches);
        void Progress(int count, int streak)
        {
            var task = Saved().Single(t => t.Id == id);
            Check(task.Count == count && HabitTracker.Streaks(task, Today).Current == streak,
                $"Wrong persisted count or streak after check-in: expected {count}/3 and {streak} days.");
            Week();
            Expect(Row(Water), $"{streak}-day streak", $"{count}/3");
            window.ChecklistSwitch.IsChecked = true;
            window.UpdateLayout();
        }

        FailSave(() => Click(Plus()));
        Expect(window.DailyList, "2/3");
        Progress(2, 5);
        Click(Plus());
        Progress(3, 6);
        Click(Toggle());
        Progress(0, 5);
        Click(Plus());
        Click(Plus());

        window.SelectPage("Today");
        window.UpdateLayout();
        window.TodayDailyRows.BringIntoView();
        window.UpdateLayout();
        Button TodayPlus() => Visible<Button>(window.TodayDailyRows).Single(b => Equals(b.Tag, id) && Equals(b.Content, "+1"));
        CheckBox TodayToggle() => Visible<CheckBox>(window.TodayDailyRows).Single(b => Equals(b.Tag, id));
        FailSave(() => Click(TodayPlus()));
        Expect(window.TodayDailyRows, "2/3");
        Click(TodayPlus());
        Check(TodayToggle().IsChecked == true && Saved().Single(t => t.Id == id).Count == 3 && window.TodayDailyCount.Text == "4/6",
            "Today +1 did not mark the habit complete.");
        FailSave(() => Click(TodayToggle()));
        Check(TodayToggle().IsChecked == true, "Failed Today toggle left a stale checkbox.");
        Click(TodayToggle());
        Check(window.TodayDailyCount.Text == "3/6", "Today did not undo completion.");
        Click(window.TodayDailyViewAll);
        Check(window.ChecklistSwitch.IsChecked == true && Toggle().IsChecked == false, "Checklist did not follow Today.");
        Progress(0, 5);

        Click(Plus());
        Click(Plus());
        Click(Visible<Button>(window.DailyList).Single(b => Matches(b) && Equals(b.ToolTip, "Edit task")));
        window.DailyName.Text = "Water break";
        window.DailyTarget.Text = "1";
        FailSave(() => Click(window.DailyAdd));
        Check(window.DailyError.IsVisible && window.DailyName.Text == "Water break" && window.DailyTarget.Text == "1",
            "Failed edit lost the draft or hid the error.");
        Click(window.DailyAdd);
        var edited = Saved().Single(t => t.Id == id);
        Check(edited.Title == "Water break" && edited.Count == 1 && edited.Target == 1 &&
              HabitTracker.GetDay(edited, Today.AddDays(-1), Today).Target == 3, "Editing rewrote the past goal or lost today's limit.");
        FailSave(() => MoveWaterFirst(id));
        MoveWaterFirst(id);
        Check(Saved().First().Id == id, "Retry did not persist the reordered habit.");
        Week();
        CheckRows();
        Click(Row("Water break"));
        Click(Day(9));
        Expect(View, "Partial", "2/3");
        Back();
    }

    private void Removal()
    {
        window.ChecklistSwitch.IsChecked = true;
        var task = state.DailyTasks.First();
        var original = JsonSerializer.Serialize(state.DailyTasks);
        string prompt = "";
        window.DeleteTask(task, message => { prompt = message; return false; });
        Check(prompt.Contains(task.Title) && prompt.Contains("habit history") &&
              JsonSerializer.Serialize(state.DailyTasks) == original && JsonSerializer.Serialize(Saved()) == original,
            "Cancellation lost a habit or did not warn about its history.");
        FailSave(() => window.DeleteTask(task, _ => true));
        window.DeleteTask(task, _ => true);
        Check(Saved().Select(t => t.Id).SequenceEqual(state.DailyTasks.Select(t => t.Id)) &&
              Saved().Count == 5 && Saved().All(t => t.Id != task.Id), "Deleting one habit affected other tasks.");
        Check(window.TryAddDailyTask(task.Title, task.Target, out var replacement, out _) &&
              replacement!.Id != task.Id && replacement.Habit!.Days.Count == 0 && replacement.Count == 0 &&
              Saved().Single(t => t.Title == Workout).Habit!.Days.Count > 0, "Recreating a habit inherited or erased history.");
    }

    private void MoveWaterFirst(string id)
    {
        var grip = Visible<Thumb>(window.DailyList).Single(t => t.DataContext is ChecklistTask task && task.Id == id);
        var scroll = window.DailyScroll;
        var start = new Point(4, 4);
        var target = new Point(12, 2);
        var delta = scroll.TranslatePoint(target, grip) - start;
        grip.RaiseEvent(new DragStartedEventArgs(start.X, start.Y));
        grip.RaiseEvent(new DragDeltaEventArgs(delta.X, delta.Y));
        Check(window.TaskDropLine.IsVisible, "Checklist did not show the drag target.");
        var movement = scroll.PointToScreen(target) - grip.PointToScreen(start);
        grip.RaiseEvent(new DragCompletedEventArgs(movement.X, movement.Y, false));
        window.UpdateLayout();
    }

    private async Task EmptyAndLongLists()
    {
        window.SelectPage("Tasks");
        window.UpdateLayout();
        Check(!window.HabitsSwitch.IsVisible && !View.IsVisible, "One-time tasks exposed Habits.");
        state.DailyTasks.Clear();
        window.SelectPage("Daily");
        window.UpdateLayout();
        Week();
        Expect(View, "Add a daily task to start tracking.");
        await Capture("empty");
        Click(View.AddTaskButton);
        Check(window.DailyForm.IsVisible && window.DailyName.Text.Length == 0, "Empty state did not open the Daily form.");
        const string title = "Đọc sách và ghi lại những điều thú vị đã học được trong ngày hôm nay";
        window.DailyName.Text = title;
        window.DailyTarget.Text = "2";
        Click(window.DailyAdd);
        Week();
        var row = Row(title);
        var label = Visible<TextBlock>(row).Single(t => t.Text == title);
        Check(label.TextTrimming == TextTrimming.CharacterEllipsis && Equals(label.ToolTip, title),
            "Long habit title lost its ellipsis or tooltip.");
        await Capture("long-name");
        Click(row);
        Click(Day(14));
        Check(View.SelectedResult.Text == "Not tracked", "The day before creation was counted as a miss.");
        Check(View.UntrackedKey.IsVisible && Visible<Border>(Day(14)).Any(b => b.Name == "UntrackedDash") &&
              !Visible<Border>(Day(16)).Any(b => b.Name == "UntrackedDash"), "Untracked and future dates look identical.");
        await Capture("untracked");
        Back();
        Click(window.HabitPeriodButton);
        Expect(Row(title), "0/1", "0%");
        Check(!View.MonthPrevious.IsEnabled, "A new task counted days before tracking.");

        var late = new HabitHistory { Start = Today.AddDays(-3) };
        for (int i = 1; i <= 3; i++) late.Days[Today.AddDays(-i)] = new HabitProgress(1, 1);
        state.DailyTasks.Add(new ChecklistTask { Title = "Started Dec 12", ProgressDate = now.Date, Habit = late });
        var concept = ConceptTasks();
        state.DailyTasks.AddRange(concept);
        for (int i = 0; i < 8; i++)
            state.DailyTasks.Add(new ChecklistTask { Title = $"Habit {i + 1}", ProgressDate = now.Date, Habit = new HabitHistory { Start = Today } });
        var namesake = new ChecklistTask { Title = concept[^1].Title, ProgressDate = now.Date, Habit = new HabitHistory { Start = Today } };
        state.DailyTasks.Add(namesake);
        window.SelectPage("Daily");
        window.UpdateLayout();
        Week();
        await CheckScroll(namesake, "0/1");
        Click(window.HabitPeriodButton);
        Expect(Row("Started Dec 12"), "3/4", "75%");
        Click(View.MonthPrevious);
        Expect(Row(title), "—");
        Check(!Text(Row(title)).Contains("0%"), "Untracked month incorrectly showed zero percent.");
        await CheckScroll(concept[^1], "23/30");
    }

    private async Task CheckScroll(ChecklistTask task, string monthResult)
    {
        var list = ListViewport;
        var header = View.IsMonth ? (FrameworkElement)View.MonthTitle : View.WeekDays;
        var location = header.TranslatePoint(new Point(), View);
        Check(list.ScrollableHeight > 0 && list.ScrollableWidth <= 1, "Long habit lists must scroll vertically only.");
        RowById(task).BringIntoView();
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        window.UpdateLayout();
        var offset = list.VerticalOffset;
        Check(offset > 0 && header.TranslatePoint(new Point(), View) == location,
            $"Did not scroll to {task.Title} with the header fixed.");
        Click(Row(task));
        Check(View.IsDetail && View.MonthResult.Text == monthResult,
            "Scrolled row did not open its own history.");
        Back();
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        window.UpdateLayout();
        Check(ListViewport == list && Math.Abs(list.VerticalOffset - offset) <= 1 && Inside(RowById(task), list),
            "Back lost the original scroll position.");
    }

    private void QuickAddAtMidnight()
    {
        var count = state.DailyTasks.Count;
        Click(window.WorkspaceMinimize);
        Check(!window.IsVisible, "Minimize did not hide the widget.");
        var quick = window.OpenQuickAdd();
        quick.DailyMode.IsChecked = true;
        quick.TitleBox.Text = "Nghỉ ngơi";
        quick.DailyGoalBox.Text = "3";
        now = now.AddMinutes(1);
        FailSave(() => Check(!quick.Submit(), "Locked library accepted Quick Add."));
        Check(quick.ErrorBanner.IsVisible && quick.TitleBox.Text == "Nghỉ ngơi" && quick.DailyGoalBox.Text == "3",
            "Failed midnight Quick Add lost its draft.");
        Check(quick.Submit() && !window.IsVisible, "Retry failed or showed the hidden widget.");
        var saved = Saved();
        var added = saved.Last();
        Check(saved.Count == count + 1 && added.Title == "Nghỉ ngơi" && added.Target == 3 && added.Habit?.Start == Today.AddDays(1)
            && saved.All(t => t.ProgressDate == now.Date && t.Count == 0), "Midnight Quick Add did not reset or append exactly once.");
        var water = saved.Single(t => t.Title == Water);
        Check(water.Habit!.Days[Today] == new HabitProgress(2, 3) && saved.Single(t => t.Title == Workout).Habit!.Days[Today] == new HabitProgress(1, 1),
            "Quick Add rollover lost partial or completed progress.");
        window.ShowFromAnotherLaunch();
        window.SelectPage("Today");
        window.UpdateLayout();
        Check(window.TodayDailyCount.Text == $"0/{saved.Count}", "Tray restore left stale Daily progress on Today.");
    }

    private void CalendarBoundaries()
    {
        now = new DateTime(2027, 1, 1);
        window.SelectPage("Daily");
        window.UpdateLayout();
        Week();
        CheckWeekDates();
        var tick = typeof(MainWindow).GetMethod("TickReminders", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var previous = View.WeekSummary.Text;
        now = new DateTime(2027, 2, 28);
        FailSave(() => tick.Invoke(window, null));
        Check(View.WeekSummary.Text == previous, "Failed rollover advanced the chart without saving the day.");
        tick.Invoke(window, null);
        window.UpdateLayout();
        CheckWeekDates();
        Click(Row(Workout));
        CheckCalendar(28, 4, 0);
        Check(View.MonthResult.Text == "0/28" && View.SelectedResult.Text == "Not yet",
            "Timer did not advance the active week and detail to February.");
    }

    private void CheckWeekDates()
    {
        var labels = Visible<TextBlock>(View.WeekDays).ToList();
        Check(labels.Count == 7, "Expected seven consecutive weekly columns.");
        for (int i = 0; i < labels.Count; i++)
        {
            var date = now.AddDays(i - 6);
            var description = date.ToString("ddd, MMM d, yyyy", CultureInfo.InvariantCulture) + (i == 6 ? " (today)" : "");
            Check(labels[i].Text == date.Day.ToString() && Equals(labels[i].ToolTip, description) &&
                  AutomationProperties.GetName(labels[i]) == description, $"Wrong week date or accessible name: {description}.");
        }
    }

    private void FailSave(Action action)
    {
        // Retry synchronously before yielding to Save's deferred native error dialog.
        var before = JsonSerializer.Serialize(state.DailyTasks);
        var disk = File.ReadAllBytes(library);
        var locked = library + ".tmp";
        Directory.CreateDirectory(locked);
        try
        {
            action();
            Check(window.SaveStatus.StartsWith("Save failed", StringComparison.Ordinal) &&
                  before == JsonSerializer.Serialize(state.DailyTasks) && disk.SequenceEqual(File.ReadAllBytes(library)),
                "Failed save changed task order, progress or history, or reported success.");
        }
        finally { Directory.Delete(locked); }
    }

    // LibraryStore.Load normalizes using the machine's date, not the isolated UI clock.
    private List<ChecklistTask> Saved() => JsonSerializer.Deserialize<AppState>(File.ReadAllBytes(library))!.DailyTasks;

    private void Week()
    {
        window.HabitsSwitch.IsChecked = true;
        window.UpdateLayout();
        if (View.IsMonth) Click(window.HabitPeriodButton);
        Check(View.IsVisible && !View.IsDetail && !View.IsMonth && (state.DailyTasks.Count == 0 || window.HabitPeriodButton.IsVisible), "Missing weekly view.");
    }

    private void CheckRows()
    {
        var list = ListViewport;
        Check(Inside(list, View) && list.ScrollableHeight <= 1 && list.ScrollableWidth <= 1,
            "Six habits overflowed at 420 × 440.");
        double bottom = 0;
        foreach (var task in state.DailyTasks)
        {
            var row = Row(task);
            Expect(row, task.Title);
            var y = row.TranslatePoint(new Point(), list).Y;
            Check(y >= bottom - 1 && row.Focusable, $"Out of order or unreachable: {task.Title}.");
            bottom = y + row.ActualHeight;
        }
    }

    private void CheckCalendar(int days, int rows, int firstColumn)
    {
        var grid = View.CalendarDays;
        var buttons = Visible<Button>(grid).ToList();
        Check(buttons.Count == days && buttons.All(b => Inside(b, grid)) &&
              Inside(View.SelectedDate, View) && Inside(View.SelectedResult, View), $"Clipped {rows}-row calendar or date result.");
        for (int i = 0; i < days; i++)
        {
            var face = Visible<Grid>(buttons[i]).Single(g => g.Name == "DayFace");
            Check(Inside(face, buttons[i]), "Calendar marker escaped its hit area.");
            if (rows == 6) Check(face.ActualHeight <= 22, "Six-row markers collide.");
            var point = buttons[i].TranslatePoint(new Point(), grid);
            int cell = firstColumn + i;
            Check(Math.Abs(point.X - cell % 7 * grid.ActualWidth / 7) <= 1 &&
                  Math.Abs(point.Y - cell / 7 * grid.ActualHeight / rows) <= 1, $"Wrong Monday-first position for day {i + 1}.");
        }
    }

    private static bool Inside(FrameworkElement element, FrameworkElement container)
    {
        var bounds = element.TransformToAncestor(container).TransformBounds(new Rect(element.RenderSize));
        return element.IsVisible && bounds.Width > 0 && bounds.Height > 0 && bounds.Left >= -1 && bounds.Top >= -1 &&
               bounds.Right <= container.ActualWidth + 1 && bounds.Bottom <= container.ActualHeight + 1;
    }

    private Button RowById(ChecklistTask task) => (View.IsMonth ? View.MonthRows : View.WeekRows).Children.OfType<Button>()
        .Single(b => b.IsVisible && b.Tag is ChecklistTask t && t.Id == task.Id);

    private Button Row(string uniqueTitle) => Row(state.DailyTasks.Single(t => t.Title == uniqueTitle));

    private Button Row(ChecklistTask task)
    {
        var row = RowById(task);
        Check(Inside(row, ListViewport), $"Habit row outside the active viewport: {task.Title}.");
        return row;
    }

    private Button Day(int day) => View.CalendarDays.Children.OfType<Button>()
        .Single(b => b.IsVisible && b.Tag is DateOnly date && date.Day == day);
    private void Back() => Click(View.BackButton);

    private bool HasDayFocus(int number)
    {
        var button = Day(number);
        return button.IsTabStop && FocusManager.GetFocusedElement(FocusManager.GetFocusScope(button)) == button
            && (!window.IsActive || button.IsKeyboardFocused);
    }

    private void PressDayKey(Key key)
    {
        var selected = View.CalendarDays.Children.OfType<Button>().Single(day => day.IsTabStop);
        var args = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window), Environment.TickCount, key)
        {
            RoutedEvent = Keyboard.PreviewKeyDownEvent
        };
        selected.RaiseEvent(args);
        window.UpdateLayout();
        Check(args.Handled, $"Calendar ignored {key}.");
    }

    private void Click(ButtonBase button)
    {
        Check(button.IsVisible && button.IsEnabled, $"Button unavailable: {button.Name} {AutomationProperties.GetName(button)}");
        if (button is CheckBox check) check.SetCurrentValue(ToggleButton.IsCheckedProperty, check.IsChecked != true);
        button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        window.UpdateLayout();
    }

    private static IEnumerable<T> Visible<T>(DependencyObject root) where T : FrameworkElement
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is UIElement { IsVisible: false }) continue;
            if (child is T element) yield return element;
            foreach (var item in Visible<T>(child)) yield return item;
        }
    }

    private static string Text(DependencyObject root) => string.Join(" ", Visible<TextBlock>(root)
        .Select(t => string.IsNullOrEmpty(t.Text) ? new System.Windows.Documents.TextRange(t.ContentStart, t.ContentEnd).Text : t.Text));

    private static void Expect(DependencyObject root, params string[] parts)
    {
        var text = Text(root);
        foreach (var part in parts) Check(text.Contains(part), $"Missing '{part}' in: {text}");
    }

    private async Task Capture(string name)
    {
        await Task.Delay(220);
        window.UpdateLayout();
        Check(window.ActualWidth == 420 && window.ActualHeight == 440 && Visible<RadioButton>(window.NavigationRail).Count() == 9,
            $"Wrong size or rail tab count for {name}.");
        // Render at alternate pixel densities without changing Windows display settings.
        foreach (var dpi in new[] { 96, 120, 144 })
        {
            var bitmap = new RenderTargetBitmap(420 * dpi / 96, 440 * dpi / 96, dpi, dpi, PixelFormats.Pbgra32);
            bitmap.Render(window);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bitmap));
            var suffix = dpi == 96 ? "" : $"-{dpi}dpi";
            using var stream = File.Create(Path.Combine(output, $"phase8-{name}{suffix}.png"));
            png.Save(stream);
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception("Phase 8 UI: " + message);
    }
}
