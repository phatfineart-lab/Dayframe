using Dayframe;
using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text.Json;

internal static partial class Phase8Checks
{
    public static void Storage(string dataDir)
    {
        var root = Path.Combine(dataDir, "habits");
        Environment.SetEnvironmentVariable("DAYFRAME_DATA_DIR", root);
        try
        {
            var store = new LibraryStore();
            Check(store.Root == root && Path.GetFileName(dataDir).StartsWith("DayframeSmoke-", StringComparison.Ordinal),
                "storage checks require a temporary library");
            var path = Path.Combine(root, "library.json");
            var zip = Path.Combine(root, "legacy.zip");
            var today = DateOnly.FromDateTime(DateTime.Today);
            var old = today.AddDays(-5);
            var legacy = $$"""
                {"DailyTasks":[
                  {"Id":"past","Title":"Water","Target":3,"Count":2,"ProgressDate":"{{old:yyyy-MM-dd}}"},
                  {"Id":"live","Title":"Water","Target":2,"Count":1,"ProgressDate":"{{today:yyyy-MM-dd}}"},
                  {"Id":"unknown","Title":"Missing date","Count":1},
                  {"Id":"future","Title":"Future","Count":1,"ProgressDate":"{{today.AddDays(1):yyyy-MM-dd}}"}
                ],"OneTimeTasks":[{"Id":"once","Title":"Done","Count":1,"ProgressDate":"{{old:yyyy-MM-dd}}"}]}
                """;
            // Bad history must enter recovery, never become an apparently valid set of missed days.
            var valid = new ChecklistTask { Id = "x", Title = "A", Habit = new HabitHistory { Start = old } };
            valid.Habit.Days[old] = new(1, 1);
            var row = JsonSerializer.Serialize(valid);
            foreach (var bad in new[]
            {
                row + "," + row,
                row.Replace("\"Days\":", "\"LostDays\":"),
                row.Replace("\"Count\":1", "\"LostCount\":1"),
                row.Replace(old.ToString("yyyy-MM-dd") + "\":", today.ToString("yyyy-MM-dd") + "\":"),
                row.Replace("\"ProgressDate\":", "\"LostDate\":")
            })
            {
                var damaged = "{\"DailyTasks\":[" + bad + "]}";
                File.WriteAllText(path, damaged);
                try { store.Load(deferDailyRollover: true); throw new Exception("Accepted ambiguous habit history."); }
                catch (InvalidDataException) { }
                Check(File.ReadAllText(path) == damaged, "Damaged Daily file was overwritten.");
            }
            File.WriteAllText(path, legacy);
            using (var archive = ZipFile.Open(zip, ZipArchiveMode.Create))
                archive.CreateEntryFromFile(path, "library.json");

            void Verify(AppState state)
            {
                var rows = state.DailyTasks;
                Check(rows.Select(t => t.Id).SequenceEqual(["past", "live", "unknown", "future"]), "upgrade reordered or combined rows");
                Check(rows.All(t => t.Habit?.Start == today && t.ProgressDate == DateTime.Today)
                    && rows.Select(t => t.Count).SequenceEqual([0, 1, 0, 0]), "upgrade invented progress or reset today");
                Check(rows[0].Habit!.Days.Single().Key == old && rows[0].Habit!.Days[old] == new HabitProgress(2, 3)
                    && HabitTracker.GetDay(rows[0], old.AddDays(1), today).State == HabitState.NotTracked
                    && rows.Skip(1).All(t => t.Habit!.Days.Count == 0), "upgrade fabricated dates");
                var one = state.OneTimeTasks.Single();
                Check(one.Complete && one.Habit == null && DateOnly.FromDateTime(one.ProgressDate) == old, "one-time task changed");
            }

            var upgraded = store.Load();
            Check(store.DailyResetOnLoad && File.ReadAllText(path) == legacy, "Load rewrote a legacy library");
            Verify(upgraded);
            Verify(store.ImportBackup(zip));
            store.Save(upgraded);
            Verify(new LibraryStore().Load());
            var snapshot = Path.Combine(root, "habits.zip");
            store.ExportBackup(upgraded, snapshot);
            Verify(store.ImportBackup(snapshot));
            var task = upgraded.DailyTasks[1];
            task.ProgressDate = DateTime.Today.AddDays(-4);
            task.Habit = new HabitHistory { Start = today.AddDays(-4) };
            store.Save(upgraded);
            var restarted = store.Load();
            var history = restarted.DailyTasks[1].Habit!;
            Check(history.Days.Count == 1 && history.Days[today.AddDays(-4)] == new HabitProgress(1, 2)
                && HabitTracker.GetDay(restarted.DailyTasks[1], today.AddDays(-2), today).State == HabitState.Missed,
                "restart lost progress or inflated offline history");
            store.Save(restarted);
            Check(store.Load().DailyTasks[1].Habit!.Days.Count == 1 && !store.DailyResetOnLoad, "restart duplicated progress");
            Console.WriteLine("Phase 8 storage: legacy JSON, zip migration, restart, offline dates and one-time isolation passed.");
        }
        finally { Environment.SetEnvironmentVariable("DAYFRAME_DATA_DIR", dataDir); }
    }

    public static void Restore(MainWindow window, LibraryStore store, AppState state)
    {
        var original = state.DailyTasks;
        var today = DateOnly.FromDateTime(DateTime.Today);
        var zip = Path.Combine(store.Root, "habits-restore.zip");
        var save = typeof(MainWindow).GetMethod("SaveOrThrow", BindingFlags.NonPublic | BindingFlags.Instance)!;
        try
        {
            var local = new ChecklistTask { Id = "local", Title = "Current", Target = 2,
                Habit = new HabitHistory { Start = today.AddDays(-3), Days = { [today.AddDays(-1)] = new(0, 2) } } };
            state.DailyTasks = [local];
            save.Invoke(window, null);
            var backup = store.Load();
            var older = backup.DailyTasks.Single();
            older.Title = "Old";
            older.Count = 2;
            older.Habit = new HabitHistory { Start = today.AddDays(-9) };
            foreach (int distance in new[] { 1, 2, 6 }) older.Habit.Days[today.AddDays(-distance)] = new(2, 2);
            backup.DailyTasks.Add(new ChecklistTask { Title = "Current", Count = 1 });
            store.ExportBackup(backup, zip);
            var before = JsonSerializer.Serialize(state.DailyTasks);
            var locked = Path.Combine(store.Root, "library.json.tmp");
            Directory.CreateDirectory(locked);
            try
            {
                try { window.RestoreBackup(zip); throw new Exception("Locked restore succeeded"); }
                catch (IOException) { }
                Check(JsonSerializer.Serialize(state.DailyTasks) == before && JsonSerializer.Serialize(store.Load().DailyTasks) == before,
                    "failed restore mutated live or saved habits");
            }
            finally { Directory.Delete(locked); }
            window.RestoreBackup(zip);
            window.RestoreBackup(zip);
            var rows = new LibraryStore().Load().DailyTasks;
            Check(rows.Count == 2 && rows[0].Id == "local" && rows[0].Title == "Current" && rows[0].Count == 0
                && rows[1].Id != rows[0].Id && rows[1].Count == 1, "restore duplicated or overwrote local progress");
            var history = rows[0].Habit!;
            Check(history.Start == today.AddDays(-9) && history.Days.Count == 2 && history.Days[today.AddDays(-1)].Count == 0
                && history.Days[today.AddDays(-6)] == new HabitProgress(2, 2), "restore lost history or replaced a local miss");
            Console.WriteLine("Phase 8 backup: failed restore, retry, conflict precedence, repeated restore and reload passed.");
        }
        finally
        {
            state.DailyTasks = original;
            save.Invoke(window, null);
            File.Delete(zip);
        }
    }
}
