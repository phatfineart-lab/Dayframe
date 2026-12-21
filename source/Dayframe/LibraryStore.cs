using System.IO;
using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Media.Imaging;

namespace Dayframe;

public enum SlideKind { Photo, Quote }

public sealed class Slide
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public SlideKind Kind { get; set; }
    public string FileName { get; set; } = "";
    public string Title { get; set; } = "";
    public string Text { get; set; } = "";
    public string Attribution { get; set; } = "";
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Album { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? Seconds { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public PhotoCrop? Crop { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool Cut { get; set; }
    [JsonIgnore]
    public string DisplayName => Kind == SlideKind.Photo ? (string.IsNullOrWhiteSpace(Title) ? Path.GetFileName(FileName) : Title) : Text.Replace('\n', ' ').Trim();
    [JsonIgnore]
    public string KindBadge => Kind == SlideKind.Photo ? "PHOTO" : "QUOTE";
    [JsonIgnore]
    public string Subtitle => Kind == SlideKind.Photo ? "Imported photo" : (string.IsNullOrWhiteSpace(Attribution) ? "Text quote · double-click to edit" : $"— {Attribution} · double-click to edit");
}

public sealed class AppState
{
    public List<ChecklistTask> DailyTasks { get; set; } = [];
    public List<ChecklistTask> OneTimeTasks { get; set; } = [];
    public List<ActivityEntry> Activities { get; set; } = [];
    public List<Slide> Slides { get; set; } = [];
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<string>? PhotoAlbums { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? PlayingAlbum { get; set; }
    public List<ReminderItem> Reminders { get; set; } = [];
    /// <summary>Alert defaults per reminder type, applied only to new reminders.</summary>
    public List<AlertPreset> AlertPresets { get; set; } = [];
    /// <summary>Last page inside the Reminder tab: "Reminders" or "Subscriptions".</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? ReminderPage { get; set; }
    public string SelectedTab { get; set; } = "Image";
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? StartPage { get; set; }
    public bool GlobalQuickAddEnabled { get; set; } = true;
    public string GlobalQuickAddShortcut { get; set; } = GlobalHotkeyShortcut.DefaultText;
    public int IntervalSeconds { get; set; } = 60;
    public bool AlwaysOnTop { get; set; } = true;
    public bool FillPhotos { get; set; }
    public bool StartWithWindows { get; set; }
    public double? Left { get; set; }
    public double? Top { get; set; }
    public double? Width { get; set; }
    public double? Height { get; set; }
    public bool TaskCalendarMode { get; set; }
    /// <summary>Pixels per hour on the task calendar, as Ctrl+wheel last left it.</summary>
    public double TaskHourHeight { get; set; } = TaskCalendarView.BaseHour;
    /// <summary>Colour calendar chips by task priority instead of by task.</summary>
    public bool TaskColorByPriority { get; set; }
    /// <summary>Colours the user mixed themselves, offered after the presets in the task editor.</summary>
    public List<string> CustomTaskColors { get; set; } = [];
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int AccentIndex { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Comfortable { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool ReduceMotion { get; set; }
    public int CalendarTransparency { get; set; } = 40;
    /// <summary>Bumped once per layout change that has to adjust a saved window size.</summary>
    public int LayoutRevision { get; set; }
    public List<MusicTrack> MusicTracks { get; set; } = [];
    public bool MusicShuffle { get; set; }
    public RepeatMode MusicRepeat { get; set; }
    public double MusicVolume { get; set; } = 0.7;
    public string? MusicTrackId { get; set; }
    public List<TimerDefinition> Timers { get; set; } = [new() { Minutes = 10 }];
    public int FocusMinutes { get; set; } = 25;
    public int ShortRestMinutes { get; set; } = 5;
    public int LongRestMinutes { get; set; } = 15;
    public List<PomodoroPreset> PomodoroPresets { get; set; } = [new()];
    public string? SelectedPomodoroPresetId { get; set; } = "classic";
    public PomodoroState? PomodoroRuntime { get; set; }
}

public sealed class TimerDefinition
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Label { get; set; }
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public int Minutes { get; set; } = 10;
    public CountdownState? Runtime { get; set; }
}

public sealed class PomodoroPreset
{
    public string Id { get; set; } = "classic";
    public string Name { get; set; } = "Classic 25 / 5";
    public int FocusMinutes { get; set; } = 25;
    public int ShortRestMinutes { get; set; } = 5;
    public int LongRestMinutes { get; set; } = 15;
    [JsonIgnore]
    public string Summary => $"{FocusMinutes} / {ShortRestMinutes} / {LongRestMinutes}m";
}

public sealed class LibraryStore
{
    private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };
    private static readonly JsonSerializerOptions ReadOptions = new()
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }
    };
    private static readonly string[] ImageExtensions = [".jpg", ".jpeg", ".png", ".bmp", ".gif", ".tif", ".tiff"];
    private const int DailyBackupsKept = 14;

    // DAYFRAME_DATA_DIR lets tests run against a throwaway library instead of the user's real one.
    public string Root { get; } = Environment.GetEnvironmentVariable("DAYFRAME_DATA_DIR") is { Length: > 0 } custom
        ? Path.GetFullPath(custom)
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Dayframe");
    public string PhotosDirectory => Path.Combine(Root, "Photos");
    public string BackupsDirectory => Path.Combine(Root, "Backups");
    private string StatePath => Path.Combine(Root, "library.json");

    /// <summary>Number of photos found in the Photos folder that the library had lost track of and re-added on load.</summary>
    public int RecoveredPhotoCount { get; private set; }
    public bool DailyResetOnLoad { get; private set; }
    public bool TaskDatesAddedOnLoad { get; private set; }
    private bool _legacyPrimary;

    public LibraryStore()
    {
        Directory.CreateDirectory(PhotosDirectory);
    }

    private string PreviousPath => Path.Combine(Root, "library.previous.json");

    private AppState ReadState(string path, bool deferDailyRollover)
    {
        using var stream = File.OpenRead(path);
        using var document = JsonDocument.Parse(stream);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object ||
            !root.EnumerateObject().Any(p => p.Value.ValueKind == JsonValueKind.Array &&
                p.Name is "Slides" or "Reminders" or "Timers" or "DailyTasks" or "OneTimeTasks" or "Activities" or "MusicTracks"))
            throw new InvalidDataException("The file has no Dayframe collections.");
        foreach (var collection in new[] { "Slides", "Reminders", "Timers", "DailyTasks", "OneTimeTasks", "MusicTracks", "PomodoroPresets" })
            if (root.TryGetProperty(collection, out var items) && (items.ValueKind != JsonValueKind.Array ||
                items.EnumerateArray().Any(item => item.ValueKind != JsonValueKind.Object)))
                throw new InvalidDataException($"Damaged {collection} collection.");
        var state = Deserialize(root);
        if (state.DailyTasks.Concat(state.OneTimeTasks).Any(t => string.IsNullOrWhiteSpace(t.Title)) ||
            state.Slides.Any(s => s.Kind == SlideKind.Photo ? string.IsNullOrWhiteSpace(s.FileName) : s.Text == null) ||
            state.MusicTracks.Any(t => string.IsNullOrWhiteSpace(t.Path)))
            throw new InvalidDataException("Incomplete library entries.");
        if (path == StatePath)
            _legacyPrimary = !root.TryGetProperty("OneTimeTasks", out _) && !root.TryGetProperty("Reminders", out _)
                && !root.TryGetProperty("DailyTasks", out _);
        var today = DateTime.Today;
        DailyResetOnLoad = state.DailyTasks.Any(t => t.Habit == null || t.ProgressDate.Date != today);
        TaskDatesAddedOnLoad = state.OneTimeTasks.Any(t => t.Complete && t.CompletedAt == null);
        Normalize(state, deferDailyRollover ? null : today);
        return state;
    }

    public AppState Load(Func<string, bool>? confirmRecovery = null, bool deferDailyRollover = false)
    {
        AppState? state = null;
        DailyResetOnLoad = TaskDatesAddedOnLoad = false;
        _legacyPrimary = false;
        bool primaryExists = File.Exists(StatePath);
        if (primaryExists)
        {
            try { state = ReadState(StatePath, deferDailyRollover); }
            catch (Exception ex) when (ex is JsonException or InvalidDataException or FormatException)
            {
                // A malformed primary must never displace a valid daily or rolling backup.
            }
        }
        if (state == null || _legacyPrimary)
        {
            var candidates = new List<string>();
            if (File.Exists(PreviousPath)) candidates.Add(PreviousPath);
            if (Directory.Exists(BackupsDirectory))
                candidates.AddRange(Directory.EnumerateFiles(BackupsDirectory, "library-*.json"));
            foreach (var path in candidates.OrderByDescending(File.GetLastWriteTimeUtc))
            {
                if (_legacyPrimary && File.GetLastWriteTimeUtc(path) <= File.GetLastWriteTimeUtc(StatePath)) continue;
                AppState candidate;
                try { candidate = ReadState(path, deferDailyRollover); }
                catch (Exception ex) when (ex is JsonException or IOException or InvalidDataException or UnauthorizedAccessException or FormatException)
                { continue; }
                if (_legacyPrimary && candidate.DailyTasks.Count + candidate.OneTimeTasks.Count + candidate.Reminders.Count == 0) continue;
                state = candidate;
                var reason = _legacyPrimary ? "A newer backup contains tasks or reminders missing from this older library."
                    : primaryExists ? "Dayframe could not read your library." : "Dayframe could not find your library.";
                var summary = $"{reason}\n\nRestore {Path.GetFileName(path)} from {File.GetLastWriteTime(path):dd MMM yyyy HH:mm}?\n\n" +
                    $"{state.Slides.Count} slides, {state.Reminders.Count} reminders, {state.DailyTasks.Count} daily tasks, {state.OneTimeTasks.Count} tasks.\n\n" +
                    "Dayframe will preserve the original file. Choose No to exit without saving.";
                if (confirmRecovery == null || !confirmRecovery(summary)) throw new OperationCanceledException();
                var temp = StatePath + ".recover";
                File.Copy(path, temp, true);
                if (primaryExists)
                    File.Replace(temp, StatePath, Path.Combine(Root, $"library-{(_legacyPrimary ? "legacy" : "unreadable")}-{Guid.NewGuid():N}.json"));
                else File.Move(temp, StatePath);
                break;
            }
            if (state == null && (primaryExists || candidates.Count > 0))
                throw new InvalidDataException($"No readable library was found. Your files were preserved in {Root}.");
            state ??= new AppState();
        }
        RecoverOrphanedPhotos(state);
        return state;
    }

    private static AppState Deserialize(JsonElement root)
    {
        var state = root.Deserialize<AppState>(ReadOptions) ?? throw new InvalidDataException("Empty library.");
        var activityIds = new HashSet<string>(StringComparer.Ordinal);
        if (state.Activities == null || state.Activities.Any(x => x == null || !x.Valid() || !activityIds.Add(x.Id)))
            throw new InvalidDataException("Damaged activity log.");
        if (root.TryGetProperty("DailyTasks", out var tasks))
        {
            if (tasks.ValueKind != JsonValueKind.Array) throw new InvalidDataException("Damaged Daily collection.");
            var ids = new HashSet<string>(StringComparer.Ordinal);
            int i = 0;
            foreach (var entry in tasks.EnumerateArray())
            {
                var task = state.DailyTasks[i++] ?? throw new InvalidDataException("Missing daily task.");
                // The constructor default is for a new task, not proof of progress in an old file.
                if (!entry.TryGetProperty("ProgressDate", out _)) task.ProgressDate = default;
                // Check-ins target an ID and the active date lives outside Days. Never let an
                // ambiguous backup silently attach another habit's results or erase a saved day.
                if (!string.IsNullOrEmpty(task.Id) && !ids.Add(task.Id))
                    throw new InvalidDataException("Duplicate Daily task ID.");
                if (task.Habit is { } h && (h.Start == default || h.Days == null ||
                    !entry.TryGetProperty("Id", out _) || string.IsNullOrWhiteSpace(task.Id) ||
                    task.ProgressDate == default || h.Days.ContainsKey(DateOnly.FromDateTime(task.ProgressDate)) ||
                    !entry.TryGetProperty("Target", out _) || !entry.TryGetProperty("Count", out _) ||
                    task.Target is < 1 or > 999 || task.Count < 0 || task.Count > task.Target ||
                    h.Days.Any(p => p.Key == default || p.Value.Target is < 1 or > 999 ||
                        p.Value.Count < 0 || p.Value.Count > p.Value.Target)))
                    throw new InvalidDataException("Damaged habit history.");
            }
        }
        return state;
    }

    private static void Normalize(AppState state, DateTime? day)
    {
        if (state.AccentIndex is < 0 or > 4) state.AccentIndex = 0;
        state.StartPage = TodayBuilder.NormalizeStartPage(state.StartPage);
        state.GlobalQuickAddShortcut = GlobalHotkeyShortcut.Normalize(state.GlobalQuickAddShortcut);
        state.DailyTasks = (state.DailyTasks ?? []).Where(task => task != null && !string.IsNullOrWhiteSpace(task.Title)).ToList();
        foreach (var task in state.DailyTasks) task.Normalize(day);
        state.OneTimeTasks = (state.OneTimeTasks ?? []).Where(task => task != null && !string.IsNullOrWhiteSpace(task.Title)).ToList();
        // ProgressDate on older one-time tasks is the creation date, not completion.
        // Give those completed tasks a full grace period from their first upgraded load.
        var loadedAt = DateTimeOffset.UtcNow;
        foreach (var task in state.OneTimeTasks)
        {
            task.Normalize(null);
            task.SetTaskProgress(task.Count, loadedAt);
        }
        state.Reminders ??= [];
        state.Reminders = state.Reminders.Where(item => item is not null).ToList();
        foreach (var item in state.Reminders) ReminderSchedule.Normalize(item);
        state.AlertPresets = (state.AlertPresets ?? []).Where(p => p != null && Enum.IsDefined(p.Kind))
            .GroupBy(p => p.Kind).Select(g => AlertPlan.PresetFor(g, g.Key)).ToList();
        if (state.ReminderPage is not ("Reminders" or "Subscriptions")) state.ReminderPage = null;
        state.Slides ??= [];
        state.Slides = state.Slides.Where(slide => slide is not null).ToList();
        Gallery.Normalize(state);
        // Music is referenced where the user keeps it, so an entry whose file has gone stays in the
        // list and is marked when it fails to play. Only entries with no path at all are dropped.
        state.MusicTracks = (state.MusicTracks ?? []).Where(track => track is not null && !string.IsNullOrWhiteSpace(track.Path)).ToList();
        state.MusicVolume = Math.Clamp(state.MusicVolume, 0, 1);
        if (!Enum.IsDefined(state.MusicRepeat)) state.MusicRepeat = RepeatMode.Off;
        state.TaskHourHeight = TaskCalendarView.ClampHourHeight(state.TaskHourHeight);
        // Mixed colours are deduplicated against each other and against the presets, so the picker
        // never shows the same swatch twice, and capped where the editor stops offering "+".
        state.CustomTaskColors = (state.CustomTaskColors ?? [])
            .Select(TaskPalette.Clean).OfType<string>().Distinct()
            .Where(hex => !TaskPalette.Presets.Any(preset => preset.Hex == hex))
            .Take(TaskPalette.MaxCustom).ToList();
        state.IntervalSeconds = Math.Clamp(state.IntervalSeconds, 5, 86400);
        state.Timers ??= [new() { Minutes = 10 }];
        state.Timers = state.Timers.Where(timer => timer is not null).ToList();
        foreach (var timer in state.Timers) timer.Minutes = Math.Clamp(timer.Minutes, 1, 999);
        state.FocusMinutes = Math.Clamp(state.FocusMinutes, 1, 999);
        state.ShortRestMinutes = Math.Clamp(state.ShortRestMinutes, 1, 999);
        state.LongRestMinutes = Math.Clamp(state.LongRestMinutes, 1, 999);
        state.PomodoroPresets ??= [new()];
        state.PomodoroPresets = state.PomodoroPresets.Where(preset => preset is not null).ToList();
        if (state.PomodoroPresets.Count == 0) state.PomodoroPresets.Add(new());
        foreach (var preset in state.PomodoroPresets)
        {
            preset.FocusMinutes = Math.Clamp(preset.FocusMinutes, 1, 999);
            preset.ShortRestMinutes = Math.Clamp(preset.ShortRestMinutes, 1, 999);
            preset.LongRestMinutes = Math.Clamp(preset.LongRestMinutes, 1, 999);
        }
    }

    // Removing a slide deletes its copy, so a photo file with no slide means the library lost track of it
    // (for example, an older settings file was saved over a newer one). Put it back rather than lose it.
    private void RecoverOrphanedPhotos(AppState state)
    {
        RecoveredPhotoCount = 0;
        var known = new HashSet<string>(state.Slides.Where(s => s.Kind == SlideKind.Photo).Select(s => Path.GetFileName(s.FileName)), StringComparer.OrdinalIgnoreCase);
        Dictionary<long, List<string>>? sizes = null;
        static byte[] Digest(string path)
        {
            using var stream = File.OpenRead(path);
            return System.Security.Cryptography.SHA256.HashData(stream);
        }
        foreach (var file in Directory.EnumerateFiles(PhotosDirectory).OrderBy(File.GetCreationTimeUtc))
        {
            var name = Path.GetFileName(file);
            if (known.Contains(name) || !ImageExtensions.Contains(Path.GetExtension(file).ToLowerInvariant())) continue;
            // Only hash untracked files with a same-size candidate. Intentionally repeated
            // slides in the library remain untouched, as do all original files on disk.
            sizes ??= known.Select(n => Path.Combine(PhotosDirectory, n)).Where(File.Exists)
                .GroupBy(p => new FileInfo(p).Length).ToDictionary(g => g.Key, g => g.ToList());
            long length = new FileInfo(file).Length;
            if (sizes.TryGetValue(length, out var matches))
            {
                var hash = Digest(file);
                if (matches.Any(p => Digest(p).SequenceEqual(hash))) continue;
            }
            else sizes[length] = matches = [];
            matches.Add(file);
            state.Slides.Add(new Slide { Kind = SlideKind.Photo, FileName = name, Title = "Recovered photo" });
            RecoveredPhotoCount++;
        }
    }

    public void Save(AppState state)
    {
        Directory.CreateDirectory(Root);
        KeepDailyBackup();
        var temporary = StatePath + ".tmp";
        using (var output = File.Create(temporary)) JsonSerializer.Serialize(output, state, WriteOptions);
        if (File.Exists(StatePath)) File.Replace(temporary, StatePath, PreviousPath);
        else File.Move(temporary, StatePath);
    }

    private void KeepDailyBackup()
    {
        try
        {
            if (!File.Exists(StatePath)) return;
            Directory.CreateDirectory(BackupsDirectory);
            var today = Path.Combine(BackupsDirectory, $"library-{DateTime.Now:yyyyMMdd}.json");
            if (File.Exists(today)) return;
            File.Copy(StatePath, today);
            foreach (var old in Directory.GetFiles(BackupsDirectory, "library-????????.json")
                .Where(path => DateTime.TryParseExact(Path.GetFileNameWithoutExtension(path), "'library-'yyyyMMdd",
                    System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out _))
                .OrderByDescending(f => f).Skip(DailyBackupsKept))
                File.Delete(old);
        }
        catch
        {
            // A missed daily backup must never block saving the library itself.
        }
    }

    public string GetPhotoPath(Slide slide) => Path.Combine(PhotosDirectory, Path.GetFileName(slide.FileName));

    public Slide ImportPhoto(string originalPath)
    {
        // Decode before copying so unsupported or damaged images are not added to the library.
        using (var stream = File.OpenRead(originalPath))
        {
            BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        }
        var extension = Path.GetExtension(originalPath).ToLowerInvariant();
        var fileName = $"{Guid.NewGuid():N}{extension}";
        File.Copy(originalPath, Path.Combine(PhotosDirectory, fileName));
        return new Slide { Kind = SlideKind.Photo, FileName = fileName, Title = Path.GetFileNameWithoutExtension(originalPath) };
    }

    public void DeletePhotoCopy(Slide slide)
    {
        if (slide.Kind != SlideKind.Photo || string.IsNullOrWhiteSpace(slide.FileName)) return;
        var path = GetPhotoPath(slide);
        if (File.Exists(path)) File.Delete(path);
    }

    /// <summary>Writes the settings and every photo copy into a single .zip file.</summary>
    public void ExportBackup(AppState state, string zipPath)
    {
        var temporary = zipPath + ".tmp";
        if (File.Exists(temporary)) File.Delete(temporary);
        using (var zip = ZipFile.Open(temporary, ZipArchiveMode.Create))
        {
            using (var writer = new StreamWriter(zip.CreateEntry("library.json").Open()))
                writer.Write(JsonSerializer.Serialize(state, WriteOptions));
            foreach (var slide in state.Slides.Where(s => s.Kind == SlideKind.Photo))
            {
                var path = GetPhotoPath(slide);
                if (File.Exists(path)) zip.CreateEntryFromFile(path, "Photos/" + Path.GetFileName(path));
            }
        }
        File.Move(temporary, zipPath, true);
    }

    /// <summary>Reads a backup and copies its photos into the library. Existing photo files are never overwritten.</summary>
    public AppState ImportBackup(string zipPath, DateTime? referenceDay = null)
    {
        using var zip = ZipFile.OpenRead(zipPath);
        var entry = zip.GetEntry("library.json") ?? throw new InvalidDataException("This file is not a Dayframe backup.");
        AppState state;
        using (var stream = entry.Open())
        using (var document = JsonDocument.Parse(stream))
            state = Deserialize(document.RootElement);
        Normalize(state, referenceDay ?? DateTime.Today);
        foreach (var photo in zip.Entries.Where(e => e.FullName.StartsWith("Photos/", StringComparison.OrdinalIgnoreCase) && e.Name.Length > 0))
        {
            var target = Path.Combine(PhotosDirectory, Path.GetFileName(photo.Name));
            if (!File.Exists(target)) photo.ExtractToFile(target);
        }
        return state;
    }
}
