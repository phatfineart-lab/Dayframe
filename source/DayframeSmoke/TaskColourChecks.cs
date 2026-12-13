using Dayframe;
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

internal static partial class VisualReview
{
    private static async Task CheckTaskColours(MainWindow window, TaskCalendarView planner, LibraryStore store,
        AppState state, string output)
    {
        const string violet = "#7138BD";
        var day = planner.FirstDay.AddDays(1);
        var timed = new ChecklistTask { Title = "Brief", Priority = TaskPriority.High,
            Schedule = new TaskTimeRange { Start = day.AddHours(10), End = day.AddHours(11) } };
        var all = new ChecklistTask { Title = "Launch", Priority = TaskPriority.High, Color = "#C4EED0",
            Schedule = new TaskTimeRange { Start = day.AddDays(1), End = day.AddDays(2), AllDay = true } };
        var waiting = new ChecklistTask { Title = "Book venue", Priority = TaskPriority.High, Color = "#FCE1C4" };
        state.OneTimeTasks.AddRange([timed, all, waiting]);
        planner.SetTasks(state.OneTimeTasks);
        void Click(Button b) { b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); window.UpdateLayout(); }
        T Find<T>(string id) where T : FrameworkElement => (T)window.FindName(id);
        Button Chip(ChecklistTask t) => Descendants<Button>(planner).Single(b => ReferenceEquals(b.Tag, t));
        void Open() => Click(Chip(timed));
        void Picker() => Click(Find<Button>("TaskColourButton"));
        var popup = Find<Popup>("TaskColourPopup");
        var presets = Find<UniformGrid>("PresetSwatches");
        var customs = Find<UniformGrid>("CustomSwatches");
        var save = Find<Button>("DailyAdd");
        void Cancel() => Click(Descendants<Button>(Find<Border>("DailyForm")).Single(b => Equals(b.Content, "Cancel")));
        void Mix(string hex) => typeof(MainWindow).GetMethod("AcceptMixedColour", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, [hex]);
        void Check(bool ok, string failure) { if (!ok) throw new Exception("Task colours: " + failure); }
        window.UpdateLayout();
        Open(); Picker();
        Check(popup.IsOpen && presets.Children.Count == 10, "missing preset choices");
        Click(presets.Children.OfType<Button>().Single(b => Equals(b.Tag, "#CBF0F8"))); Cancel();
        Check(timed.Color == null, "cancelling committed a colour");
        Open(); Picker();
        Click(presets.Children.OfType<Button>().Single(b => Equals(b.Tag, "#CBF0F8"))); Click(save);
        foreach (bool byPriority in new[] { true, false })
        {
            Find<CheckBox>("PriorityColourBox").IsChecked = byPriority;
            window.UpdateLayout();
            Check(Chip(timed).Background == TaskPalette.Resolve("#CBF0F8")!.Fill, "manual colour lost to a default");
        }

        Open(); Picker();
        await ChooseNativeColour(window, () => Click(Find<Button>("AddSwatch")));
        Check(state.CustomTaskColors.Contains(violet), "native colour mixer did not save the selected RGB");
        Mix(violet.ToLowerInvariant()); Mix(TaskPalette.Presets[0].Hex);
        foreach (var hex in new[] { "#56324A", "#E06571", "#ED9045", "#F4CF4B", "#86CB8B", "#21897E", "#2281B8", "#275894", "#625875", "#123456" }) Mix(hex);
        Check(state.CustomTaskColors.Count == 10 && !state.CustomTaskColors.Contains("#123456"), "deduplication or cap failed");
        Mix(violet); Click(save);
        var saved = store.Load();
        var backup = Path.Combine(store.Root, "task-colour-test.zip");
        window.ExportBackup(backup);
        Check(saved.OneTimeTasks.Single(t => t.Id == timed.Id).Color == violet && saved.CustomTaskColors.Count == 10, "colour failed to persist");
        var next = new MainWindow { ShowActivated = false };
        try
        {
            next.Show(); next.UpdateLayout();
            var restoredPlanner = (TaskCalendarView)next.FindName("TaskPlanner");
            Check(Descendants<Button>(restoredPlanner).Any(b => b.Tag is ChecklistTask t && t.Id == timed.Id &&
                b.Background == TaskPalette.Resolve(violet)!.Fill), "fresh window lost the saved fill");
        }
        finally { next.Close(); }

        Open(); Picker();
        Check(customs.Children.Count == 10 && !Find<Button>("AddSwatch").IsEnabled, "full picker still offers add");
        Capture((FrameworkElement)popup.Child, Path.Combine(output, "task-colour-picker.png"));
        Click(Find<Button>("RemoveSwatch"));
        Click(customs.Children.OfType<Button>().Single(b => Equals(b.Tag, violet)));
        Check(Find<Button>("AddSwatch").IsEnabled && !store.Load().CustomTaskColors.Contains(violet), "removal was not saved");
        popup.IsOpen = false; Cancel();
        Check(timed.Color == violet && Chip(timed).Background == TaskPalette.Resolve(violet)!.Fill, "removing a swatch recoloured its task");
        window.RestoreBackup(backup);
        Check(store.Load().CustomTaskColors.Count == 10 && store.Load().CustomTaskColors.Contains(violet), "backup restore lost or duplicated a saved swatch");

        var tray = (ScrollViewer)planner.FindName("TrayScroll");
        if (!tray.IsVisible) Click((Button)planner.FindName("TrayToggle"));
        foreach (var task in new[] { timed, all, waiting })
        {
            var mark = Descendants<Control>(planner).Single(c => (c.Name == "Urgency" || c.Name == "TrayUrgency") && ReferenceEquals(c.DataContext, task));
            mark.ApplyTemplate();
            Check(mark.IsVisible && !mark.IsHitTestVisible && mark.Template.FindName("UrgentCaret", mark) != null, "missing independent High marker");
            var ring = (Grid)mark.Template.FindName("UrgentRing", mark);
            Check(ring.HasAnimatedProperties == SystemParameters.ClientAreaAnimation, "ring ignored the Windows motion preference");
        }
        var hours = (ScrollViewer)planner.FindName("HoursScroll");
        hours.ScrollToVerticalOffset(9.25 * planner.HourHeight);
        await Shot(window, output, "task-colour-priority");
        Open(); await Shot(window, output, "task-colour-editor");
        Picker(); Click(Find<Button>("AutoColour")); Click(save);
        Check(store.Load().OneTimeTasks.Single(t => t.Id == timed.Id).Color == null, "Automatic did not clear the override");
        state.OneTimeTasks.RemoveAll(t => t == timed || t == all || t == waiting);
        state.CustomTaskColors.Clear();
        planner.SetTasks(state.OneTimeTasks);
        typeof(MainWindow).GetMethod("Save", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, []);
        Console.WriteLine("Task colours passed: pick, cancel, automatic, override, palette cap, removal, restart and High markers on all three surfaces.");
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern bool SetDlgItemText(IntPtr dialog, int id, string value);

    private static async Task ChooseNativeColour(MainWindow window, Action open)
    {
        var thread = GetWindowThreadProcessId(new System.Windows.Interop.WindowInteropHelper(window).Handle, out var process);
        var answer = Task.Run(async () =>
        {
            for (int i = 0; i < 100; i++)
            {
                IntPtr dialog = IntPtr.Zero;
                while ((dialog = FindWindowEx(IntPtr.Zero, dialog, "#32770", null!)) != IntPtr.Zero)
                {
                    if (GetWindowThreadProcessId(dialog, out var pid) != thread || pid != process) continue;
                    // COLOR_RED, COLOR_GREEN and COLOR_BLUE in the Windows common dialog.
                    if (GetDlgItem(dialog, 706) == IntPtr.Zero || GetDlgItem(dialog, 708) == IntPtr.Zero) continue;
                    SetDlgItemText(dialog, 706, "113"); SetDlgItemText(dialog, 707, "56"); SetDlgItemText(dialog, 708, "189");
                    PostMessage(dialog, 0x111, (IntPtr)1, IntPtr.Zero);
                    return;
                }
                await Task.Delay(35);
            }
            throw new Exception("Native colour picker did not open.");
        });
        open();
        await answer;
    }
}
