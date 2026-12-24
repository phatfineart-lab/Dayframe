using Dayframe;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

internal static partial class VisualReview
{
    private static async Task CheckActivityLog(MainWindow window, AppState live, LibraryStore store, string output)
    {
        var calendar = (ReminderWorkspace)window.ReminderHost.Content;
        var view = window.ActivityPage;
        var planner = window.TaskPlanner;
        var day = DateTime.Today;
        var old = (live.Activities, live.OneTimeTasks, live.TaskCalendarMode);
        void Click(Button b)
        {
            if (!b.IsEnabled || !b.IsVisible) throw new Exception("Unavailable action " + b.Name);
            b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.UpdateLayout();
        }
        try
        {
            window.Width = 420;
            window.Height = 440;
            live.OneTimeTasks = [];
            live.Activities = [];
            live.TaskCalendarMode = true;
            calendar.SelectDay(day);
            window.SelectPage("LocalCalendar");
            window.UpdateLayout();
            Click(calendar.LogActivity);
            if (view.DurationLabel.Text != "30 min") throw new Exception("Expected last 30 minutes.");
            Click(view.ScrollPreset);
            view.FromDate.SelectedDate = view.ToDate.SelectedDate = day;
            view.ToTime.Text = "09:30";
            Click(view.Half);
            view.Bad.IsChecked = true;
            await Shot(window, output, "activity-editor");
            if (view.EditorScroll.ScrollableHeight > 0) throw new Exception("Activity form clips the feeling row.");
            var locked = Path.Combine(store.Root, "library.json.tmp");
            Directory.CreateDirectory(locked);
            try
            {
                Click(view.SaveEntry);
                if (!view.IsVisible || live.Activities.Count != 0 || view.Error.Text.Length == 0)
                    throw new Exception("Failed save lost draft or changed data.");
            }
            finally { Directory.Delete(locked); }
            Click(view.SaveEntry);
            if (store.Load().Activities.Single() is not { Name: "Doomscrolling", Feeling: "Bad" } || !calendar.IsVisible)
                throw new Exception("Calendar did not persist the activity.");
            calendar.CalendarScroller.ScrollToTop();
            await Shot(window, output, "activity-calendar");
            calendar.CalendarScroller.ScrollToEnd();
            await Shot(window, output, "activity-agenda");
            Click(calendar.DayAgenda.Children.OfType<Button>().First());
            view.ToTime.Text = "08:15";
            Click(view.SaveEntry);
            if (!view.IsVisible || view.Error.Text.Length == 0) throw new Exception("Invalid time accepted.");
            view.ToTime.Text = "09:45";
            Click(view.SaveEntry);
            if (store.Load().Activities.Single().End != day.AddMinutes(585)) throw new Exception("Edit lost.");
            window.SelectPage("Tasks");
            window.UpdateLayout();
            Click(planner.TodayButton);
            Click(window.TaskLogButton);
            Click(view.WorkoutPreset);
            Click(view.Yesterday);
            view.ToTime.Text = "09:00";
            Click(view.Quarter);
            view.Good.IsChecked = true;
            Click(view.SaveEntry);
            if (live.Activities.Last().Start != day.AddDays(-1).AddMinutes(525)) throw new Exception("Yesterday preset failed.");
            Click(window.TaskLogButton);
            Click(view.SleepPreset);
            view.ToDate.SelectedDate = day;
            view.ToTime.Text = "07:00";
            Click(view.Night);
            Click(view.SaveEntry);
            if (live.Activities.Last().Start != day.AddDays(-1).AddHours(23)) throw new Exception("Overnight range failed.");
            await Task.Delay(200);
            planner.HoursScroll.ScrollToVerticalOffset(6.4 * planner.HourHeight);
            await Shot(window, output, "activity-planner");
            var block = Descendants<TaskBlockButton>(planner.Timeline).Single(x => x.Tag is ChecklistTask { Activity.Name: "Workout" });
            if (block.ContextMenu != null || store.Load().OneTimeTasks.Count != 0) throw new Exception("Activity exposed as task.");
            Click(block);
            if (view.Good.IsChecked != true) throw new Exception("Lost feeling.");
            Click(view.BackButton);
            void Drag(double position, int minutes)
            {
                var chip = planner.Timeline.Children.OfType<TaskBlockButton>().Single(b => b.Tag is ChecklistTask { Activity.Name: "Doomscrolling" });
                var local = new Point(chip.ActualWidth / 2, chip.ActualHeight * position);
                var target = chip.TranslatePoint(local, planner) + new Vector(0, minutes * planner.HourHeight / 60);
                void Call(string method, params object[] args) =>
                    typeof(TaskCalendarView).GetMethod(method, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(planner, args);
                Call("BeginEventDrag", chip, local, false);
                Call("UpdateEventDrag", target);
                Call("FinishEventDrag", target);
                window.UpdateLayout();
            }
            Drag(.5, -15);
            if (store.Load().Activities.Single(a => a.Name == "Doomscrolling").Start != day.AddMinutes(525))
                throw new Exception("Move did not persist.");
            Drag(.98, 15);
            if (store.Load().Activities.Single(a => a.Name == "Doomscrolling").End != day.AddMinutes(585))
                throw new Exception("End resize did not persist.");
            Drag(.02, 15);
            var moved = store.Load().Activities.Single(a => a.Name == "Doomscrolling");
            if (moved.Start != day.AddHours(9) || moved.End != day.AddMinutes(585) || moved.Feeling != "Bad")
                throw new Exception("Moving and resizing activity lost its range or feeling.");
            Click(window.TaskViewToggle);
            if (window.TaskLogButton.IsVisible || live.OneTimeTasks.Count != 0) throw new Exception("Activity leaked to list.");
            live.Activities.Add(new("extra", "Workout", day.AddHours(17), day.AddMinutes(1050), "Good"));
            window.SelectPage("LocalCalendar");
            window.UpdateLayout();
            Click(calendar.ActivityStats);
            await Shot(window, output, "activity-stats");
            if (view.Rows.Children.Count != 3 || view.Total.Text != (day.Day == 1 ? "8h 15m" : "9h 30m"))
                throw new Exception("Incorrect stats " + view.Total.Text);
            var sleep = Descendants<Button>(view.Rows).First();
            Click(sleep);
            await Shot(window, output, "activity-detail");
            Click(Descendants<Button>(view.Rows).Single());
            await Shot(window, output, "activity-edit");
            if (view.EditorScroll.ScrollableHeight > 0) throw new Exception("Activity edit clips the feeling row.");
            Click(view.DeleteEntry);
            if (live.Activities.Count != 4) throw new Exception("Deleted without confirmation.");
            Click(view.DeleteEntry);
            if (store.Load().Activities.Count != 3 || !view.Report.IsVisible) throw new Exception("Removal failed.");
            Click(view.BackButton);
            Click(view.Next);
            if (view.Total.Text != "0 min") throw new Exception("Future month not empty.");
            Click(view.Previous);
            Click(view.BackButton);
            if (!calendar.IsVisible || window.Width != 420 || window.Height != 440) throw new Exception("Activity navigation resized widget.");
            Console.WriteLine("Activity Log passed both calendars, persistence, failed save, edits, overnight presets, monthly detail and deletion.");
        }
        finally
        {
            (live.Activities, live.OneTimeTasks, live.TaskCalendarMode) = old;
            window.SelectPage("LocalCalendar");
            store.Save(live);
        }
    }
}
