namespace Dayframe;

// Local wall times, like the planner. A change of slot never changes task progress.
internal sealed record TaskTransition(ChecklistTask Previous, ChecklistTask Current, DateTime At)
{
    internal static TaskTransition? Crossed(IEnumerable<ChecklistTask> tasks, DateTime since, DateTime now)
    {
        if (now <= since) return null;
        ChecklistTask? previous = null, current = null;
        foreach (var task in tasks)
        {
            if (task.Activity != null || task.Schedule is not { AllDay: false } slot ||
                slot.Start >= slot.End || slot.Start > now) continue;
            if (slot.End <= now)
            {
                // A completed intervening slot must not resurrect an earlier unfinished task.
                if (previous == null || slot.End > previous.Schedule!.End ||
                    (slot.End == previous.Schedule.End && previous.Complete && !task.Complete))
                    previous = task;
            }
            else if (!task.Complete && (current == null || slot.Start < current.Schedule!.Start))
                current = task;
        }
        if (previous == null || previous.Complete || current == null) return null;
        var end = previous.Schedule!.End;
        var start = current.Schedule!.Start;
        // A break delays the notice until the next slot. An overlap waits for the first slot to end.
        if (start > end && start.Date != end.Date) return null;
        var at = start > end ? start : end;
        if (at <= since || now - at > TimeSpan.FromMinutes(2)) return null;
        return new(previous, current, at);
    }
}
