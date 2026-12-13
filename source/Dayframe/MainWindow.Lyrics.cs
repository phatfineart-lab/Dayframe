using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using FontFamily = System.Windows.Media.FontFamily;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace Dayframe;

public partial class MainWindow
{
    private MusicTrack? _lyricTrack;
    private SavedLyrics? _displayedLyrics;
    private List<LyricLine> _lyricLines = [];
    private CancellationTokenSource? _lyricRequest;
    private CancellationTokenSource? _whisperRequest;
    private MusicTrack? _whisperTrack;
    private int _activeLyric = -1;

    private void OpenLyrics_Click(object sender, RoutedEventArgs e)
    {
        if ((_musicTrack ?? _state.MusicTracks.FirstOrDefault()) is not { } track) return;
        LyricsPane.Visibility = Visibility.Visible;
        MusicPlayerHeader.Visibility = MusicPlaylistPanel.Visibility = Visibility.Collapsed;
        ShowLyrics(track);
        LyricsBack.Focus();
    }

    private void CloseLyrics()
    {
        CancelLyricRequest();
        _lyricTrack = null;
        _displayedLyrics = null;
        _lyricLines.Clear();
        LyricsLines.Children.Clear();
        LyricsPane.Visibility = Visibility.Collapsed;
        MusicPlayerHeader.Visibility = MusicPlaylistPanel.Visibility = Visibility.Visible;
    }

    private void LyricsBack_Click(object sender, RoutedEventArgs e)
    {
        CloseLyrics();
        OpenLyrics.Focus();
    }

    private void UpdateLyricsTrack()
    {
        if (_lyricTrack == null) return;
        var target = _musicTrack ?? _state.MusicTracks.FirstOrDefault();
        if (target == null) { CloseLyrics(); return; }
        if (target != _lyricTrack) ShowLyrics(target);
        SetLyricPlayState();
    }

    private void SetLyricPlayState()
    {
        bool playing = _musicTrack == _lyricTrack && _musicPlaying;
        LyricsPlay.Content = playing ? "\uE769" : "\uE768";
        LyricsPlay.ToolTip = playing ? "Pause" : "Play";
        System.Windows.Automation.AutomationProperties.SetName(LyricsPlay, playing ? "Pause" : "Play");
    }

    private void LyricsPlay_Click(object sender, RoutedEventArgs e)
    {
        if (_lyricTrack == null) return;
        if (_musicTrack != _lyricTrack) PlayTrack(_lyricTrack.Id, true);
        else MusicPlay_Click(sender, e);
    }

    private void ShowLyrics(MusicTrack track)
    {
        CancelLyricRequest();
        _lyricTrack = track;
        LyricsTitle.Text = track.DisplayName;
        LyricsQuery.Text = track.DisplayName;
        LyricsMatches.ItemsSource = null;
        LyricsHint.Text = "Search LRCLIB by title or artist.";
        var lyrics = track.Lyrics;
        if (lyrics == null)
        {
            try
            {
                var sidecar = Path.ChangeExtension(track.Path, ".lrc");
                if (File.Exists(sidecar)) lyrics = LyricReader.FromFile(sidecar);
            }
            catch (Exception ex) when (IsLyricsError(ex)) { LyricsHint.Text = ex.Message; }
        }
        RenderLyrics(lyrics);
        UpdateWhisperButton();
        SetLyricPlayState();
    }

    private void RenderLyrics(SavedLyrics? lyrics)
    {
        _displayedLyrics = lyrics;
        _lyricLines = lyrics == null ? [] : LyricReader.Parse(lyrics.Text);
        _activeLyric = -1;
        bool timed = _lyricLines.Count > 0 && _lyricLines[0].At.HasValue;
        LyricsCredit.Text = lyrics == null ? "No lyrics yet" : (timed ? "Synced" : "Text") + "  ·  " + lyrics.Source;
        LyricsCredit.ToolTip = LyricsCredit.Text;
        LyricsLines.Children.Clear();
        if (lyrics != null)
        {
            if (timed)
                foreach (var line in _lyricLines) LyricsLines.Children.Add(LyricText(line.Text));
            else LyricsLines.Children.Add(LyricText(lyrics.Text));
        }
        SetLyricsSources(lyrics == null);
        LyricsScroll.ScrollToTop();
        if (_lyricTrack == _musicTrack) UpdateLyricPosition(_music.Position);
    }

    private TextBlock LyricText(string text) => new()
    {
        Text = text, FontFamily = new FontFamily("Segoe UI"), FontSize = 16, LineHeight = 24,
        TextWrapping = TextWrapping.Wrap, Foreground = (Brush)FindResource("SoftCream"),
        Margin = new Thickness(0, 4, 0, 6)
    };

    private void UpdateLyricPosition(TimeSpan position)
    {
        if (_lyricTrack == null || _lyricTrack != _musicTrack || _lyricLines.Count == 0 ||
            !_lyricLines[0].At.HasValue || LyricsScroll.Visibility != Visibility.Visible) return;
        int low = 0, high = _lyricLines.Count;
        while (low < high)
        {
            int mid = low + (high - low) / 2;
            if (_lyricLines[mid].At <= position) low = mid + 1;
            else high = mid;
        }
        int next = low - 1;
        if (next == _activeLyric) return;
        if (_activeLyric >= 0 && LyricsLines.Children[_activeLyric] is TextBlock old)
        {
            old.FontWeight = FontWeights.Normal;
            old.Foreground = (Brush)FindResource("SoftCream");
        }
        _activeLyric = next;
        if (next < 0) { LyricsScroll.ScrollToTop(); return; }
        var active = (TextBlock)LyricsLines.Children[next];
        active.FontWeight = FontWeights.Bold;
        active.Foreground = (Brush)FindResource("Gold");
        active.BringIntoView();
    }

    private void SetLyricsSources(bool open)
    {
        LyricsSourcePane.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        LyricsScroll.Visibility = open ? Visibility.Collapsed : Visibility.Visible;
        LyricsSourcesButton.Visibility = _displayedLyrics == null ? Visibility.Collapsed : Visibility.Visible;
        LyricsSourcesButton.Content = open ? "Read lyrics" : "Sources";
    }

    private void LyricsSources_Click(object sender, RoutedEventArgs e)
    {
        CancelLyricRequest();
        SetLyricsSources(LyricsSourcePane.Visibility != Visibility.Visible);
        if (LyricsScroll.IsVisible) UpdateLyricPosition(_music.Position);
        else LyricsQuery.Focus();
    }

    private void LyricsQuery_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        LyricsSearch_Click(sender, e);
    }

    private void CancelLyricRequest()
    {
        _lyricRequest?.Cancel();
        _lyricRequest = null;
    }

    private async Task RequestLyrics(Func<CancellationToken, Task> operation, string progress)
    {
        CancelLyricRequest();
        using var request = new CancellationTokenSource();
        _lyricRequest = request;
        LyricsHint.Text = progress;
        try { await operation(request.Token); }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (Exception ex) when (IsLyricsError(ex))
        {
            if (!request.IsCancellationRequested)
                LyricsHint.Text = ex is HttpRequestException or OperationCanceledException
                    ? "Connection failed. Check the service and try again." + (ex is HttpRequestException { StatusCode: { } code } ? $" (HTTP {(int)code})" : "")
                    : ex.Message;
        }
        finally { if (_lyricRequest == request) _lyricRequest = null; }
    }

    private static bool IsLyricsError(Exception ex) => ex is IOException or InvalidDataException or UnauthorizedAccessException or
        JsonException or HttpRequestException or OperationCanceledException or CryptographicException or FormatException or ArgumentException;

    private async void LyricsSearch_Click(object sender, RoutedEventArgs e)
    {
        string query = LyricsQuery.Text.Trim();
        CancelLyricRequest();
        LyricsMatches.ItemsSource = null;
        if (query.Length == 0) { LyricsHint.Text = "Enter the song title or artist."; LyricsQuery.Focus(); return; }
        await RequestLyrics(async cancel =>
        {
            var matches = await LyricSources.Search(query, cancel);
            cancel.ThrowIfCancellationRequested();
            LyricsMatches.ItemsSource = matches;
            LyricsHint.Text = matches.Count == 0 ? "No matches. Try another title or import a file." : "Select the matching recording to save its lyrics.";
        }, "Searching LRCLIB…");
    }

    private void LyricsMatch_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is LyricMatch match) SaveLyrics(match.Save());
    }

    private void SaveLyrics(SavedLyrics lyrics, MusicTrack? target = null)
    {
        target ??= _lyricTrack;
        if (target == null) return;
        if (lyrics.Text.Length > LyricReader.MaxChars)
        {
            if (target == _lyricTrack) LyricsHint.Text = "These lyrics are too large.";
            return;
        }
        var previous = target.Lyrics;
        target.Lyrics = lyrics;
        if (!Save())
        {
            target.Lyrics = previous;
            if (target == _lyricTrack) LyricsHint.Text = "Could not save lyrics. Try again.";
            return;
        }
        if (target != _lyricTrack) return;
        CancelLyricRequest();
        LyricsMatches.ItemsSource = null;
        LyricsHint.Text = "Search LRCLIB by title or artist.";
        RenderLyrics(lyrics);
    }

    private void UpdateWhisperButton()
    {
        bool current = _whisperTrack != null && _whisperTrack == _lyricTrack;
        LyricsWhisper.Content = current ? "Cancel Whisper" : "Whisper offline";
        LyricsWhisper.IsEnabled = _whisperTrack == null || current;
        LyricsWhisper.ToolTip = _whisperTrack != null ? $"Transcribing {_whisperTrack.DisplayName} on this PC"
            : "Create and save timed lyrics on this PC";
        if (current) LyricsHint.Text = "Whisper is transcribing on this PC. You can leave this page.";
    }

    private async void LyricsWhisper_Click(object sender, RoutedEventArgs e)
    {
        if (_lyricTrack is not { } track) return;
        if (_whisperRequest != null)
        {
            if (_whisperTrack == track) _whisperRequest.Cancel();
            return;
        }
        var original = track.Lyrics;
        if (original?.Source == OfflineWhisper.Source) { RenderLyrics(original); return; }
        if (original != null && MessageBox.Show(this, $"Replace the saved lyrics for “{track.DisplayName}” when Whisper finishes?",
                "Whisper offline", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        CancelLyricRequest();
        using var request = new CancellationTokenSource();
        _whisperTrack = track;
        _whisperRequest = request;
        UpdateWhisperButton();
        try
        {
            var lyrics = await OfflineWhisper.TranscribeAsync(track.Path, request.Token);
            request.Token.ThrowIfCancellationRequested();
            if (_state.MusicTracks.Contains(track) && ReferenceEquals(original, track.Lyrics))
                SaveLyrics(lyrics, track);
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested)
        {
            if (_lyricTrack == track) LyricsHint.Text = "Offline transcription canceled.";
        }
        catch (Exception ex) when (IsLyricsError(ex))
        {
            if (_lyricTrack == track) LyricsHint.Text = ex.Message;
        }
        finally
        {
            _whisperRequest = null;
            _whisperTrack = null;
            UpdateWhisperButton();
        }
    }

    private void LyricsImport_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = "Import lyrics", Filter = "Lyrics (*.lrc;*.txt)|*.lrc;*.txt" };
        if (dialog.ShowDialog(this) != true) return;
        CancelLyricRequest();
        try { SaveLyrics(LyricReader.FromFile(dialog.FileName)); }
        catch (Exception ex) when (IsLyricsError(ex)) { LyricsHint.Text = ex.Message; }
    }

    private async void LyricsAi_Click(object sender, RoutedEventArgs e)
    {
        if (_lyricTrack is not { } track) return;
        CockpitConnection? connection;
        try { connection = CockpitConnection.Load(_store.Root); }
        catch (Exception ex) when (IsLyricsError(ex)) { LyricsHint.Text = "Save the Cockpit connection again in Settings."; return; }
        if (connection == null)
        {
            SelectPage("Settings");
            OpenSettingsGroup("Music");
            LyricsSettings.IsExpanded = true;
            CockpitStatus.Text = "Enter the APIKEY.FUN endpoint and key, or a local Cockpit connection.";
            CockpitBase.Focus();
            return;
        }
        string provider;
        try { provider = connection.Provider; }
        catch (InvalidDataException ex) { LyricsHint.Text = ex.Message; return; }
        if (MessageBox.Show(this, $"Send the audio file for “{track.DisplayName}” to {provider} for transcription?",
                "Transcribe this track", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        await RequestLyrics(async cancel =>
        {
            var lyrics = await LyricSources.Transcribe(connection, track.Path, cancel);
            cancel.ThrowIfCancellationRequested();
            SaveLyrics(lyrics);
        }, $"Transcribing audio through {provider}…");
    }

    private void LyricsSettings_Expanded(object sender, RoutedEventArgs e)
    {
        try
        {
            var saved = CockpitConnection.Load(_store.Root);
            CockpitBase.Text = saved?.BaseUrl ?? CockpitConnection.RelayBase;
            CockpitKey.Password = saved?.ApiKey ?? "";
            CockpitStatus.Text = "Test connection checks access to the model catalog.";
        }
        catch (Exception ex) when (IsLyricsError(ex)) { CockpitStatus.Text = "Enter your local connection again."; }
    }

    private void CockpitSave_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var connection = new CockpitConnection(CockpitBase.Text.Trim(), CockpitKey.Password.Trim());
            connection.Save(_store.Root);
            CockpitStatus.Text = "Connection saved for this Windows user.";
        }
        catch (Exception ex) when (IsLyricsError(ex)) { CockpitStatus.Text = ex.Message; }
    }

    private async void TestConnection_Click(object sender, RoutedEventArgs e)
    {
        var connection = new CockpitConnection(CockpitBase.Text.Trim(), CockpitKey.Password.Trim());
        LyricsTestConnection.IsEnabled = false;
        CockpitStatus.Text = "Checking the model catalog…";
        string result;
        try
        {
            int count = await LyricSources.TestConnection(connection, CancellationToken.None);
            result = $"Connected to {connection.Provider} · {count} models. Audio transcription is checked separately.";
        }
        catch (HttpRequestException ex)
        {
            result = ex.StatusCode switch
            {
                System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden => "Access denied. Check this provider’s API key.",
                { } status => $"Model catalog request failed (HTTP {(int)status}).",
                null => "Could not reach the provider. Check the Base URL and network."
            };
        }
        catch (OperationCanceledException) { result = "Connection timed out. Try again."; }
        catch (Exception ex) when (IsLyricsError(ex)) { result = ex.Message; }
        finally { LyricsTestConnection.IsEnabled = true; }
        CockpitStatus.Text = connection.BaseUrl == CockpitBase.Text.Trim() && connection.ApiKey == CockpitKey.Password.Trim()
            ? result : "Settings changed. Test the new connection.";
    }
}
