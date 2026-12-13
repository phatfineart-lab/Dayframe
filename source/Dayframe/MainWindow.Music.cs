using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace Dayframe;

public partial class MainWindow
{
    // System.Windows.Media.MediaPlayer plays through the codecs already installed on the machine,
    // so the widget needs no audio dependency. It is owned by the window, not the Music page, so a
    // track keeps playing on every other tab and while the widget is hidden in the tray.
    private readonly MediaPlayer _music = new();
    private readonly MusicQueue _queue = new();
    private readonly DispatcherTimer _musicTick = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private MusicTrack? _musicTrack;
    private bool _musicPlaying;
    private bool _musicSeeking;
    private bool _syncingMusic;
    // Stops a playlist of unreadable files from racing through itself for ever.
    private int _musicSkips;

    private void InitializeMusic()
    {
        if (IsTestHost) _music.IsMuted = true;
        _music.MediaOpened += (_, _) => { UpdateMusicClock(); UpdateMusicUi(); };
        _music.MediaEnded += (_, _) => { _musicSkips = 0; PlayTrack(_queue.Next(true), true); };
        _music.MediaFailed += (_, _) => MusicFailed();
        _musicTick.Tick += (_, _) => UpdateMusicClock();

        _syncingMusic = true;
        try
        {
            _queue.Repeat = _state.MusicRepeat;
            _queue.SetShuffle(_state.MusicShuffle);
            MusicVolume.Value = _state.MusicVolume;
            _music.Volume = _state.MusicVolume;
        }
        finally { _syncingMusic = false; }
        _queue.SetTracks(_state.MusicTracks.Select(t => t.Id));
        // The track from last time is loaded, not started: the widget must never make noise on launch.
        _queue.Select(_state.MusicTrackId);
        _musicTrack = _state.MusicTracks.FirstOrDefault(t => t.Id == _queue.CurrentId);
        RefreshMusic();
    }

    private void RefreshMusic()
    {
        foreach (var track in _state.MusicTracks) track.IsCurrent = track == _musicTrack;
        MusicList.ItemsSource = _state.MusicTracks;
        MusicList.Items.Refresh();
        MusicEmpty.Visibility = _state.MusicTracks.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateMusicUi();
    }

    private void UpdateMusicUi()
    {
        MusicNowTitle.Text = _musicTrack?.DisplayName ?? "Nothing playing";
        // The empty panel already invites the user to add a folder; keep this line neutral, not a repeat.
        MusicNowSubtitle.Text = _musicTrack == null
            ? (_state.MusicTracks.Count == 0 ? "No tracks yet." : $"{_state.MusicTracks.Count} tracks ready.")
            : $"{_state.MusicTracks.IndexOf(_musicTrack) + 1} of {_state.MusicTracks.Count}  ·  {_musicTrack.Subtitle}";
        // Pause is two bars; play is the triangle, nudged right so it looks centred in the pill.
        MusicPlayGlyph.Data = Geometry.Parse(_musicPlaying ? "M 0,0 L 3,0 L 3,12 L 0,12 Z M 6,0 L 9,0 L 9,12 L 6,12 Z" : "M 0,0 L 10,6 L 0,12 Z");
        MusicPlayGlyph.Margin = new Thickness(_musicPlaying ? 0 : 2, 0, 0, 0);
        MusicPlay.ToolTip = _musicPlaying ? "Pause" : "Play";
        SetToggle(MusicShuffleButton, _queue.Shuffle);
        MusicShuffleButton.ToolTip = _queue.Shuffle ? "Shuffle on" : "Shuffle off";
        MusicRepeatButton.Content = _queue.Repeat == RepeatMode.One ? "" : "";
        SetToggle(MusicRepeatButton, _queue.Repeat != RepeatMode.Off);
        MusicRepeatButton.ToolTip = _queue.Repeat switch
        {
            RepeatMode.All => "Repeat all", RepeatMode.One => "Repeat one track", _ => "Repeat off"
        };
        var playable = _state.MusicTracks.Count > 0;
        MusicPlay.IsEnabled = MusicNext.IsEnabled = MusicPrevious.IsEnabled = OpenLyrics.IsEnabled = playable;
        OpenLyrics.ToolTip = playable ? $"Read lyrics for {(_musicTrack ?? _state.MusicTracks[0]).DisplayName}" : "Add a track to read its lyrics";
        UpdateLyricsTrack();
        MusicSeek.IsEnabled = _musicTrack != null && _music.NaturalDuration.HasTimeSpan;
    }

    /// <summary>Shows a toggle as on with the same filled pill the primary button uses. This palette's
    /// accent is another dark blue, so tinting the glyph alone is invisible at this size.</summary>
    private void SetToggle(System.Windows.Controls.Button button, bool on)
    {
        button.Background = on ? (Brush)FindResource("SelectedGlass") : System.Windows.Media.Brushes.Transparent;
        button.BorderBrush = on ? (Brush)FindResource("GlassEdge") : System.Windows.Media.Brushes.Transparent;
        button.Opacity = on ? 1 : 0.75;
    }

    private void UpdateMusicClock()
    {
        var total = _music.NaturalDuration.HasTimeSpan ? _music.NaturalDuration.TimeSpan : TimeSpan.Zero;
        MusicDuration.Text = Clock(total);
        MusicElapsed.Text = Clock(_music.Position);
        UpdateLyricPosition(_music.Position);
        if (_musicSeeking) return;
        _syncingMusic = true;
        try
        {
            MusicSeek.Maximum = Math.Max(1, total.TotalSeconds);
            MusicSeek.Value = Math.Clamp(_music.Position.TotalSeconds, 0, MusicSeek.Maximum);
        }
        finally { _syncingMusic = false; }
    }

    private static string Clock(TimeSpan value) =>
        value.TotalHours >= 1 ? $"{(int)value.TotalHours}:{value.Minutes:00}:{value.Seconds:00}" : $"{value.Minutes}:{value.Seconds:00}";

    /// <summary>Loads a track and, unless only cueing it up, starts it. A stored path that is not a
    /// valid absolute URI can never open, so this steps past it in a loop rather than handing it to
    /// the failure path, which would call back into here once per entry in the playlist.</summary>
    private void PlayTrack(string? id, bool play)
    {
        for (var guard = _state.MusicTracks.Count + 1; guard > 0; guard--)
        {
            var track = id == null ? null : _state.MusicTracks.FirstOrDefault(t => t.Id == id);
            if (track == null) break;
            if (!Uri.TryCreate(track.Path, UriKind.Absolute, out var uri))
            {
                track.Unavailable = true;
                _queue.Select(track.Id);
                var next = _queue.Next(false);
                if (next == track.Id) break;  // nowhere left to go
                id = next;
                continue;
            }
            _queue.Select(track.Id);
            _musicTrack = track;
            _state.MusicTrackId = track.Id;
            _music.Open(uri);
            if (play)
            {
                _music.Play();
                _musicPlaying = true;
                _musicTick.Start();
            }
            RefreshMusic();
            Save();
            return;
        }
        StopMusic();
    }

    private void StopMusic()
    {
        _music.Stop();
        _musicPlaying = false;
        _musicTick.Stop();
        UpdateMusicClock();
        RefreshMusic();
    }

    // A file that was moved or deleted since it was added is marked in the list and skipped,
    // unless the whole playlist is unreadable, in which case playback simply stops.
    private void MusicFailed()
    {
        if (_musicTrack != null) _musicTrack.Unavailable = true;
        if (++_musicSkips >= _state.MusicTracks.Count || !_musicPlaying)
        {
            _musicSkips = 0;
            StopMusic();
            MusicNowSubtitle.Text = "That file could not be played.";
            return;
        }
        // Next(false), not Next(true): a broken track has to be stepped over even under Repeat.One,
        // which would otherwise hand back the same unreadable file until the whole playlist is counted.
        PlayTrack(_queue.Next(false), true);
    }

    private void MusicPlay_Click(object sender, RoutedEventArgs e)
    {
        if (_state.MusicTracks.Count == 0) return;
        if (_musicTrack == null) { _musicSkips = 0; PlayTrack(_queue.Next(false), true); return; }
        if (_music.Source == null) { PlayTrack(_musicTrack.Id, true); return; }
        if (_musicPlaying)
        {
            _music.Pause();
            _musicPlaying = false;
            _musicTick.Stop();
        }
        else
        {
            _music.Play();
            _musicPlaying = true;
            _musicTick.Start();
        }
        UpdateMusicUi();
    }

    private void MusicNext_Click(object sender, RoutedEventArgs e)
    {
        _musicSkips = 0;
        PlayTrack(_queue.Next(false), _musicPlaying || _musicTrack != null);
    }

    private void MusicPrevious_Click(object sender, RoutedEventArgs e)
    {
        // Restart the track first, the way a music player does, and only step back near its start.
        if (_musicTrack != null && _music.Position > TimeSpan.FromSeconds(3))
        {
            _music.Position = TimeSpan.Zero;
            UpdateMusicClock();
            return;
        }
        _musicSkips = 0;
        PlayTrack(_queue.Previous(), _musicPlaying || _musicTrack != null);
    }

    private void MusicShuffle_Click(object sender, RoutedEventArgs e)
    {
        _queue.SetShuffle(!_queue.Shuffle);
        _state.MusicShuffle = _queue.Shuffle;
        UpdateMusicUi();
        Save();
    }

    private void MusicRepeat_Click(object sender, RoutedEventArgs e)
    {
        _queue.Repeat = _queue.Repeat switch
        {
            RepeatMode.Off => RepeatMode.All, RepeatMode.All => RepeatMode.One, _ => RepeatMode.Off
        };
        _state.MusicRepeat = _queue.Repeat;
        UpdateMusicUi();
        Save();
    }

    private void MusicVolume_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        _music.Volume = e.NewValue;
        if (_syncingMusic) return;
        _state.MusicVolume = e.NewValue;
        SchedulePreferenceSave();
    }

    private void MusicSeek_DragStarted(object sender, DragStartedEventArgs e) => _musicSeeking = true;

    private void MusicSeek_DragCompleted(object sender, DragCompletedEventArgs e)
    {
        _musicSeeking = false;
        if (_musicTrack != null && _music.NaturalDuration.HasTimeSpan)
            _music.Position = TimeSpan.FromSeconds(MusicSeek.Value);
        UpdateMusicClock();
    }

    private void MusicRow_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not MusicTrack track) return;
        _musicSkips = 0;
        track.Unavailable = false;
        PlayTrack(track.Id, true);
    }

    private void MusicRemove_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not MusicTrack track) return;
        var playing = track == _musicTrack;
        _state.MusicTracks.Remove(track);
        if (_whisperTrack == track) _whisperRequest?.Cancel();
        if (playing) { _musicTrack = null; _state.MusicTrackId = null; StopMusic(); }
        _queue.SetTracks(_state.MusicTracks.Select(t => t.Id));
        RefreshMusic();
        Save();
    }

    private void MusicAddFiles_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Choose music files",
            Filter = "Music|*" + string.Join(";*", MusicQueue.Extensions) + "|All files|*.*",
            Multiselect = true
        };
        if (dialog.ShowDialog(this) == true) AddMusic(dialog.FileNames);
    }

    private void MusicAddFolder_Click(object sender, RoutedEventArgs e)
    {
        using var dialog = new Forms.FolderBrowserDialog { Description = "Choose a music folder", UseDescriptionForTitle = true };
        if (dialog.ShowDialog() != Forms.DialogResult.OK) return;
        try
        {
            AddMusic(MusicQueue.FindInFolder(dialog.SelectedPath));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, "That folder could not be read.\n\n" + ex.Message, "Dayframe", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    /// <summary>Adds playable files, skipping any already in the playlist. Returns how many were added.</summary>
    private int AddMusic(IEnumerable<string> paths)
    {
        var known = new HashSet<string>(_state.MusicTracks.Select(t => t.Path), StringComparer.OrdinalIgnoreCase);
        var added = 0;
        foreach (var path in paths)
        {
            if (!MusicQueue.IsAudio(path) || !File.Exists(path) || !known.Add(Path.GetFullPath(path))) continue;
            _state.MusicTracks.Add(MusicTrack.FromFile(Path.GetFullPath(path)));
            added++;
        }
        if (added == 0)
        {
            MusicNowSubtitle.Text = "Nothing new to add — those tracks are already in the playlist.";
            return 0;
        }
        _queue.SetTracks(_state.MusicTracks.Select(t => t.Id));
        RefreshMusic();
        Save();
        return added;
    }
}
