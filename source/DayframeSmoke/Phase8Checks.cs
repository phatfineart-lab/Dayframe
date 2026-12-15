using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Dayframe;
using static Dayframe.HabitTracker;

internal static partial class Phase8Checks
{
    private static void Check(bool pass, string reason)
    {
        if (!pass) throw new Exception("Habit Tracker: " + reason);
    }

    public static void Logic()
    {
        var today = new DateOnly(2026, 12, 15);
        var now = today.ToDateTime(new TimeOnly(23, 59));
        ChecklistTask Create(DateOnly start, int goal = 1) => new()
        {
            Title = "Same name", Target = goal, ProgressDate = now.Date, Habit = new HabitHistory { Start = start }
        };
        var workout = Create(new DateOnly(2026, 11, 1));
        foreach (var d in Enumerable.Range(5, 12)) workout.Habit!.Days[new(2026, 11, d)] = new(1, 1);
        foreach (var d in new[] { 1, 2, 4, 6, 8, 9, 10, 11, 12, 13, 14 }) workout.Habit!.Days[new(2026, 12, d)] = new(1, 1);
        workout.Count = 1;
        var original = JsonSerializer.Serialize(workout.Habit);
        Check(Streaks(workout, today) == (8, 12) && Month(workout, today, today) is { Done: 12, Total: 15, Percent: 80 }, "workout reference");
        Check(Month(workout, today.AddMonths(-1), today) == new HabitMonth(12, 30), "previous month");
        Check(Month(workout, today.AddMonths(-2), today).Total == 0, "untracked month");
        Check(GetDay(workout, today.AddDays(1), today).State == HabitState.Future, "future result");
        Check(GetDay(workout, today.AddDays(-8), today).State == HabitState.Missed, "missing day");
        Check(JsonSerializer.Serialize(workout.Habit) == original && workout.Count == 1, "read changed data");

        var water = Create(today.AddDays(-5), 3);
        for (int i = 1; i <= 5; ++i) water.Habit!.Days[today.AddDays(-i)] = new(3, 3);
        water.Count = 2;
        Check(GetDay(water, today, today) == new HabitDay(HabitState.Partial, 2, 3) && Streaks(water, today) == (5, 5), "partial today broke streak");
        water.Count++;
        Check(Streaks(water, today) == (6, 6), "multi-goal counted more than once");
        water.Count = 0;
        Check(GetDay(water, today, today).State == HabitState.NotYet && Streaks(water, today) == (5, 5), "undo did not recalculate best");
        water.Count = 2;
        RollTo(water, now.AddMinutes(1));
        water.Target = 1;
        Check(water.Count == 0 && GetDay(water, today, today.AddDays(1)) == new HabitDay(HabitState.Partial, 2, 3)
            && Streaks(water, today.AddDays(1)) == (0, 5), "midnight, partial or target change");
        var late = Create(today.AddDays(-3));
        for (int i = 1; i <= 3; ++i) late.Habit!.Days[today.AddDays(-i)] = new(1, 1);
        Check(Month(late, today, today) is { Done: 3, Total: 4, Percent: 75 } && new HabitMonth(1, 8).Percent == 13, "mid-month or rounding");

        foreach (var last in new[] { new DateTime(2026, 12, 31), new DateTime(2024, 2, 28) })
        {
            var start = DateOnly.FromDateTime(last);
            var task = new ChecklistTask { ProgressDate = last, Count = 1 };
            RollTo(task, last);
            Check(Month(task, start, start) == new HabitMonth(1, 1), "first day");
            RollTo(task, last.AddDays(1));
            task.Count = 1;
            RollTo(task, last.AddDays(1));
            RollTo(task, last.AddDays(2));
            Check(Streaks(task, start.AddDays(2)) == (2, 2) && task.Habit!.Days.Count == 2, "year/leap boundary or duplicate");
            task.Count = 1;
            RollTo(task, last.AddDays(6));
            task.Target = 4;
            Check(task.Habit!.Days.Count == 3 && Streaks(task, start.AddDays(6)) == (0, 3)
                && GetDay(task, start.AddDays(4), start.AddDays(6)) == new HabitDay(HabitState.Missed, 0, 1), "offline days or old goal");
            task.Count = 3;
            RollTo(task, last.AddDays(1));
            Check(task.Count == 1 && task.Target == 1 && Streaks(task, start.AddDays(1)) == (2, 2), "rewind");
            task.Count = 0;
            task.Habit = JsonSerializer.Deserialize<HabitHistory>(JsonSerializer.Serialize(task.Habit));
            RollTo(task, last.AddDays(6));
            Check(task.Count == 3 && task.Target == 4 && task.Habit!.Days[start.AddDays(1)].Count == 0
                && !task.Habit.Days.ContainsKey(start.AddDays(6)), "clock correction lost later results");
        }

        var old = new ChecklistTask { ProgressDate = now.AddDays(-8), Count = 1 };
        RollTo(old, now);
        Check(FirstDay(old) == today.AddDays(-8) && Month(old, today, today) == new HabitMonth(1, 2) &&
            GetDay(old, today.AddDays(-1), today).State == HabitState.NotTracked, "invented pre-upgrade history");
        foreach (var invalid in new[] { default(DateTime), now.AddDays(2) })
        {
            var task = new ChecklistTask { ProgressDate = invalid, Count = 1 };
            RollTo(task, now);
            Check(task.Count == 0 && task.Habit!.Days.Count == 0 && FirstDay(task) == today, "unknown/future date created progress");
        }

        var local = Create(today.AddDays(-3));
        local.Habit!.Days[today.AddDays(-1)] = new(0, 1);
        var backup = Create(today.AddDays(-10), 2);
        backup.Id = local.Id;
        backup.Count = 2;
        foreach (int i in new[] { 1, 2, 6 }) backup.Habit!.Days[today.AddDays(-i)] = new(2, 2);
        List<ChecklistTask> rows = [local, workout];
        Merge(rows, [backup, late]);
        Merge(rows, [backup, late]);
        Check(rows.SequenceEqual([local, workout, late]) && local.Count == 0 && local.Target == 1
            && local.Habit.Days.Count == 2 && local.Habit.Days[today.AddDays(-1)].Count == 0
            && Month(local, today, today) == new HabitMonth(1, 11), "restore overlaid zero, duplicated days or reordered namesakes");
        var history = local.Habit;
        Check(!TryChange(rows, now.AddDays(1), () =>
        {
            local.Target = 9; local.Count = 4; local.Title = "Edit";
            rows.Remove(workout); rows.Reverse(); rows.Add(Create(today));
        }, () => false), "failed save reported success");
        Check(rows.SequenceEqual([local, workout, late]) && local.Title == "Same name" && local.Target == 1 && local.Count == 0
            && local.ProgressDate == now.Date && local.Habit == history && Streaks(workout, today) == (8, 12), "failed save leaked an edit or rollover");
        Check(TryChange(rows, now.AddDays(1), () => rows.Remove(workout), () => true) && rows.SequenceEqual([local, late]) &&
            local.Habit!.Days.Count == 3 && Create(today).Id != workout.Id, "retry, deletion or identity");
        Console.WriteLine("Phase 8 logic: calendar, streaks, goals, migration, gaps, clock changes, merge and rollback passed.");
    }
}
