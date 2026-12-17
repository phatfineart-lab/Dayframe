using System.Windows;

namespace Dayframe;

public partial class MainWindow
{
    internal Func<DateTimeOffset> TaskClock { get; set; } = () => DateTimeOffset.UtcNow;
    private bool _archiveOpen;
    private int _archivedCount;

    // Keep the saved order intact. Reopening puts a task back among its original neighbours.
    private List<ChecklistTask> VisibleTasks(DateTimeOffset now) =>
        _state.OneTimeTasks.Where(t => !t.IsArchived(now)).OrderBy(t => t.Complete).ToList();

    private void ToggleTask(ChecklistTask task) => ChangeTaskProgress(task, task.Complete ? 0 : task.Target);

    private void ChangeTaskProgress(ChecklistTask task, int count)
    {
        if (!IsOneTimeList || !_state.OneTimeTasks.Contains(task)) return;
        var before = (task.Count, task.CompletedAt);
        task.SetTaskProgress(count, TaskClock());
        if (!Save()) (task.Count, task.CompletedAt) = before;
        if (task == _editingDaily) EditorDone.IsChecked = task.Complete;
        RefreshDaily();
    }

    private void RefreshArchiveIfDue()
    {
        if (_dragGrip != null || DailyForm.IsVisible) return;
        var now = TaskClock();
        if (_state.OneTimeTasks.Count(t => t.IsArchived(now)) != _archivedCount) RefreshDaily();
    }

    private void RefreshTaskArchive(List<ChecklistTask> visible)
    {
        ArchiveToggle.Visibility = IsOneTimeList ? Visibility.Visible : Visibility.Collapsed;
        ArchivePanel.Visibility = _archiveOpen ? Visibility.Visible : Visibility.Collapsed;
        if (!IsOneTimeList) return;
        _archivedCount = _state.OneTimeTasks.Count - visible.Count;
        ArchiveToggle.Content = _archiveOpen ? "‹ Back" : "Archive";
        ArchiveToggle.ToolTip = _archiveOpen ? "Back to tasks" : $"View archived tasks ({_archivedCount}). Done tasks move here after 3 days.";
        if (!_archiveOpen) return;
        TaskPageTitle.Text = "Archived";
        ArchiveEmpty.Visibility = _archivedCount == 0 ? Visibility.Visible : Visibility.Collapsed;
        ArchiveList.ItemsSource = _state.OneTimeTasks.Except(visible).OrderByDescending(t => t.CompletedAt).ToList();
    }

    private void ArchiveToggle_Click(object sender, RoutedEventArgs e)
    {
        _archiveOpen = !_archiveOpen;
        RefreshDaily();
        ArchiveScroll.ScrollToTop();
    }

    private void ReopenTask_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is ChecklistTask task) ChangeTaskProgress(task, 0);
    }
}
