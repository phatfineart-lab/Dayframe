using Dayframe;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Interop;
using System.Windows.Threading;

internal static class Program
{
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(System.IntPtr hwnd, int index);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(System.IntPtr hwnd, System.IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")]
    private static extern System.IntPtr GetWindow(System.IntPtr hwnd, uint command);

    private static bool IsNativeTopmost(System.IntPtr hwnd) => (GetWindowLong(hwnd, -20) & 8) != 0;
    private static bool IsAbove(System.IntPtr first, System.IntPtr second)
    {
        for (var current = GetWindow(first, 2); current != System.IntPtr.Zero; current = GetWindow(current, 2))
            if (current == second) return true;
        return false;
    }
    [System.STAThread]
    private static int Main(string[] args) => QuietDesktop.Run(args, RunSuite);
    private static void RunSuite(string[] args)
    {
        if (args.SequenceEqual(new[] { "--check-isolation" })) return;
        if (args.SequenceEqual(new[] { "--whisper-readback" })) { WhisperUiChecks.Readback(); return; }
        if (args.Length == 3 && args[0] == "--timer-state-child")
        {
            TimerPersistenceChecks.RunChild(args[1], args[2]);
            return;
        }
        // Never touch the user's real library: every MainWindow loads and saves %LOCALAPPDATA%\Dayframe otherwise.
        var dataDir = Path.Combine(Path.GetTempPath(), "DayframeSmoke-" + System.Guid.NewGuid().ToString("N"));
        System.Environment.SetEnvironmentVariable("DAYFRAME_DATA_DIR", dataDir);
        if (args.SequenceEqual(new[] { "--lyrics-online" }))
        {
            LyricChecks.CheckOnline().GetAwaiter().GetResult();
            return;
        }
        try
        {
            if (args.Length == 2 && args[0] == "--timer-alarm") { TimerAlarmChecks.Logic(); TimerAlarmChecks.Ui(dataDir, args[1]); }
            else if (args.Length == 2 && args[0] == "--whisper-ui") WhisperUiChecks.Run(dataDir, args[1]);
            else if (args.Length == 2 && args[0] == "--gallery") VisualReview.Run(dataDir, args[1], true);
            else if (args.Length == 2 && args[0] == "--calendar") VisualReview.Run(dataDir, args[1], calendarOnly: true);
            else if (args.Length == 2 && args[0] == "--window") VisualReview.Run(dataDir, args[1], windowOnly: true);
            else if (args.Length == 2 && args[0] == "--visual") VisualReview.Run(dataDir, args[1]);
            else Run(args, dataDir);
        }
        finally { try { Directory.Delete(dataDir, true); } catch { } }
    }

    private static void SeedLibrary(string dataDir)
    {
        var photos = Path.Combine(dataDir, "Photos");
        Directory.CreateDirectory(photos);
        WriteTestPng(Path.Combine(photos, "seeded.png"), Colors.SeaGreen);
        // Present on disk but missing from library.json: must be recovered on load.
        WriteTestPng(Path.Combine(photos, "orphan.png"), Colors.Goldenrod);
        var state = new AppState();
        state.Slides.Add(new Slide { Kind = SlideKind.Photo, FileName = "seeded.png", Title = "Seeded" });
        File.WriteAllText(Path.Combine(dataDir, "library.json"), JsonSerializer.Serialize(state));
    }

    private static void WriteTestPng(string path, Color color)
    {
        const int size = 64;
        var pixels = new byte[size * size * 4];
        for (var i = 0; i < pixels.Length; i += 4) { pixels[i] = color.B; pixels[i + 1] = color.G; pixels[i + 2] = color.R; pixels[i + 3] = 255; }
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(size, size, 96, 96, PixelFormats.Bgra32, null, pixels, size * 4)));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }

    private static void Run(string[] args, string dataDir)
    {
        RecoveryChecks.Run(dataDir);
        Phase6Checks.Logic();
        Phase7Checks.AlertLogic();
        Phase7Checks.SubscriptionLogic();
        Phase7Checks.QaRegressions();
        Phase8Checks.Logic();
        Phase8Checks.Storage(dataDir);
        ActivityChecks.Run(dataDir);
        TimerAlarmChecks.Logic();
        TimerPersistenceChecks.Logic();
        MusicChecks.Logic();
        LyricChecks.Run(dataDir).GetAwaiter().GetResult();
        TimerPersistenceChecks.RestartProcesses(dataDir);
        SeedLibrary(dataDir);
        var store = new LibraryStore();
        if (!string.Equals(store.Root, Path.GetFullPath(dataDir), System.StringComparison.OrdinalIgnoreCase))
            throw new System.Exception("Smoke check is not using its isolated library.");
        ReminderChecks.Logic(store);
        var loaded = store.Load();
        if (loaded.Slides.Count != 2)
            throw new System.Exception("Orphaned photo was not recovered.");
        loaded.StartWithWindows = true;
        var backupPath = Path.Combine(dataDir, "backup.zip");
        store.ExportBackup(loaded, backupPath);
        File.Delete(Path.Combine(store.PhotosDirectory, "orphan.png"));
        var fromBackup = store.ImportBackup(backupPath);
        if (fromBackup.Slides.Count != 2 || !fromBackup.StartWithWindows || !File.Exists(Path.Combine(store.PhotosDirectory, "orphan.png")))
            throw new System.Exception("Backup did not round-trip photos and settings.");
        File.Delete(backupPath);

        var countdown = new CountdownClock(System.TimeSpan.FromMilliseconds(20));
        var parallel = new CountdownClock(System.TimeSpan.FromMilliseconds(180));
        countdown.Start();
        parallel.Start();
        System.Threading.Thread.Sleep(40);
        if (!countdown.Tick() || countdown.Remaining != System.TimeSpan.Zero || parallel.Tick() || parallel.Remaining <= System.TimeSpan.Zero)
            throw new System.Exception("Independent countdowns did not keep separate time.");
        parallel.Pause();
        var pausedRemaining = parallel.Remaining;
        System.Threading.Thread.Sleep(30);
        if (parallel.Remaining != pausedRemaining) throw new System.Exception("Paused countdown kept running.");
        var pomodoro = new PomodoroSession();
        pomodoro.SetDurations(42, 7, 20);
        if (pomodoro.Clock.Remaining != System.TimeSpan.FromMinutes(42)) throw new System.Exception("Custom focus length was not applied.");
        for (var round = 1; round <= 4; round++)
        {
            pomodoro.Advance();
            if (pomodoro.Round != round || pomodoro.Phase != (round == 4 ? PomodoroPhase.LongBreak : PomodoroPhase.ShortBreak))
                throw new System.Exception("Pomodoro rest phase was incorrect.");
            if (pomodoro.Clock.Remaining != System.TimeSpan.FromMinutes(round == 4 ? 20 : 7))
                throw new System.Exception("Custom rest length was not applied.");
            pomodoro.Advance();
        }
        if (pomodoro.Phase != PomodoroPhase.Focus || pomodoro.Round != 1 || pomodoro.Clock.Remaining != System.TimeSpan.FromMinutes(42))
            throw new System.Exception("Pomodoro did not return to focus.");
        var savedState = new AppState();
        var legacyState = JsonSerializer.Deserialize<AppState>("{\"Slides\":[],\"IntervalSeconds\":60}")!;
        if (legacyState.Timers.Count != 1 || legacyState.PomodoroPresets.Count != 1)
            throw new System.Exception("Older libraries did not receive safe timer defaults.");
        savedState.Timers.Add(new TimerDefinition { Minutes = 30 });
        savedState.PomodoroPresets.Add(new PomodoroPreset { Id = "custom", Name = "Long focus", FocusMinutes = 42, ShortRestMinutes = 7, LongRestMinutes = 20 });
        var restored = JsonSerializer.Deserialize<AppState>(JsonSerializer.Serialize(savedState))!;
        if (restored.Timers.Count != 2 || restored.Timers[1].Minutes != 30 || restored.PomodoroPresets[1].FocusMinutes != 42)
            throw new System.Exception("Timers or presets did not persist.");
        var app = new App();
        app.InitializeComponent();
        var editor = new QuoteEditorWindow("Keep going", "Family");
        if (editor.Quote != "Keep going" || editor.Attribution != "Family") throw new System.Exception("Quote editor values did not initialize.");
        var window = new MainWindow { ShowActivated = false };
        var focusTick = (DispatcherTimer)typeof(MainWindow).GetField("_focusTick", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(window)!;
        var pipeName = "Dayframe.Smoke." + System.Guid.NewGuid().ToString("N");
        using var importServer = new PhotoImportServer(window.Dispatcher, window.ImportPhotoFromCommand, pipeName);
        importServer.Start();
        Task<string>? importCheck = null;
        System.Console.WriteLine($"ShowInTaskbar before Loaded: {window.ShowInTaskbar}");
        var photo = (Image)window.FindName("PhotoImage")!;
        var chrome = (Grid)window.FindName("ChromeOverlay")!;
        var scale = (ScaleTransform)((TransformGroup)photo.RenderTransform).Children[0];
        var setChrome = typeof(MainWindow).GetMethod("SetChromeVisible", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var trayField = typeof(MainWindow).GetField("_tray", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var setPanel = typeof(MainWindow).GetMethod("SetPanelOpen", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var togglePin = typeof(MainWindow).GetMethod("Pin_Click", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var panel = (System.Windows.Controls.Border)window.FindName("SidePanel")!;
        var startupBox = (System.Windows.Controls.CheckBox)window.FindName("StartWithWindowsBox")!;
        var timerInput = (TextBox)window.FindName("TimerMinutesBox")!;
        var timerList = (ItemsControl)window.FindName("TimerItemsControl")!;
        var addTimer = typeof(MainWindow).GetMethod("TimerAdd_Click", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var removeTimer = typeof(MainWindow).GetMethod("TimerRemove_Click", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var savePreset = typeof(MainWindow).GetMethod("SavePreset_Click", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var deletePreset = typeof(MainWindow).GetMethod("DeletePreset_Click", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var focusInput = (TextBox)window.FindName("FocusMinutesBox")!;
        var shortInput = (TextBox)window.FindName("ShortRestMinutesBox")!;
        var longInput = (TextBox)window.FindName("LongRestMinutesBox")!;
        var presetName = (TextBox)window.FindName("PresetNameBox")!;
        var presetBox = (ListBox)window.FindName("PresetBox")!;
        var panelScroller = (ScrollViewer)window.FindName("PanelScroller")!;
        System.Exception? failure = null;
        var phase = 0;
        var imageWidth = window.Width;
        var initialTimerCount = 0;
        var initialPresetCount = 0;
        var addedTimers = new List<TimerRow>();
        var timer = new DispatcherTimer { Interval = System.TimeSpan.FromMilliseconds(1800) };
        timer.Tick += (_, _) =>
        {
            try
            {
                if (phase == 0)
                {
                    if (focusTick.IsEnabled) throw new System.Exception("Idle focus timer still polling.");
                    var primary = Path.Combine(dataDir, "library.json");
                    var original = File.ReadAllText(primary);
                    window.SelectPage("Music");
                    window.SelectPage("Settings");
                    if (File.ReadAllText(primary) != original) throw new System.Exception("Tab switches wrote immediately.");
                    window.SelectPage("Image");
                    CompactLayoutChecks.Ui(window);
                    var hwnd = new WindowInteropHelper(window).Handle;
                    if (!window.Topmost || !IsNativeTopmost(hwnd)) throw new System.Exception("Pinned window was not topmost on launch.");
                    var peer = new System.Windows.Window { Width = 160, Height = 120, Left = window.Left, Top = window.Top, WindowStyle = System.Windows.WindowStyle.None, ShowInTaskbar = false, ShowActivated = false };
                    peer.Show();
                    var peerHwnd = new WindowInteropHelper(peer).Handle;
                    if (IsNativeTopmost(peerHwnd) || !IsAbove(hwnd, peerHwnd)) throw new System.Exception("A normal window appeared above pinned Dayframe.");
                    peer.Close();
                    if (!SetWindowPos(hwnd, new System.IntPtr(-2), 0, 0, 0, 0, 0x0013)) throw new System.Exception("Could not simulate native topmost loss.");
                    if (IsNativeTopmost(hwnd)) throw new System.Exception("Could not reproduce native topmost loss.");
                    System.Console.WriteLine($"ShowInTaskbar after Loaded: {window.ShowInTaskbar}; tray present: {trayField.GetValue(window) is not null}");
                    if (window.ShowInTaskbar) throw new System.Exception("Release window appeared in taskbar.");
                    var tray = trayField.GetValue(window);
                    if (tray is null || tray.GetType().GetProperty("Visible")?.GetValue(tray) is not true)
                        throw new System.Exception("Tray icon is not visible.");
                    System.Console.WriteLine($"Photo loaded: {photo.Source is not null}; animated scale: {scale.ScaleX:F6}");
                    System.Console.WriteLine($"Animated property: {scale.HasAnimatedProperties}");
                    if (photo.Source is null || scale.ScaleX <= 1.025)
                        throw new System.Exception("Photo was not loaded or animated.");
                    if (startupBox.IsChecked != StartupRegistration.IsEnabled())
                        throw new System.Exception("Startup option does not reflect this executable's registration.");
                    initialTimerCount = timerList.Items.Count;
                    initialPresetCount = presetBox.Items.Count;
                    foreach (var minutes in new[] { 15, 30 })
                    {
                        timerInput.Text = minutes.ToString();
                        addTimer.Invoke(window, [window, new System.Windows.RoutedEventArgs()]);
                        var added = (TimerRow)timerList.Items[timerList.Items.Count - 1];
                        if (!added.Clock.IsRunning) throw new System.Exception("Added timer did not start.");
                        addedTimers.Add(added);
                    }
                    if (timerList.Items.Count != initialTimerCount + 2)
                        throw new System.Exception("Multiple timers were not displayed.");
                    if (!focusTick.IsEnabled) throw new System.Exception("Running timers have no active clock.");
                    setChrome.Invoke(window, [false, false]);
                    if (chrome.Opacity != 0) throw new System.Exception("Photo-only mode did not hide controls.");
                    setChrome.Invoke(window, [true, true]);
                    imageWidth = window.Width;
                    setPanel.Invoke(window, [true]);
                    if (panel.Visibility != System.Windows.Visibility.Visible || window.Width != imageWidth)
                        throw new System.Exception("Focus tab did not replace the image.");
                    phase = 1;
                    timer.Interval = System.TimeSpan.FromMilliseconds(420);
                }
                else
                {
                    if (phase == 1)
                    {
                        if (!IsNativeTopmost(new WindowInteropHelper(window).Handle)) throw new System.Exception("Pinned state was not restored after native topmost loss.");
                        if (panel.Opacity < 0.95) throw new System.Exception("Side panel did not fade in.");
                        ReminderChecks.Ui(window, args.Length == 2 ? Path.GetDirectoryName(args[1])! : Path.Combine(dataDir, "previews"));
                        if (args.Length == 2 && args[0] == "--preview")
                        {
                            Capture(window, args[1]);
                            panelScroller.ScrollToEnd();
                            window.UpdateLayout();
                            Capture(window, Path.Combine(Path.GetDirectoryName(args[1])!, Path.GetFileNameWithoutExtension(args[1]) + "-settings.png"));
                        }
                        if (addedTimers.Any(t => !t.Clock.IsRunning)) throw new System.Exception("Tab navigation stopped a running timer.");
                        foreach (var added in addedTimers)
                            removeTimer.Invoke(window, [new Button { Tag = added }, new System.Windows.RoutedEventArgs()]);
                        if (timerList.Items.Count != initialTimerCount)
                            throw new System.Exception("Removing timers did not restore the list.");
                        if (focusTick.IsEnabled) throw new System.Exception("Removed timers left a running clock.");
                        System.Console.WriteLine("Background work: idle clock off, active deadlines on, stopped after removal, page changes coalesced.");
                        focusInput.Text = "42";
                        shortInput.Text = "7";
                        longInput.Text = "20";
                        presetName.Text = "Smoke preset " + System.Guid.NewGuid().ToString("N");
                        savePreset.Invoke(window, [window, new System.Windows.RoutedEventArgs()]);
                        if (presetBox.Items.Count != initialPresetCount + 1 || presetBox.SelectedItem is not PomodoroPreset newPreset || newPreset.FocusMinutes != 42)
                            throw new System.Exception("Pomodoro preset was not saved.");
                        var otherPreset = presetBox.Items.Cast<PomodoroPreset>().First(p => p != newPreset);
                        presetBox.SelectedItem = otherPreset;
                        presetBox.SelectedItem = newPreset;
                        if (focusInput.Text != "42" || shortInput.Text != "7" || longInput.Text != "20")
                            throw new System.Exception("Selecting a saved preset did not restore its lengths.");
                        deletePreset.Invoke(window, [window, new System.Windows.RoutedEventArgs()]);
                        if (presetBox.Items.Count != initialPresetCount)
                            throw new System.Exception("Pomodoro preset was not deleted.");
                        setPanel.Invoke(window, [false]);
                        phase = 2;
                        return;
                    }
                    if (panel.Visibility != System.Windows.Visibility.Collapsed)
                        throw new System.Exception("Side panel did not close.");
                    if (window.Width != imageWidth)
                        throw new System.Exception("Closing the side panel did not restore the image width.");
                    if (phase == 2)
                    {
                        setChrome.Invoke(window, [true, true]);
                        phase = 3;
                        return;
                    }
                    if (phase == 3)
                    {
                        if (chrome.Opacity < 0.95) throw new System.Exception("Hover controls did not fade in.");
                        importCheck = Task.Run(() => CheckHeadlessImport(dataDir, pipeName));
                        phase = 4;
                        return;
                    }
                    if (phase == 4)
                    {
                        if (importCheck is null || !importCheck.IsCompleted) return;
                        importCheck.GetAwaiter().GetResult();
                        togglePin.Invoke(window, [window, new System.Windows.RoutedEventArgs()]);
                        if (window.Topmost || IsNativeTopmost(new WindowInteropHelper(window).Handle)) throw new System.Exception("Unpin did not clear topmost state.");
                        phase = 5;
                        timer.Interval = System.TimeSpan.FromMilliseconds(2300);
                        return;
                    }
                    if (phase == 5)
                    {
                        if (IsNativeTopmost(new WindowInteropHelper(window).Handle)) throw new System.Exception("Topmost guard ignored unpin.");
                        togglePin.Invoke(window, [window, new System.Windows.RoutedEventArgs()]);
                        phase = 6;
                        timer.Interval = System.TimeSpan.FromMilliseconds(420);
                        return;
                    }
                    if (!window.Topmost || !IsNativeTopmost(new WindowInteropHelper(window).Handle)) throw new System.Exception("Repinning did not restore topmost state.");
                    timer.Stop();
                    window.Close();
                    app.Shutdown();
                }
            }
            catch (System.Exception ex)
            {
                failure = ex;
                timer.Stop();
                window.Close();
                app.Shutdown();
            }
        };
        timer.Start();
        app.Run(window);
        if (failure != null) throw failure;
        var importedId = importCheck!.GetAwaiter().GetResult();
        var reloaded = new LibraryStore().Load();
        var imported = reloaded.Slides.SingleOrDefault(slide => slide.Id == importedId);
        if (imported is null || !File.Exists(Path.Combine(store.PhotosDirectory, imported.FileName)))
            throw new System.Exception("Headless import did not persist after the window closed.");
        System.Console.WriteLine("Windows notification shown event: " + ReminderChecks.NotificationShown);
        System.Console.WriteLine("Pinned window recovery and unpin, isolated library, headless import and errors, photo recovery, backup round-trip, quote editor, photo motion, tray, parallel timers, Pomodoro presets, persistence, and side panel checks passed.");
    }

    private static string CheckHeadlessImport(string dataDir, string pipeName)
    {
        var source = Path.Combine(dataDir, "quote thử headless.png");
        WriteTestPng(source, Colors.CornflowerBlue);
        var script = Path.GetFullPath(Path.Combine(System.AppContext.BaseDirectory, "../../../../../Import-DayframePhoto.ps1"));
        var success = RunImportScript(script, source, pipeName);
        if (success.ExitCode != 0) throw new System.Exception("Import command failed: " + success.Output);
        using var json = JsonDocument.Parse(success.Output);
        if (!json.RootElement.GetProperty("Success").GetBoolean()) throw new System.Exception("Import did not return success.");
        var id = json.RootElement.GetProperty("SlideId").GetString()!;
        var invalid = Path.Combine(dataDir, "invalid.png");
        File.WriteAllText(invalid, "not an image");
        var rejected = RunImportScript(script, invalid, pipeName);
        if (rejected.ExitCode == 0) throw new System.Exception("Invalid image was accepted.");
        var afterError = RunImportScript(script, source, pipeName);
        if (afterError.ExitCode != 0) throw new System.Exception("Server stopped after an invalid image: " + afterError.Output);
        return id;
    }

    private static string ResolvePowerShell()
    {
        var pathVar = System.Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var dir in pathVar.Split(Path.PathSeparator, System.StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = Path.Combine(dir.Trim(), "pwsh.exe");
            if (File.Exists(candidate)) return candidate;
        }
        return "powershell.exe";
    }

    private static (int ExitCode, string Output) RunImportScript(string script, string image, string pipeName)
    {
        var shell = ResolvePowerShell();
        var start = new ProcessStartInfo(shell) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        if (shell.EndsWith("powershell.exe", System.StringComparison.OrdinalIgnoreCase))
        {
            start.ArgumentList.Add("-ExecutionPolicy");
            start.ArgumentList.Add("Bypass");
        }
        foreach (var argument in new[] { "-NoProfile", "-File", script, "-Path", image, "-PipeName", pipeName, "-NoStart" }) start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new System.Exception("Could not start import command.");
        var output = process.StandardOutput.ReadToEnd();
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, string.IsNullOrWhiteSpace(output) ? error : output);
    }

    private static void Capture(MainWindow window, string path)
    {
        window.UpdateLayout();
        var bitmap = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(window);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }
}
