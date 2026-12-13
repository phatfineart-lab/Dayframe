using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;

namespace Dayframe;

internal static class OfflineWhisper
{
    internal const string Source = "Whisper offline";
    private const string ModelFile = "ggml-tiny-q5_1.bin";

    internal static async Task<SavedLyrics> TranscribeAsync(string path, CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        if (!File.Exists(path)) throw new FileNotFoundException("The song file could not be found.");
        string modelFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "capcut-bridge", "models");
        if (!File.Exists(Path.Combine(modelFolder, ModelFile)))
            throw new FileNotFoundException($"The CapCut Bridge Whisper model ({ModelFile}) could not be found.");

        var installed = Path.Combine(Path.GetPathRoot(Environment.SystemDirectory)!, "ffmpeg", "bin", "ffmpeg.exe");
        if (!File.Exists(installed))
        {
            installed = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)
                .Select(folder => folder.Trim().Trim('"')).Where(Path.IsPathFullyQualified)
                .Select(folder => Path.Combine(folder, "ffmpeg.exe")).FirstOrDefault(File.Exists)
                ?? throw new FileNotFoundException("FFmpeg with the Whisper filter could not be found.");
        }

        var start = new ProcessStartInfo(installed) {
            WorkingDirectory = modelFolder, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8
        };
        // A fixed model filename in the working directory keeps all user paths out of the filter expression.
        string filter = $"whisper=model={ModelFile}:use_gpu=false:language=auto:queue=15:destination='pipe\\:1':format=srt";
        foreach (string arg in new[] { "-nostdin", "-hide_banner", "-loglevel", "error",
                     "-protocol_whitelist", "file,pipe", "-i", Path.GetFullPath(path),
                     "-map", "0:a:0", "-af", filter, "-f", "null", "-" })
            start.ArgumentList.Add(arg);

        using var process = new Process { StartInfo = start };
        try { process.Start(); }
        catch (Win32Exception ex) { throw new IOException("Windows could not start FFmpeg.", ex); }
        using var registration = cancel.Register(() =>
        {
            try { if (!process.HasExited) process.Kill(); }
            catch (InvalidOperationException) { } // Exited between the check and cancellation.
            catch (Win32Exception) when (process.HasExited) { }
        });
        var output = process.StandardOutput.ReadToEndAsync();
        var errors = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync().ConfigureAwait(false);
        var srt = await output.ConfigureAwait(false);
        var diagnostic = await errors.ConfigureAwait(false);
        cancel.ThrowIfCancellationRequested();
        if (process.ExitCode != 0)
            throw new InvalidDataException(diagnostic.Contains("No such filter", StringComparison.OrdinalIgnoreCase)
                ? "This FFmpeg build does not include the Whisper filter."
                : "Whisper could not read this recording or load its local model.");
        return FromSubtitles(srt);
    }

    private static SavedLyrics FromSubtitles(string srt)
    {
        var lyrics = new StringBuilder();
        foreach (var cue in srt.ReplaceLineEndings("\n").Trim().Split("\n\n", StringSplitOptions.RemoveEmptyEntries))
        {
            var lines = cue.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (lines.Length < 3) continue;
            var range = lines[1].Split(" --> ", StringSplitOptions.None);
            if (range.Length != 2 || !TimeSpan.TryParseExact(range[0], @"hh\:mm\:ss\,fff",
                    CultureInfo.InvariantCulture, out var at)) continue;
            int minutes = (int)at.TotalMinutes;
            string words = string.Join(" ", lines, 2, lines.Length - 2);
            lyrics.AppendLine(FormattableString.Invariant($"[{minutes:00}:{at.Seconds:00}.{at.Milliseconds:000}]{words}"));
            if (lyrics.Length > LyricReader.MaxChars)
                throw new InvalidDataException("This recording produced more lyrics than Dayframe can store.");
        }
        if (lyrics.Length == 0) throw new InvalidDataException("Whisper did not find any timed words in this recording.");
        return new SavedLyrics(lyrics.ToString().TrimEnd(), Source);
    }
}
