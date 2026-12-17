using Dayframe;
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

internal static partial class VisualReview
{
    private static async Task CheckTaskArchive(MainWindow window, AppState state, LibraryStore store, string output)
    {
        static void Require(bool pass, string message)
        {
            if (!pass) throw new Exception("Task archive: " + message);
        }
        var previous = (state.OneTimeTasks, state.TaskCalendarMode, window.TaskClock, window.Width, window.Height);
        var now = DateTimeOffset.UtcNow;
        var day = DateTime.Today;
        var session = new ChecklistTask { Title = "Review the storyboard", Schedule = new TaskTimeRange
            { Start = day.AddHours(10), End = day.AddHours(11) } };
        var waiting = new ChecklistTask { Title = "Send the invoice" };
        var other = new ChecklistTask { Title = "Book the bike service" };
        var planner = window.TaskPlanner;
        var toggle = window.TaskViewToggle;
        var archive = window.ArchiveToggle;
        void Click(Button button)
        {
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.UpdateLayout();
        }
        Button Block() => planner.Timeline.Children.OfType<Button>().Single(b => b.Tag == session);
        void MenuAction(FrameworkElement source, string command)
        {
            var menu = source.ContextMenu;
            menu.PlacementTarget = source;
            menu.IsOpen = true;
            var item = menu.Items.OfType<MenuItem>().Single(m => Equals(m.Header, command));
            item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            menu.IsOpen = false;
            window.UpdateLayout();
        }
        void Tick()
        {
            typeof(MainWindow).GetMethod("TickReminders", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(window, null);
            window.UpdateLayout();
        }
        ChecklistTask Read() => store.Load().OneTimeTasks.Single(t => t.Id == session.Id);
        try
        {
            window.Width = 420;
            window.Height = 440;
            window.TaskClock = () => now;
            state.OneTimeTasks = [session, waiting, other];
            state.TaskCalendarMode = true;
            window.SelectPage("Tasks");
            window.UpdateLayout();
            Click(planner.TodayButton);
            planner.HoursScroll.ScrollToVerticalOffset(9 * planner.HourHeight);
            await Shot(window, output, "tasks-calendar-ready");
            MenuAction(Block(), "Mark done");
            Require(Read().CompletedAt == now && Read().Complete, "menu did not persist completion");
            Require(Descendants<Border>(Block()).Any(b => b.Name == "DoneBadge" && b.IsVisible),
                "roomy completed block lost its status mark");
            await Shot(window, output, "tasks-calendar-done");
            MenuAction(Block(), "Reopen task");
            Require(!Read().Complete && Read().CompletedAt == null, "calendar reopen retained the timestamp");
            if (!planner.TrayScroll.IsVisible) Click(planner.TrayToggle);
            Click(Block());
            Require(!planner.TrayBar.IsVisible, "editor clipped the unscheduled tray");
            Require(window.EditorDone.IsVisible && window.EditorDone.IsChecked == false, "editor completion control missing");
            window.EditorDone.IsChecked = true;
            await Shot(window, output, "tasks-editor-done");
            Click(window.DailyAdd);
            Require(Read().CompletedAt == now, "editor did not save");
            Require(planner.TrayScroll.IsVisible, "editor lost the expanded tray");
            var trayRow = Descendants<Border>(planner.TrayList).Single(b => b.DataContext == waiting && b.ContextMenu != null);
            MenuAction(trayRow, "Mark done");
            Require(planner.TrayList.Items.Cast<ChecklistTask>().SequenceEqual([other, waiting]), "unscheduled order");
            Click(toggle);
            Require(window.DailyList.Items.Cast<ChecklistTask>().SequenceEqual([other, session, waiting]), "done rows came first");
            await Shot(window, output, "tasks-done-last");
            void ToggleInList()
            {
                var check = Descendants<CheckBox>(window.DailyList).Single(b => b.DataContext == waiting);
                check.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
                window.UpdateLayout();
            }
            ToggleInList();
            Require(waiting.CompletedAt == null && window.DailyList.Items[0] == waiting, "list reopen lost original order");
            ToggleInList();
            Require(waiting.CompletedAt == now && window.DailyList.Items[0] == other, "list checkbox did not move done down");
            var completedAt = now;
            now = now.AddHours(72).AddTicks(-1);
            Tick();
            Require(!Read().IsArchived(now) && window.DailyList.Items.Count == 3, "archived before 72 hours");
            now = now.AddTicks(1);
            Tick();
            Require(Read().IsArchived(now) && window.DailyList.Items.Cast<ChecklistTask>().SequenceEqual([other]), "72-hour cutoff");
            var snapshot = TodayBuilder.Build(new AppState { OneTimeTasks = [new ChecklistTask {
                Title = "Archived today", Count = 1, CompletedAt = DateTimeOffset.Now.AddDays(-4), Schedule = session.Schedule
            }] }, DateTime.Now);
            Require(snapshot.ScheduledTodayTaskCount == 0, "archived task affected Today");
            var zip = Path.Combine(store.Root, "tasks-archive.zip");
            store.ExportBackup(state, zip);
            Require(store.ImportBackup(zip).OneTimeTasks.Single(t => t.Id == session.Id).CompletedAt == completedAt, "backup lost timestamp");
            Click(toggle);
            Require(!planner.Timeline.Children.OfType<Button>().Any(b => b.Tag == session) && planner.TrayList.Items.Count == 1,
                "archived tasks leaked into the calendar");
            Click(archive);
            Require(window.ArchiveList.Items.Count == 2 && !planner.IsVisible, "archive missing from calendar");
            await Shot(window, output, "tasks-archive");
            Button Reopen() => Descendants<Button>(window.ArchiveList).Single(b => b.DataContext == session);
            var locked = Path.Combine(store.Root, "library.json.tmp");
            Directory.CreateDirectory(locked);
            try
            {
                Click(Reopen());
                Require(session.Complete && session.CompletedAt == completedAt && Read().Complete, "failed write lost completion");
            }
            finally { Directory.Delete(locked); }
            Click(Reopen());
            Require(!Read().Complete && Read().CompletedAt == null && window.ArchiveList.Items.Count == 1, "reopen failed");
            Click(archive);
            Require(planner.IsVisible && Block().IsVisible && session.Schedule!.Start == day.AddHours(10), "Back lost original schedule or view");
            MenuAction(Block(), "Mark done");
            Require(Read().CompletedAt == now && !Read().IsArchived(now), "new completion did not restart the clock");
            Console.WriteLine("Task archive passed: calendar, tray, editor, order, 72 hours, saved timestamp, restore, failure and reopen.");
        }
        finally
        {
            (state.OneTimeTasks, state.TaskCalendarMode, window.TaskClock, window.Width, window.Height) = previous;
            window.SelectPage("Tasks");
            store.Save(state);
        }
    }
}
