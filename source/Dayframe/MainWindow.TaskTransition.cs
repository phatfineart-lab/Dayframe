using System.Windows;
using System.Windows.Automation;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace Dayframe;

public partial class MainWindow
{
    private DateTime _lastTaskCheck = DateTime.Now;
    private readonly DispatcherTimer _noticeTimeout = new() { Interval = TimeSpan.FromSeconds(45) };

    // Reuse the reminder heartbeat, aligned to :00 and :30 so a slot change is not 30s late.
    private void ScheduleReminderTick()
    {
        var now = DateTime.Now;
        _reminderTick.Interval = TimeSpan.FromMilliseconds(30050 - (now.Second % 30 * 1000 + now.Millisecond));
    }

    internal void CheckTaskTransition(DateTime now, bool reminderSent = false)
    {
        var change = TaskTransition.Crossed(_state.OneTimeTasks, _lastTaskCheck, now);
        _lastTaskCheck = now;
        if (change == null) return;

        TaskNoticeEnded.Text = $"Ended {change.Previous.Schedule!.End:HH:mm}  ·  {change.Previous.Title}";
        TaskNoticeNow.Text = $"Now  ·  {change.Current.Title}";
        var message = TaskNoticeEnded.Text + "\n" + TaskNoticeNow.Text;
        TaskNotice.ToolTip = message;
        AutomationProperties.SetName(TaskNotice, message);
        TaskNotice.Visibility = Visibility.Visible;
        _noticeTimeout.Stop();
        _noticeTimeout.Start();

        // The tray icon can only address one balloon at a time. Keep simultaneous reminder clicks intact.
        if (reminderSent || _tray is not { Visible: true }) return;
        _balloonPage = "Tasks";
        if (!IsTestHost)
        {
            static string Short(string line) => line.Length > 115 ? line[..114] + "…" : line;
            _tray.ShowBalloonTip(9000, "Dayframe · Task time is up",
                Short(TaskNoticeEnded.Text) + "\n" + Short(TaskNoticeNow.Text), Forms.ToolTipIcon.Info);
        }
    }

    private void DismissTaskNotice(object? sender, EventArgs e)
    {
        _noticeTimeout.Stop();
        TaskNotice.Visibility = Visibility.Collapsed;
    }

    private void OpenTaskCalendar(object? sender, RoutedEventArgs e)
    {
        // A shortcut must not discard an unfinished edit.
        if (ActivityPage.Editor.IsVisible || DailyForm.IsVisible)
        {
            TaskNoticeNow.Text = "Finish editing first to open Tasks.";
            return;
        }
        DismissTaskNotice(null, EventArgs.Empty);
        _archiveOpen = false;
        _state.TaskCalendarMode = true;
        SelectPage("Tasks");
        TaskPlanner.ShowToday();
        SchedulePreferenceSave();
    }

    private void OpenTrayBalloon()
    {
        OnReminderBalloon(clicked: true);
        ShowWidget();
        if (_balloonPage == "Tasks") OpenTaskCalendar(null, new RoutedEventArgs());
        else SelectPage(_balloonPage);
    }
}
