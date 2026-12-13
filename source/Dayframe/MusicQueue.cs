using System.IO;
using System.Text.Json.Serialization;

namespace Dayframe;

public enum RepeatMode { Off, All, One }

public sealed class MusicTrack
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    /// <summary>Full path to the file where the user keeps it. Unlike photos, music is never copied.</summary>
    public string Path { get; set; } = "";
    public string Title { get; set; } = "";
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SavedLyrics? Lyrics { get; set; }

    [JsonIgnore]
    public string DisplayName => string.IsNullOrWhiteSpace(Title) ? System.IO.Path.GetFileNameWithoutExtension(Path) : Title;
    [JsonIgnore]
    public string Subtitle => Unavailable ? "File not found" : System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(Path) ?? "");
    /// <summary>Set when the file would not open, so a broken entry is visible instead of silent.</summary>
    [JsonIgnore] public bool Unavailable { get; set; }
    [JsonIgnore] public bool IsCurrent { get; set; }
    [JsonIgnore] public string Marker => IsCurrent ? "" : "";
    [JsonIgnore] public System.Windows.Media.FontFamily MarkerFont => new("Segoe MDL2 Assets");

    public static MusicTrack FromFile(string path) =>
        new() { Path = path, Title = System.IO.Path.GetFileNameWithoutExtension(path) };
}

/// <summary>Track ordering for the music page: shuffle, repeat and the next/previous steps.
/// Deliberately free of audio and UI so the smoke check can verify the order without a sound device.</summary>
public sealed class MusicQueue
{
    private readonly Random _random = new();
    private List<string> _source = [];
    private List<string> _order = [];

    public bool Shuffle { get; private set; }
    public RepeatMode Repeat { get; set; }
    public string? CurrentId { get; private set; }
    public IReadOnlyList<string> Order => _order;

    public void SetTracks(IEnumerable<string> ids)
    {
        _source = ids.ToList();
        if (CurrentId != null && !_source.Contains(CurrentId)) CurrentId = null;
        Reorder();
    }

    public void SetShuffle(bool on)
    {
        if (Shuffle == on) return;
        Shuffle = on;
        Reorder();
    }

    public void Select(string? id) => CurrentId = id != null && _source.Contains(id) ? id : null;

    /// <summary>The track to play after this one. <paramref name="automatic"/> is true only when the
    /// current track just ended: that is when Repeat.One replays it and when Repeat.Off stops at the
    /// end of the list. Pressing Next is never a dead end — it wraps round instead.</summary>
    public string? Next(bool automatic)
    {
        if (_order.Count == 0) return null;
        if (automatic && Repeat == RepeatMode.One && CurrentId != null) return CurrentId;
        var index = CurrentId == null ? -1 : _order.IndexOf(CurrentId);
        if (index + 1 < _order.Count) return _order[index + 1];
        if (automatic && Repeat == RepeatMode.Off) return null;
        if (Shuffle) Reorder(true);  // a fresh order for the next lap
        return _order[0];
    }

    public string? Previous()
    {
        if (_order.Count == 0) return null;
        var index = CurrentId == null ? -1 : _order.IndexOf(CurrentId);
        if (index > 0) return _order[index - 1];
        return Repeat == RepeatMode.All ? _order[^1] : _order[0];
    }

    /// <param name="newLap">True when the previous lap has just ended and the caller is about to play
    /// <c>_order[0]</c>. The track that just finished must not be the one that starts the next lap.</param>
    private void Reorder(bool newLap = false)
    {
        _order = [.. _source];
        if (!Shuffle) return;
        for (int i = _order.Count - 1; i > 0; i--)
        {
            int j = _random.Next(i + 1);
            (_order[i], _order[j]) = (_order[j], _order[i]);
        }
        if (CurrentId == null) return;
        var at = _order.IndexOf(CurrentId);
        if (at < 0) return;
        if (newLap)
        {
            if (at == 0 && _order.Count > 1) (_order[0], _order[^1]) = (_order[^1], _order[0]);
            return;
        }
        // Mid-playback: keep playing where we are, so a shuffle only rearranges what comes after.
        if (at > 0) (_order[0], _order[at]) = (_order[at], _order[0]);
    }

    public static readonly string[] Extensions =
        [".mp3", ".wav", ".wma", ".m4a", ".aac", ".flac", ".ogg", ".aif", ".aiff", ".mp4", ".mkv"];

    public static bool IsAudio(string path) =>
        Extensions.Contains(System.IO.Path.GetExtension(path).ToLowerInvariant());

    /// <summary>Every playable file in a folder and the folders inside it, in name order.</summary>
    public static IEnumerable<string> FindInFolder(string folder) =>
        Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Where(IsAudio).OrderBy(p => p, StringComparer.OrdinalIgnoreCase);
}
