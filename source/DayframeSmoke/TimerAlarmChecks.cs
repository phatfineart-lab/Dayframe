using Dayframe;
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

internal static class TimerAlarmChecks
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception("Timer alarm: " + message);
    }

    public static void Logic()
    {
        var now = TimeSpan.Zero;
        var plays = 0;
        var stops = 0;
        using var alarm = new TimerAlarm(() => plays++, () => stops++, () => now);
        Check(TimerAlarm.MaximumDuration == TimeSpan.FromMinutes(3), "timeout is not three minutes");
        Check(alarm.Start() && alarm.IsRinging && plays == 1, "initial completion did not start playback");
        now += TimeSpan.FromSeconds(90);
        Check(!alarm.Start() && plays == 1 && alarm.Remaining == TimeSpan.FromSeconds(90), "another completion overlapped or extended playback");
        now = TimeSpan.FromMinutes(3) - TimeSpan.FromMilliseconds(1);
        alarm.Tick();
        Check(alarm.IsRinging, "stopped before the deadline");
        now += TimeSpan.FromMilliseconds(1);
        alarm.Tick();
        Check(!alarm.IsRinging && stops == 1, "did not stop at the three-minute deadline");
        alarm.Tick(); alarm.Stop();
        Check(stops == 1, "duplicate stop");
        Check(alarm.Start(), "next alarm could not start");
        alarm.Stop();
        Check(!alarm.IsRinging && stops == 2, "manual dismissal did not stop playback");
        alarm.Start(); alarm.Dispose();
        Check(!alarm.IsRinging && stops == 3, "shutdown left playback running");

        using var unavailable = new TimerAlarm(() => throw new InvalidOperationException("test device failure"), () => { });
        unavailable.Start();
        Check(unavailable.IsRinging && unavailable.AudioFailed, "audio error lost the dismissible alert");
        unavailable.Stop();

        // Exercise the real timeout callback without waiting three minutes or relying on UI ticks.
        using var background = new TimerAlarm(() => { }, () => { });
        background.Start();
        var timer = (System.Threading.Timer)typeof(TimerAlarm).GetField("_timeout", Private)!.GetValue(background)!;
        timer.Change(20, System.Threading.Timeout.Infinite);
        Check(System.Threading.SpinWait.SpinUntil(() => !background.IsRinging, 3000), "background timeout needs a UI tick");
        Console.WriteLine("Timer alarm logic: 180-second boundary, shared deadline, dismissal, re-arm, audio failure, background timeout and disposal passed.");
    }

    public static void Ui(string directory, string output)
    {
        Directory.CreateDirectory(output);
        var store = new LibraryStore();
        Check(Path.GetFullPath(store.Root) == Path.GetFullPath(directory), "UI test is not isolated");
        store.Save(new AppState
        {
            AlwaysOnTop = false, SelectedTab = "Image",
            Timers = [new TimerDefinition { Minutes = 1 }, new TimerDefinition { Minutes = 2 }]
        });
        var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.InitializeComponent();
        var window = new MainWindow { ShowActivated = false, Width = 420, Height = 440 };
        using var native = new TimerAlarm(() => { }, () => { });
        var now = TimeSpan.Zero;
        var plays = 0;
        var stops = 0;
        using var alarm = new TimerAlarm(() =>
        {
            plays++;
            if (plays == 1) native.Start();
        }, () => { stops++; native.Stop(); }, () => now);
        var alarmField = typeof(MainWindow).GetField("_timerAlarm", Private)!;
        ((TimerAlarm)alarmField.GetValue(window)!).Dispose();
        alarmField.SetValue(window, alarm);
        Exception? failure = null;
        window.Loaded += (_, _) => window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(async () =>
        {
            try
            {
                var rows = ((ItemsControl)window.FindName("TimerItemsControl")).Items.Cast<TimerRow>().ToList();
                var banner = (Border)window.FindName("TimerAlarmBanner");
                var stop = (Button)window.FindName("StopTimerAlarmButton");
                var pomo = (PomodoroSession)typeof(MainWindow).GetField("_pomodoro", Private)!.GetValue(window)!;
                window.Hide();
                rows[0].Clock.Reset(TimeSpan.FromMilliseconds(100)); rows[0].Clock.Start();
                await Task.Delay(750);
                Check(!window.IsVisible && alarm.IsRinging && plays == 1, "hidden completion did not ring");
                Check(native.IsRinging && !native.AudioFailed, "native PCM loop did not load/play");
                Check(!rows[0].Clock.IsRunning && rows[0].Clock.Remaining == TimeSpan.Zero, "countdown did not finish");
                window.ShowFromAnotherLaunch();
                window.UpdateLayout();
                Check(alarm.IsRinging && banner.IsVisible && stop.IsVisible, "opening the app silenced or hid the alarm");
                Capture(window, output, "alarm-image-compact");
                now = TimeSpan.FromSeconds(15);
                rows[1].Clock.Restore(new CountdownState { EndsAtUtc = DateTimeOffset.UtcNow.AddSeconds(-1) }, TimeSpan.FromMinutes(rows[1].Definition.Minutes));
                Tick(window);
                Check(plays == 1 && alarm.Remaining == TimeSpan.FromSeconds(165), "overlapping timer reset the deadline");
                window.SelectPage("Focus");
                window.UpdateLayout();
                Check(alarm.IsRinging && stop.IsVisible, "page switch silenced the alarm");
                var pomoStart = (Button)window.FindName("PomodoroStartButton");
                Check(pomoStart.TranslatePoint(new Point(0, pomoStart.ActualHeight), window).Y <= banner.TranslatePoint(new Point(), window).Y,
                    "alarm overlaps the Pomodoro controls");
                Capture(window, output, "alarm-focus-compact");
                Check(stop.ActualWidth >= 100 && stop.ActualHeight >= 36 && stop.TranslatePoint(new Point(), window).X + stop.ActualWidth <= window.ActualWidth,
                    "dismiss button is clipped at minimum size");
                stop.Focus();
                var peer = new ButtonAutomationPeer(stop);
                ((IInvokeProvider)peer.GetPattern(PatternInterface.Invoke)!).Invoke();
                await Task.Delay(100);
                Check(!alarm.IsRinging && !native.IsRinging && stops == 1 && banner.Visibility == Visibility.Collapsed, "accessible Stop alarm action failed");
                Tick(window);
                Check(plays == 1, "dismissed timer immediately rang again");

                pomo.Clock.Restore(new CountdownState { EndsAtUtc = DateTimeOffset.UtcNow.AddSeconds(-1) }, TimeSpan.FromMinutes(pomo.FocusMinutes));
                Tick(window);
                Check(alarm.IsRinging && plays == 2, "Pomodoro completion did not ring");
                window.SelectPage("Tasks");
                Check(alarm.IsRinging, "another page dismissed the alarm");
                window.Hide();
                now += TimeSpan.FromMinutes(3) - TimeSpan.FromMilliseconds(1);
                Tick(window);
                Check(alarm.IsRinging, "auto-stop fired early");
                now += TimeSpan.FromMilliseconds(1);
                Tick(window);
                Check(!alarm.IsRinging && stops == 2 && banner.Visibility == Visibility.Collapsed, "hidden alarm did not auto-stop at three minutes");
                Tick(window);
                Check(plays == 2, "timeout immediately re-armed the old alarm");
                rows[0].Clock.Restore(new CountdownState { EndsAtUtc = DateTimeOffset.UtcNow.AddSeconds(-1) }, TimeSpan.FromMinutes(rows[0].Definition.Minutes));
                Tick(window);
                Check(alarm.IsRinging && plays == 3, "later countdown did not ring");
                window.Close();
                Check(!alarm.IsRinging && stops == 3, "window shutdown did not stop alarm");
                Console.WriteLine("Timer alarm UI: hidden countdown, silent playback callbacks, app-open/page-switch persistence, overlap, accessible dismissal, Pomodoro, accelerated 3-minute auto-stop and close passed.");
            }
            catch (Exception ex) { failure = ex; }
            finally { window.Close(); app.Shutdown(); }
        }));
        app.Run(window);
        if (failure is not null) throw failure;
    }

    private static void Tick(MainWindow window) => typeof(MainWindow).GetMethod("UpdateFocusClocks", Private)!.Invoke(window, null);

    private static void Capture(Window window, string output, string name)
    {
        window.UpdateLayout();
        var bitmap = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(window);
        var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create(Path.Combine(output, name + ".png")); png.Save(file);
    }
}
