using System;
using System.IO;
using System.Linq;
using Dayframe;

internal static class ActivityChecks
{
    public static void Run(string dataDir)
    {
        static void Check(bool ok, string reason)
        {
            if (!ok) throw new Exception("Activity log: " + reason);
        }
        var root = Path.Combine(dataDir, "activities");
        Environment.SetEnvironmentVariable("DAYFRAME_DATA_DIR", root);
        try
        {
            var store = new LibraryStore();
            Check(store.Root == root && Path.GetFileName(dataDir).StartsWith("DayframeSmoke-"), "wrong test data root");
            var path = Path.Combine(root, "library.json");
            File.WriteAllText(path, "{\"OneTimeTasks\":[]}");
            var state = store.Load();
            var midnight = new DateTime(2027, 1, 1);
            var sleep = new ActivityEntry("s", "Sleep", midnight.AddHours(-1), midnight.AddHours(7));
            var workout = new ActivityEntry("w", "Workout", midnight.AddHours(9), midnight.AddHours(9.25), "Good");
            var second = workout with { Id = "w2", Name = " workout ", Start = workout.Start.AddDays(1), End = workout.End.AddDays(1) };
            bool Persist() { store.Save(state); return true; }
            Check(state.Activities.Count == 0 && ActivityLog.Change(state, null, sleep, Persist) == null, "legacy load");
            ActivityLog.Change(state, null, workout, Persist);
            ActivityLog.Change(state, null, second, Persist);
            var rows = store.Load().Activities;
            Check(rows.SequenceEqual(new[] { sleep, workout, second }), "restart lost data");
            Check(ActivityLog.Month(rows, midnight.AddDays(-1)).Single().Minutes == 60, "December spill");
            var jan = ActivityLog.Month(rows, midnight);
            Check(jan.Length == 2 && jan[0].Minutes == 420 && jan[1].Minutes == 30 && jan[1].Entries.Length == 2, "January totals");
            Check(ActivityLog.Month(rows, midnight.AddMonths(1)).Length == 0 &&
                !(sleep with { End = midnight }).Intersects(midnight, midnight.AddDays(1)), "exclusive end");
            Check(ActivityLog.Change(state, null, workout with { Id = "d" }, Persist) != null, "duplicate");
            Check(ActivityLog.Change(state, sleep, sleep with { End = sleep.Start }, Persist) != null, "invalid time");
            Check(ActivityLog.Change(state, sleep, null, () => false) != null && state.Activities.SequenceEqual(rows), "failed delete");
            var zip = Path.Combine(root, "log.zip");
            store.ExportBackup(state, zip);
            var backup = store.ImportBackup(zip);
            Check(backup.Activities.SequenceEqual(rows), "backup");
            var changed = workout with { Feeling = null };
            ActivityLog.Change(state, workout, changed, Persist);
            ActivityLog.Change(state, sleep, null, Persist);
            state.Activities = ActivityLog.Merge(state, backup);
            Check(ActivityLog.Merge(state, backup).Count == 3 && state.Activities.Contains(changed), "idempotent import");
            Check(state.DailyTasks.Count + state.OneTimeTasks.Count + state.Reminders.Count == 0, "polluted task lists");
            Console.WriteLine("Activity log: month boundaries, names, validation, rollback, storage and backup passed.");
        }
        finally { Environment.SetEnvironmentVariable("DAYFRAME_DATA_DIR", dataDir); }
    }
}
