using System.ComponentModel;

namespace Dayframe;

public sealed class CountdownState
{
    public long RemainingTicks { get; set; }
    public DateTimeOffset? EndsAtUtc { get; set; }
}

public sealed class PomodoroState
{
    public PomodoroPhase Phase { get; set; }
    public long CompletedFocusSessions { get; set; }
    public CountdownState? Clock { get; set; }
}

public sealed class CountdownClock
{
    private readonly Func<DateTimeOffset> _utcNow;
    private TimeSpan _remaining;

    public CountdownClock(TimeSpan duration, Func<DateTimeOffset>? utcNow = null)
    {
        _utcNow = utcNow ?? (() => DateTimeOffset.UtcNow);
        Reset(duration);
    }

    public DateTimeOffset? EndsAtUtc { get; private set; }
    public event Action? DeadlineArmed;
    public bool IsRunning => EndsAtUtc.HasValue;
    public TimeSpan Remaining => EndsAtUtc is { } end ? MaxZero(end - _utcNow()) : _remaining;

    public void Start()
    {
        if (IsRunning || _remaining <= TimeSpan.Zero) return;
        EndsAtUtc = _utcNow() + _remaining;
        DeadlineArmed?.Invoke();
    }

    public void Pause()
    {
        _remaining = Remaining;
        EndsAtUtc = null;
    }

    public void Reset(TimeSpan duration)
    {
        EndsAtUtc = null;
        _remaining = MaxZero(duration);
    }

    public bool Tick()
    {
        if (!IsRunning || Remaining > TimeSpan.Zero) return false;
        EndsAtUtc = null;
        _remaining = TimeSpan.Zero;
        return true;
    }

    public CountdownState Capture() => new() { RemainingTicks = Remaining.Ticks, EndsAtUtc = EndsAtUtc };

    public void Restore(CountdownState? state, TimeSpan duration)
    {
        Reset(duration);
        if (state is null) return; // Libraries saved before runtime persistence start ready.
        _remaining = TimeSpan.FromTicks(Math.Clamp(state.RemainingTicks, 0, duration.Ticks));
        if (state.EndsAtUtc is { } end)
        {
            // Keep overdue deadlines until Tick consumes them, even if another save happens first.
            var latest = _utcNow() + duration;
            EndsAtUtc = end > latest ? latest : end;
            DeadlineArmed?.Invoke();
        }
    }

    public static string Format(TimeSpan remaining)
    {
        var seconds = (int)Math.Ceiling(remaining.TotalSeconds);
        return $"{seconds / 60:00}:{seconds % 60:00}";
    }

    private static TimeSpan MaxZero(TimeSpan value) => value > TimeSpan.Zero ? value : TimeSpan.Zero;
}

public sealed class TimerRow : INotifyPropertyChanged
{
    private string _status = "Ready when you are.";

    public TimerRow(TimerDefinition definition)
    {
        Definition = definition;
        Clock = new CountdownClock(TimeSpan.FromMinutes(definition.Minutes));
        Clock.Restore(definition.Runtime, TimeSpan.FromMinutes(definition.Minutes));
        Status = Clock.IsRunning ? "Counting down." : Clock.Remaining == TimeSpan.Zero ? "Time is up."
            : Clock.Remaining < TimeSpan.FromMinutes(definition.Minutes) ? "Paused." : "Ready when you are.";
    }

    public TimerDefinition Definition { get; }
    public CountdownClock Clock { get; }
    public string Heading => string.IsNullOrWhiteSpace(Definition.Label) ? $"{Definition.Minutes} min" : Definition.Label;
    public string Display => CountdownClock.Format(Clock.Remaining);
    public string ActionLabel => Clock.IsRunning ? "Pause" : "Start";
    public bool IsRunning => Clock.IsRunning;
    public double Progress => Math.Clamp(Clock.Remaining.TotalSeconds / Math.Max(1.0, Definition.Minutes * 60.0), 0.0, 1.0);
    public string Status
    {
        get => _status;
        set { _status = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Status))); }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public void Refresh()
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Display)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ActionLabel)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsRunning)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Progress)));
    }
}

public enum PomodoroPhase { Focus, ShortBreak, LongBreak }

public sealed class PomodoroSession
{
    private readonly Func<DateTimeOffset> _utcNow;

    public PomodoroSession(Func<DateTimeOffset>? utcNow = null)
    {
        _utcNow = utcNow ?? (() => DateTimeOffset.UtcNow);
        Clock = new CountdownClock(TimeSpan.FromMinutes(25), _utcNow);
    }

    public CountdownClock Clock { get; }
    public PomodoroPhase Phase { get; private set; } = PomodoroPhase.Focus;
    public long CompletedFocusSessions { get; private set; }
    public int FocusMinutes { get; private set; } = 25;
    public int ShortRestMinutes { get; private set; } = 5;
    public int LongRestMinutes { get; private set; } = 15;
    public int Round => Phase == PomodoroPhase.Focus
        ? (int)(CompletedFocusSessions % 4) + 1
        : (int)((CompletedFocusSessions - 1) % 4) + 1;
    public double Progress => Math.Clamp(Clock.Remaining.TotalSeconds / Math.Max(1.0, DurationFor(Phase).TotalSeconds), 0.0, 1.0);

    public void Advance()
    {
        if (Phase == PomodoroPhase.Focus)
        {
            CompletedFocusSessions++;
            Phase = CompletedFocusSessions % 4 == 0 ? PomodoroPhase.LongBreak : PomodoroPhase.ShortBreak;
        }
        else Phase = PomodoroPhase.Focus;
        Clock.Reset(DurationFor(Phase));
    }

    public void Reset()
    {
        CompletedFocusSessions = 0;
        Phase = PomodoroPhase.Focus;
        Clock.Reset(DurationFor(Phase));
    }

    public void SetDurations(int focusMinutes, int shortRestMinutes, int longRestMinutes)
    {
        FocusMinutes = Math.Clamp(focusMinutes, 1, 999);
        ShortRestMinutes = Math.Clamp(shortRestMinutes, 1, 999);
        LongRestMinutes = Math.Clamp(longRestMinutes, 1, 999);
        Reset();
    }

    public PomodoroState Capture() => new()
    {
        Phase = Phase,
        CompletedFocusSessions = CompletedFocusSessions,
        Clock = Clock.Capture()
    };

    public void Restore(PomodoroState? state)
    {
        Reset();
        if (state?.Clock is null || !Enum.IsDefined(state.Phase) ||
            state.CompletedFocusSessions < 0 || state.CompletedFocusSessions > 10_000_000_000L ||
            (state.Phase == PomodoroPhase.ShortBreak && state.CompletedFocusSessions % 4 == 0) ||
            (state.Phase == PomodoroPhase.LongBreak && (state.CompletedFocusSessions == 0 || state.CompletedFocusSessions % 4 != 0))) return;
        Phase = state.Phase;
        CompletedFocusSessions = state.CompletedFocusSessions;
        Clock.Restore(state.Clock, DurationFor(Phase));
    }

    public bool Tick()
    {
        var now = _utcNow();
        if (Clock.EndsAtUtc is not { } end || end > now) return false;
        var cycleTicks = TimeSpan.FromMinutes(4L * FocusMinutes + 3L * ShortRestMinutes + LongRestMinutes).Ticks;
        do
        {
            Advance();
            end += DurationFor(Phase);
            // A whole cycle returns to the same phase and round. Skip long absences in constant time.
            var cycles = Math.Max(0, (now - end).Ticks / cycleTicks);
            end += TimeSpan.FromTicks(cycles * cycleTicks);
            CompletedFocusSessions += cycles * 4;
        } while (end <= now);
        Clock.Restore(new CountdownState { EndsAtUtc = end }, DurationFor(Phase));
        return true;
    }

    private TimeSpan DurationFor(PomodoroPhase phase) => phase switch
    {
        PomodoroPhase.Focus => TimeSpan.FromMinutes(FocusMinutes),
        PomodoroPhase.ShortBreak => TimeSpan.FromMinutes(ShortRestMinutes),
        _ => TimeSpan.FromMinutes(LongRestMinutes)
    };
}
