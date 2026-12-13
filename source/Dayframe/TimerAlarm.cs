using System.Diagnostics;
using System.IO;
using System.Media;

namespace Dayframe;

public sealed class TimerAlarm : IDisposable
{
    public static readonly TimeSpan MaximumDuration = TimeSpan.FromMinutes(3);
    private readonly object _gate = new();
    private readonly Func<TimeSpan> _elapsed;
    private readonly Action _playLoop;
    private readonly Action _stopSound;
    private readonly MemoryStream? _wave;
    private readonly SoundPlayer? _player;
    private System.Threading.Timer? _timeout;
    private TimeSpan? _deadline;
    private long _generation;
    private bool _disposed;

    public TimerAlarm(Action? playLoop = null, Action? stopSound = null, Func<TimeSpan>? elapsed = null)
    {
        if ((playLoop is null) != (stopSound is null))
            throw new ArgumentException("Supply both playback callbacks or neither.");
        var origin = Stopwatch.GetTimestamp();
        _elapsed = elapsed ?? (() => Stopwatch.GetElapsedTime(origin));
        if (playLoop is null)
        {
            _wave = CreateRing();
            _player = new SoundPlayer(_wave);
            _playLoop = () => { _player.Load(); _player.PlayLooping(); };
            _stopSound = _player.Stop;
        }
        else { _playLoop = playLoop; _stopSound = stopSound!; }
    }

    public bool IsRinging { get { lock (_gate) return _deadline.HasValue; } }
    public bool AudioFailed { get; private set; }
    public TimeSpan Remaining
    {
        get
        {
            lock (_gate)
            {
                var now = _elapsed();
                return _deadline is { } end && end > now ? end - now : TimeSpan.Zero;
            }
        }
    }

    public bool Start()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            // Nearby completions share one alarm and cannot keep extending its three-minute limit.
            if (_deadline.HasValue) return false;
            _deadline = _elapsed() + MaximumDuration;
            var generation = ++_generation;
            AudioFailed = false;
            try { _playLoop(); }
            catch (Exception ex) { AudioFailed = true; Trace.TraceError("Timer alarm playback: {0}", ex); }
            // Audio must stop even if the UI thread is busy or the widget is hidden.
            _timeout = new System.Threading.Timer(_ =>
            {
                lock (_gate)
                    if (!_disposed && generation == _generation) StopCore();
            }, null, MaximumDuration, System.Threading.Timeout.InfiniteTimeSpan);
            return true;
        }
    }

    public void Tick()
    {
        lock (_gate)
            if (_deadline is { } end && _elapsed() >= end) StopCore();
    }

    public void Stop() { lock (_gate) StopCore(); }

    private void StopCore()
    {
        if (!_deadline.HasValue) return;
        _deadline = null;
        _generation++;
        _timeout?.Dispose();
        _timeout = null;
        try { _stopSound(); }
        catch (Exception ex) { Trace.TraceError("Timer alarm stop: {0}", ex); }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            StopCore();
            _player?.Dispose();
            _wave?.Dispose();
            _disposed = true;
        }
    }

    private static MemoryStream CreateRing()
    {
        // Original, self-contained PCM ringtone; no dependence on the Windows notification sound scheme.
        const int rate = 22050;
        const int samples = rate * 2;
        var stream = new MemoryStream(44 + samples * 2);
        using (var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            writer.Write("RIFF"u8); writer.Write(36 + samples * 2); writer.Write("WAVE"u8);
            writer.Write("fmt "u8); writer.Write(16); writer.Write((short)1); writer.Write((short)1);
            writer.Write(rate); writer.Write(rate * 2); writer.Write((short)2); writer.Write((short)16);
            writer.Write("data"u8); writer.Write(samples * 2);
            for (var i = 0; i < samples; i++)
            {
                var t = (double)i / rate;
                var beat = t % 0.8;
                var local = beat < 0.18 ? beat : beat is >= 0.28 and < 0.46 ? beat - 0.28 : -1;
                var envelope = t < 1.6 && local >= 0 ? Math.Min(1, Math.Min(local, 0.18 - local) / 0.008) : 0;
                var tone = (Math.Sin(2 * Math.PI * 880 * t) + 0.45 * Math.Sin(2 * Math.PI * 1174 * t)) / 1.45;
                writer.Write((short)(short.MaxValue * 0.6 * envelope * tone));
            }
        }
        stream.Position = 0;
        return stream;
    }
}
