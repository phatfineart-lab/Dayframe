using Dayframe;
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

internal static class WhisperUiChecks
{
    public static void Run(string directory, string fixture)
    {
        var store = new LibraryStore();
        var song = Path.Combine(directory, "Thử [Whisper] & lyrics" + Path.GetExtension(fixture));
        File.Copy(fixture, song);
        var first = MusicTrack.FromFile(song);
        var second = MusicTrack.FromFile(Path.Combine(directory, "Another song.wav"));
        store.Save(new AppState { Width = 348, Height = 440, SelectedTab = "Music",
            LayoutRevision = 2, AlwaysOnTop = false, MusicTracks = [first, second] });

        InWindow(async window =>
        {
            void Click(string name) => ((Button)window.FindName(name)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var button = (Button)window.FindName("LyricsWhisper");
            window.SelectPage("Music");
            Click("OpenLyrics");
            window.UpdateLayout();
            if (!button.IsVisible) throw new Exception("Whisper is missing from the Lyrics sources.");
            Click("LyricsWhisper");
            if (!Equals(button.Content, "Cancel Whisper")) throw new Exception("Whisper did not start.");
            Click("LyricsWhisper");
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
            while (!Equals(button.Content, "Whisper offline")) await Task.Delay(20, timeout.Token);
            if (store.Load().MusicTracks[0].Lyrics != null) throw new Exception("Cancel persisted a partial result.");

            Click("LyricsWhisper");
            window.SelectPage("Focus");
            while (Equals(button.Content, "Cancel Whisper")) await Task.Delay(50, timeout.Token);
            var tracks = store.Load().MusicTracks;
            var saved = tracks[0].Lyrics;
            if (saved?.Source != "Whisper offline" || tracks[1].Lyrics != null)
                throw new Exception("Background transcription was not saved on the originating track.");
            var cues = LyricReader.Parse(saved.Text);
            if (cues.Count < 2 || cues.Any(c => c.At == null) ||
                !cues.Select(c => c.At).SequenceEqual(cues.Select(c => c.At).Order()))
                throw new Exception("Expected multiple ordered, timestamped lyric lines from the sung fixture.");
            Console.WriteLine($"Whisper generated {cues.Count} timed lines, last starts at {cues[^1].At}.");
        });

        File.Delete(song); // A fresh reader must work without access to the original audio.
        var exe = Environment.ProcessPath ?? throw new Exception("Missing smoke executable path.");
        var start = new ProcessStartInfo(exe) { UseShellExecute = false };
        if (Path.GetFileNameWithoutExtension(exe).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            start.ArgumentList.Add(Assembly.GetExecutingAssembly().Location);
        start.ArgumentList.Add("--whisper-readback");
        using var child = Process.Start(start) ?? throw new Exception("Could not start fresh reader.");
        if (!child.WaitForExit(30000) || child.ExitCode != 0) throw new Exception("New process could not reopen stored lyrics.");
    }

    public static void Readback()
    {
        // This command is used only by Run, with the test's temporary library inherited by the child.
        string? dir = Environment.GetEnvironmentVariable("DAYFRAME_DATA_DIR");
        if (dir == null || !Path.GetFileName(dir).StartsWith("DayframeSmoke-", StringComparison.Ordinal) ||
            Path.GetDirectoryName(Path.GetFullPath(dir)) != Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath())))
            throw new Exception("Readback requires an isolated smoke-test library.");
        InWindow(window =>
        {
            window.SelectPage("Music");
            ((Button)window.FindName("OpenLyrics")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var saved = new LibraryStore().Load().MusicTracks[0].Lyrics!;
            var lines = (StackPanel)window.FindName("LyricsLines");
            if (((TextBlock)window.FindName("LyricsCredit")).Text != "Synced  ·  Whisper offline" ||
                !lines.Children.Cast<TextBlock>().Select(l => l.Text).SequenceEqual(LyricReader.Parse(saved.Text).Select(l => l.Text)))
                throw new Exception("Stored lyrics were not rendered in the fresh process.");
            Console.WriteLine("Fresh WPF process reopened the saved synced lyrics with the audio file unavailable.");
            return Task.CompletedTask;
        });
    }

    private static void InWindow(Func<MainWindow, Task> check)
    {
        var app = new App(); app.InitializeComponent();
        var window = new MainWindow { ShowActivated = false };
        Exception? failure = null;
        window.Loaded += async (_, _) =>
        {
            try
            {
                await window.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
                await check(window);
            }
            catch (Exception ex) { failure = ex; }
            finally { window.Close(); app.Shutdown(); }
        };
        app.Run(window);
        if (failure != null) throw new Exception("Offline Whisper UI test failed.", failure);
    }
}
