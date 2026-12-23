using Dayframe;
using System;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

internal static partial class VisualReview
{
    private static async Task CheckTransitions(MainWindow window, AppState state, string output, Action<Button> click)
    {
        var ten = DateTime.Today.AddHours(10);
        ChecklistTask Slot(string name, int from, int to) => new()
        {
            Title = name, Schedule = new TaskTimeRange { Start = ten.AddMinutes(from), End = ten.AddMinutes(to) }
        };
        void Check(bool ok, string label)
        {
            if (!ok) throw new Exception("Task transition: " + label);
        }
        var a = Slot("Sketches", -45, 0);
        var b = Slot("Team review", 0, 45);
        var before = ten.AddSeconds(-20);
        bool Due(ChecklistTask previous, ChecklistTask next, DateTime now) =>
            TaskTransition.Crossed([previous, next], before, now) != null;
        Check(Due(a, b, ten) && !Due(a, b, ten.AddSeconds(-1)), "boundary");
        Check(TaskTransition.Crossed([a, b], ten, ten.AddSeconds(5)) == null, "restart");
        Check(!Due(a, b, ten.AddMinutes(15)), "stale notice");
        var later = Slot("Review", 15, 45);
        Check(!Due(a, later, ten) && Due(a, later, ten.AddMinutes(15)), "break");
        Check(Due(a, Slot("Overlap", -20, 20), ten), "overlap");
        Check(!Due(Slot("Yesterday", -1000, -900), b, ten), "overnight gap");
        Check(!Due(a, new ChecklistTask(), ten), "unscheduled");
        var allDay = Slot("All day", 0, 1440);
        allDay.Schedule!.AllDay = true;
        Check(!Due(a, allDay, ten), "all-day");
        b.Count = 1;
        Check(!Due(a, b, ten), "completed successor");
        b.Count = 0;
        a.Count = 1;
        Check(!Due(a, b, ten), "completed predecessor");
        a.Count = 0;
        var midnight = DateTime.Today;
        Check(TaskTransition.Crossed([Slot("Night", -645, -600), Slot("Break", -600, -570)],
            midnight.AddSeconds(-1), midnight) != null, "midnight");

        state.OneTimeTasks = [a, b];
        state.TaskCalendarMode = false;
        window.SelectPage("Tasks");
        window.UpdateLayout();
        var tick = Field<System.Windows.Threading.DispatcherTimer>(window, "_reminderTick");
        tick.Stop(); // synthetic local time for the remainder of this isolated session
        window.CheckTaskTransition(before);
        window.CheckTaskTransition(ten);
        await Shot(window, output, "notice");
        Check(window.TaskNotice.IsVisible && window.TaskNoticeEnded.Text.Contains(a.Title) &&
            window.TaskNoticeNow.Text.Contains(b.Title) && !window.TaskPlanner.IsVisible, "non-modal notice");
        click(window.DismissTaskNoticeButton);
        window.CheckTaskTransition(ten.AddSeconds(1));
        Check(!window.TaskNotice.IsVisible, "duplicate");
        window.CheckTaskTransition(before);
        window.CheckTaskTransition(ten);
        click(window.OpenTaskCalendarButton);
        await Shot(window, output, "planner");
        Check(window.TaskPlanner.IsVisible && window.TaskPlanner.FirstDay == DateTime.Today.AddDays(-1) &&
            !window.TaskNotice.IsVisible && !a.Complete && !b.Complete, "review link or changed progress");
        window.SelectPage("Focus");
        window.UpdateLayout();
        click(window.WorkspaceMinimize);
        window.CheckTaskTransition(before);
        window.CheckTaskTransition(ten);
        Check(!window.IsVisible && Field<string>(window, "_balloonPage") == "Tasks", "tray focus or routing");
        typeof(MainWindow).GetMethod("OpenTrayBalloon", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(window, null);
        window.UpdateLayout();
        Check(window.IsVisible && window.TaskPlanner.IsVisible && !window.TaskNotice.IsVisible, "tray action");
        Console.WriteLine("Task slots: boundaries, breaks, overlap, midnight, completed exclusions, dismiss, open, tray and no automatic changes passed.");
    }
}
