using Dayframe;
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

internal static class TimerPersistenceChecks
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception("Timer persistence: " + message);
    }

    private static T RoundTrip<T>(T value) => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(value))!;

    public static void Logic()
    {
        var now = new DateTimeOffset(2026, 11, 14, 0, 0, 0, TimeSpan.Zero);
        var clock = new CountdownClock(TimeSpan.FromMinutes(10), () => now);
        clock.Start();
        now += TimeSpan.FromMinutes(2);
        var saved = RoundTrip(clock.Capture());
        now += TimeSpan.FromMinutes(3);
        var reopened = new CountdownClock(TimeSpan.FromMinutes(10), () => now);
        reopened.Restore(saved, TimeSpan.FromMinutes(10));
        Check(reopened.IsRunning && reopened.Remaining == TimeSpan.FromMinutes(5), "running countdown lost elapsed time");
        reopened.Start();
        Check(reopened.EndsAtUtc == saved.EndsAtUtc, "starting an already running clock changed its deadline");
        reopened.Pause();
        saved = RoundTrip(reopened.Capture());
        now += TimeSpan.FromDays(2);
        reopened.Restore(saved, TimeSpan.FromMinutes(10));
        Check(!reopened.IsRunning && reopened.Remaining == TimeSpan.FromMinutes(5), "paused time changed while closed");
        reopened.Start();
        saved = RoundTrip(reopened.Capture());
        now += TimeSpan.FromMinutes(6);
        reopened.Restore(saved, TimeSpan.FromMinutes(10));
        // An unrelated startup save must not consume a pending completion.
        reopened.Restore(RoundTrip(reopened.Capture()), TimeSpan.FromMinutes(10));
        Check(reopened.Tick() && !reopened.Tick(), "overdue completion was lost or delivered twice");
        reopened.Restore(RoundTrip(reopened.Capture()), TimeSpan.FromMinutes(10));
        Check(!reopened.Tick() && reopened.Remaining == TimeSpan.Zero, "completed countdown restarted or notified again");
        reopened.Reset(TimeSpan.FromMinutes(10));
        reopened.Restore(RoundTrip(reopened.Capture()), TimeSpan.FromMinutes(10));
        Check(!reopened.IsRunning && reopened.Remaining == TimeSpan.FromMinutes(10), "reset countdown was not ready");
        reopened.Restore(new CountdownState { RemainingTicks = long.MaxValue }, TimeSpan.FromMinutes(10));
        Check(reopened.Remaining == TimeSpan.FromMinutes(10), "invalid remaining time was not bounded");
        reopened.Restore(null, TimeSpan.FromMinutes(10));
        Check(!reopened.IsRunning && reopened.Remaining == TimeSpan.FromMinutes(10), "legacy countdown did not start ready");

        var session = new PomodoroSession(() => now);
        session.SetDurations(25, 5, 15);
        session.Clock.Start();
        var beginning = now;
        var focus = RoundTrip(session.Capture());
        now = beginning + TimeSpan.FromMinutes(27);
        session.Restore(focus);
        Check(session.Tick() && session.Phase == PomodoroPhase.ShortBreak && session.Round == 1 &&
            session.Clock.Remaining == TimeSpan.FromMinutes(3), "focus-to-rest catch-up failed");
        session.Restore(RoundTrip(session.Capture()));
        Check(!session.Tick(), "reopening repeated an already reconciled Pomodoro transition");
        session.Clock.Pause();
        var paused = RoundTrip(session.Capture());
        now += TimeSpan.FromDays(10);
        session.Restore(paused);
        Check(!session.Clock.IsRunning && !session.Tick() && session.Phase == PomodoroPhase.ShortBreak &&
            session.Round == 1 && session.Clock.Remaining == TimeSpan.FromMinutes(3), "paused rest phase lost progress");
        now = beginning + TimeSpan.FromMinutes(117);
        session.Restore(focus);
        Check(session.Tick() && session.Phase == PomodoroPhase.LongBreak && session.Round == 4 &&
            session.CompletedFocusSessions == 4 && session.Clock.Remaining == TimeSpan.FromMinutes(13), "long rest or round was wrong after catch-up");
        now = beginning + TimeSpan.FromMinutes(130);
        session.Restore(focus);
        Check(session.Tick() && session.Phase == PomodoroPhase.Focus && session.Round == 1 &&
            session.Clock.Remaining == TimeSpan.FromMinutes(25), "cycle boundary did not start the next focus");
        now = beginning + TimeSpan.FromMinutes(130L * 1_000_000 + 27);
        session.Restore(focus);
        Check(session.Tick() && session.Phase == PomodoroPhase.ShortBreak && session.Round == 1 &&
            session.CompletedFocusSessions == 4_000_001 && session.Clock.Remaining == TimeSpan.FromMinutes(3), "long absence did not skip complete cycles accurately");
        session.Restore(new PomodoroState { Phase = PomodoroPhase.LongBreak, Clock = new() });
        Check(session.Phase == PomodoroPhase.Focus && session.Round == 1 && !session.Clock.IsRunning, "invalid runtime did not reset safely");
        Console.WriteLine("Timer logic: running/paused/completed restart, deadline deduplication, phase/round recovery, long absence and legacy defaults passed.");
    }

    public static void RestartProcesses(string parentDirectory)
    {
        var directory = Path.Combine(parentDirectory, "timer-restart");
        Directory.CreateDirectory(directory);
        foreach (var phase in new[] { "write", "resume", "paused", "overdue" })
        {
            if (phase == "overdue")
            {
                var path = Path.Combine(directory, "library.json");
                var state = JsonSerializer.Deserialize<AppState>(File.ReadAllText(path))!;
                state.Timers[0].Runtime = new CountdownState { EndsAtUtc = DateTimeOffset.UtcNow.AddMinutes(-1) };
                state.PomodoroRuntime = new PomodoroState
                {
                    Phase = PomodoroPhase.Focus,
                    Clock = new CountdownState { EndsAtUtc = DateTimeOffset.UtcNow.AddMinutes(-27) }
                };
                File.WriteAllText(path, JsonSerializer.Serialize(state));
            }
            var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var arg in new[] { "--timer-state-child", phase, directory }) start.ArgumentList.Add(arg);
            using var process = Process.Start(start)!;
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            Check(process.WaitForExit(20000), "restart test did not finish in time");
            Check(process.ExitCode == 0, phase + " process failed: " + output.GetAwaiter().GetResult() + error.GetAwaiter().GetResult());
        }
        Console.WriteLine("Timer restart UI: separate processes preserved active deadlines, paused remaining time, long-rest round, immediate saves and overdue checkpoints.");
    }

    public static void RunChild(string phase, string directory)
    {
        Environment.SetEnvironmentVariable("DAYFRAME_DATA_DIR", directory);
        var store = new LibraryStore();
        if (phase == "write") store.Save(new AppState { AlwaysOnTop = false, SelectedTab = "Focus", FocusMinutes = 42, ShortRestMinutes = 7, LongRestMinutes = 20 });
        var before = store.Load();
        var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.InitializeComponent();
        var window = new MainWindow { ShowActivated = false, Left = -10000, Top = -10000 };
        Exception? failure = null;
        window.Loaded += (_, _) => window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
        {
            try
            {
                var timers = ((ItemsControl)window.FindName("TimerItemsControl")).Items.Cast<TimerRow>().ToList();
                var pomo = (PomodoroSession)typeof(MainWindow).GetField("_pomodoro", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(window)!;
                if (phase == "write")
                {
                    Click(window, "TimerStart_Click", new Button { Tag = timers[0] });
                    Check(store.Load().Timers[0].Runtime?.EndsAtUtc is not null, "Start did not save immediately");
                    foreach (var minutes in new[] { 15, 30 })
                    {
                        ((TextBox)window.FindName("TimerMinutesBox")).Text = minutes.ToString();
                        Click(window, "TimerAdd_Click");
                    }
                    timers = ((ItemsControl)window.FindName("TimerItemsControl")).Items.Cast<TimerRow>().ToList();
                    timers[1].Clock.Restore(new CountdownState { RemainingTicks = TimeSpan.FromMinutes(9).Ticks, EndsAtUtc = DateTimeOffset.UtcNow.AddMinutes(9) }, TimeSpan.FromMinutes(15));
                    Click(window, "TimerStart_Click", new Button { Tag = timers[1] });
                    Click(window, "TimerReset_Click", new Button { Tag = timers[2] });
                    for (var i = 0; i < 7; i++) Click(window, "PomodoroSkip_Click");
                    Check(store.Load().PomodoroRuntime?.Phase == PomodoroPhase.LongBreak, "Skip did not persist phase");
                    pomo.Clock.Reset(TimeSpan.FromMinutes(12));
                    Click(window, "PomodoroStart_Click");
                    var state = store.Load();
                    Check(state.PomodoroRuntime?.Clock?.EndsAtUtc == pomo.Clock.EndsAtUtc, "Pomodoro Start did not persist");
                    Check(state.Timers[1].Runtime?.EndsAtUtc is null && state.Timers[1].Runtime?.RemainingTicks == timers[1].Clock.Remaining.Ticks, "Pause did not save immediately");
                    Check(state.Timers[2].Runtime?.EndsAtUtc is null && state.Timers[2].Runtime?.RemainingTicks == TimeSpan.FromMinutes(30).Ticks, "Reset did not save immediately");
                }
                else if (phase == "resume")
                {
                    Check(timers[0].Clock.IsRunning && timers[0].Clock.EndsAtUtc == before.Timers[0].Runtime!.EndsAtUtc &&
                        timers[0].Clock.Remaining.Ticks < before.Timers[0].Runtime!.RemainingTicks, "active timer reset on process restart");
                    Check(!timers[1].Clock.IsRunning && timers[1].Clock.Remaining.Ticks == before.Timers[1].Runtime!.RemainingTicks, "paused timer changed on process restart");
                    Check(!timers[2].Clock.IsRunning && timers[2].Clock.Remaining == TimeSpan.FromMinutes(30), "reset timer started on reopening");
                    Check(pomo.Clock.IsRunning && pomo.Phase == PomodoroPhase.LongBreak && pomo.Round == 4 &&
                        pomo.Clock.EndsAtUtc == before.PomodoroRuntime!.Clock!.EndsAtUtc && pomo.FocusMinutes == 42 &&
                        pomo.ShortRestMinutes == 7 && pomo.LongRestMinutes == 20, "Pomodoro runtime was reset by window initialization");
                    Check(((Button)window.FindName("PomodoroStartButton")).Content?.ToString() == "Pause" && !((TextBox)window.FindName("FocusMinutesBox")).IsEnabled, "restored running UI was inconsistent");
                    Click(window, "TimerStart_Click", new Button { Tag = timers[0] });
                    Click(window, "PomodoroStart_Click");
                    Check(store.Load().PomodoroRuntime?.Clock?.EndsAtUtc is null, "Pomodoro pause did not save immediately");
                }
                else if (phase == "paused")
                {
                    Check(!pomo.Clock.IsRunning && pomo.Phase == PomodoroPhase.LongBreak && pomo.Round == 4 &&
                        pomo.Clock.Remaining.Ticks == before.PomodoroRuntime!.Clock!.RemainingTicks, "paused Pomodoro changed across process restart");
                    Check(!timers[0].Clock.IsRunning && timers[0].Clock.Remaining.Ticks == before.Timers[0].Runtime!.RemainingTicks, "paused countdown changed across process restart");
                    Click(window, "PomodoroReset_Click");
                    var saved = store.Load().PomodoroRuntime!;
                    Check(saved.Phase == PomodoroPhase.Focus && saved.CompletedFocusSessions == 0 && saved.Clock?.RemainingTicks == TimeSpan.FromMinutes(42).Ticks, "Pomodoro Reset did not save immediately");
                }
                else
                {
                    Check(!timers[0].Clock.IsRunning && timers[0].Clock.Remaining == TimeSpan.Zero && !timers[0].Clock.Tick(), "overdue timer did not complete once on startup");
                    Check(pomo.Phase == PomodoroPhase.Focus && pomo.Round == 2 && pomo.Clock.IsRunning &&
                        pomo.Clock.Remaining > TimeSpan.FromMinutes(21) && pomo.Clock.Remaining < TimeSpan.FromMinutes(22), "overdue Pomodoro did not catch up across phases on startup");
                    var saved = store.Load();
                    Check(saved.Timers[0].Runtime?.EndsAtUtc is null && saved.PomodoroRuntime?.Clock?.EndsAtUtc > DateTimeOffset.UtcNow, "startup completion was not checkpointed");
                }
            }
            catch (Exception ex) { failure = ex; }
            finally { window.Close(); app.Shutdown(); }
        }));
        app.Run(window);
        if (failure is not null) throw failure;
    }

    private static void Click(MainWindow window, string method, object? sender = null) =>
        typeof(MainWindow).GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(window, [sender ?? window, new RoutedEventArgs()]);
}
