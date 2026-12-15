using System.Windows;

namespace Dayframe;

public partial class MainWindow
{
    private static readonly bool IsTestHost = System.Reflection.Assembly.GetEntryAssembly()?.GetName().Name == "DayframeSmoke";
    private readonly TimerAlarm _timerAlarm = IsTestHost ? new TimerAlarm(() => { }, () => { }) : new();

    private void StartTimerAlarm(string heading)
    {
        _timerAlarm.Start();
        TimerAlarmHeading.Text = heading;
        UpdateTimerAlarmUi();
    }

    private void UpdateTimerAlarmUi()
    {
        _timerAlarm.Tick();
        TimerAlarmBanner.Visibility = _timerAlarm.IsRinging ? Visibility.Visible : Visibility.Collapsed;
        TimerChoices.Visibility = _timerAlarm.IsRinging ? Visibility.Collapsed : Visibility.Visible;
        FocusPreferences.Visibility = TimerChoices.Visibility;
        SidePanel.Margin = new Thickness(0, 54, 0, _timerAlarm.IsRinging ? 82 : 0);
        TodayPage.Margin = new Thickness(14, 54, 14, _timerAlarm.IsRinging ? 82 : 12);
        if (_timerAlarm.IsRinging)
            TimerAlarmDetail.Text = _timerAlarm.AudioFailed ? "Sound unavailable. Dismiss this alarm."
                : $"Ringing · auto-stop in {CountdownClock.Format(_timerAlarm.Remaining)}";
    }

    private void StopTimerAlarm_Click(object sender, RoutedEventArgs e)
    {
        _timerAlarm.Stop();
        UpdateTimerAlarmUi();
        SyncFocusTick();
    }
}
