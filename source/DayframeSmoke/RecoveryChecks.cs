using System;
using System.IO;
using System.Linq;
using Dayframe;

internal static class RecoveryChecks
{
    static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
    }

    public static void Run(string directory)
    {
        var root = Path.Combine(directory, "recovery");
        Environment.SetEnvironmentVariable("DAYFRAME_DATA_DIR", root);
        try
        {
            var store = new LibraryStore();
            Check(store.Root == root, "Unexpected test root.");
            var path = Path.Combine(root, "library.json");
            var previous = Path.Combine(root, "library.previous.json");
            var state = store.Load();
            state.OneTimeTasks.Add(new ChecklistTask { Title = "Saved task" });
            store.Save(state);
            state.SelectedTab = "Focus";
            store.Save(state);
            state.SelectedTab = "Daily";
            store.Save(state);
            var disk = File.ReadAllText(path);
            using (File.Open(path + ".tmp", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None))
            {
                try { store.Save(new AppState()); throw new Exception("Locked save succeeded."); }
                catch (IOException) { }
                Check(File.ReadAllText(path) == disk, "Failed save altered primary.");
            }
            File.WriteAllText(path, "{broken");
            File.SetLastWriteTimeUtc(previous, DateTime.UtcNow.AddMinutes(1));
            try { store.Load(_ => false); throw new Exception("Recovery refusal ignored."); }
            catch (OperationCanceledException) { }
            Check(File.ReadAllText(path) == "{broken", "Decline changed primary.");
            Check(store.Load(_ => true).SelectedTab == "Focus", "Rolling checkpoint lost.");
            Check(File.ReadAllText(Directory.GetFiles(root, "library-unreadable-*").Single()) == "{broken", "Broken copy lost.");
            File.Delete(path);
            File.WriteAllText(previous, "{\"Slides\":[],\"Reminders\":null}");
            Check(store.Load(_ => true).OneTimeTasks.Single().Title == "Saved task", "Missing primary fallback failed.");
            File.WriteAllText(path, "{\"Slides\":[]}");
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-2));
            Check(store.Load(_ => true).OneTimeTasks.Count == 1 && Directory.GetFiles(root, "library-legacy-*").Length == 1,
                "Older pre-task library displaced newer task data.");
            var photos = store.PhotosDirectory;
            File.WriteAllText(Path.Combine(photos, "one.jpg"), "fixture");
            File.WriteAllText(Path.Combine(photos, "copy.jpg"), "fixture");
            File.WriteAllText(Path.Combine(photos, "different.jpg"), "content");
            Check(store.Load().Slides.Count == 2, "Orphan duplicate detection lost a distinct file or duplicated a slide.");
            File.WriteAllText(path, "{}");
            foreach (var backup in Directory.GetFiles(store.BackupsDirectory)) File.WriteAllText(backup, "null");
            try { store.Load(_ => true); throw new Exception("Unrecoverable library reset."); }
            catch (InvalidDataException) { }
            Check(File.ReadAllText(path) == "{}", "Corrupt library overwritten.");
            var deadline = new DateTime(2026, 12, 10, 9, 0, 0);
            var item = new ReminderItem { Title = "Trial", Kind = ReminderKind.Subscription,
                ScheduleStart = deadline.AddDays(-9), Repeat = RepeatUnit.Monthly, FixedCancelAt = deadline };
            state.Reminders.Add(item);
            Check(ReminderSchedule.TakeNotifications(state.Reminders, deadline.AddMinutes(-5)).Count == 1, "Missing overdue reminder.");
            Check(ReminderSchedule.TakeNotifications(state.Reminders, deadline).Count == 1 &&
                ReminderSchedule.Status(item, deadline).Contains("Cancellation"), "Cancellation suppressed by overdue renewal.");
            store.Save(state);
            Check(ReminderSchedule.TakeNotifications(store.Load().Reminders, deadline.AddMinutes(1)).Count == 0, "Repeated after restart.");
            Console.WriteLine("Recovery: locked save, decline, corrupt/missing primary, rolling/daily fallback, no viable copy, cancellation and restart passed.");
        }
        finally { Environment.SetEnvironmentVariable("DAYFRAME_DATA_DIR", directory); }
    }
}
