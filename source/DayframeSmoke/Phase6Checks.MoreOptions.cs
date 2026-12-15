using Dayframe;
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;

// Regression checks for the two Phase 6 QA defects in Quick Add → Reminder → More options.
// They press the real More options button and read saved reminders back from disk.
internal static partial class Phase6Checks
{
    private sealed record EditorView(string Title, string Time, string Amount, string Currency, string Notes, bool Notify, bool Blink);

    private static async Task MoreOptionsRegression(MainWindow window, LibraryStore store, AppState live, string? captureDir)
    {
        Check(Path.GetFileName(store.Root).StartsWith("DayframeSmoke-", StringComparison.Ordinal), "More options checks must run on a temporary library.");
        var due = DateTime.Today.AddDays(2);
        var cancelDate = due.AddDays(40);
        var lockPath = Path.Combine(store.Root, "library.json.tmp");
        int Saved() => store.Load().Reminders.Count;
        ReminderItem SavedNamed(string title) => new LibraryStore().Load().Reminders.Single(r => r.Title == title);

        QuickAddWindow Open(string title)
        {
            var q = window.OpenQuickAdd(fromHotkey: false);
            ((RadioButton)q.FindName("ReminderMode")).IsChecked = true;
            ((TextBox)q.FindName("TitleBox")).Text = title;
            ((ComboBox)q.FindName("ReminderKindBox")).SelectedValue = ReminderKind.Subscription;
            ((DatePicker)q.FindName("ReminderDatePicker")).SelectedDate = due;
            ((ComboBox)q.FindName("ReminderTimeBox")).Text = "10:30";
            q.UpdateLayout();
            return q;
        }
        string Banner(QuickAddWindow q) => ((TextBlock)q.FindName("ErrorText")).Text;
        ComboBox Time(QuickAddWindow q) => (ComboBox)q.FindName("ReminderTimeBox");
        // Runs everything already queued on the UI thread, including the picker's deferred work.
        void Flush() => window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

        // Opens the editor through the real button; the callback runs while the modal dialog is up.
        bool WithEditor(QuickAddWindow q, Action<ReminderEditorWindow> act)
        {
            var opened = false;
            var op = q.Dispatcher.InvokeAsync(() =>
            {
                var editor = Application.Current.Windows.OfType<ReminderEditorWindow>().FirstOrDefault(w => w.IsVisible);
                if (editor == null) return;
                opened = true;
                try { act(editor); }
                finally { if (editor.IsVisible) editor.Close(); }
            }, DispatcherPriority.ApplicationIdle);
            ((Button)q.FindName("MoreOptionsButton")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            op.Abort();
            return opened;
        }
        void Save(ReminderEditorWindow editor) =>
            typeof(ReminderEditorWindow).GetMethod("Save", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(editor, null);
        EditorView Read(ReminderEditorWindow e) => new(
            Field<TextBox>(e, "_title").Text, Field<TextBox>(e, "_time").Text, Field<TextBox>(e, "_amount").Text,
            Field<TextBox>(e, "_currency").Text, Field<TextBox>(e, "_notes").Text,
            Field<CheckBox>(e, "_notify").IsChecked == true, Field<CheckBox>(e, "_blink").IsChecked == true);
        void FillAdvanced(ReminderEditorWindow e, string? rename = null)
        {
            if (rename != null) Field<TextBox>(e, "_title").Text = rename;
            Field<TextBox>(e, "_amount").Text = "123000";
            Field<TextBox>(e, "_currency").Text = "USD";
            Field<TextBox>(e, "_notes").Text = "Keep this note";
            Field<ComboBox>(e, "_repeat").SelectedValue = RepeatUnit.Monthly;
            Field<TextBox>(e, "_every").Text = "3";
            Field<TextBox>(e, "_lead").Text = "5";
            typeof(ReminderEditorWindow).GetField("_days", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(e, new System.Collections.Generic.List<int> { 5, 1 });
            Field<TextBox>(e, "_alertTime").Text = "08:15";
            Field<DatePicker>(e, "_cancel").SelectedDate = cancelDate;
            Field<CheckBox>(e, "_notify").IsChecked = false;
            Field<CheckBox>(e, "_blink").IsChecked = false;
        }
        void CheckAdvanced(ReminderItem r, string label)
        {
            Check(r.Amount == 123000m && r.Currency == "USD" && r.Notes == "Keep this note", $"{label}: amount, currency or notes were lost.");
            Check(r.DueAt == due.AddHours(10.5) && r.Repeat == RepeatUnit.Monthly && r.RepeatEvery == 3 && r.LeadDays == 5,
                $"{label}: date, time, repeat or lead days changed ({r.DueAt:yyyy-MM-dd HH:mm}, {r.Repeat} x{r.RepeatEvery}, {r.LeadDays}).");
            Check(r.FixedCancelAt == cancelDate.AddHours(10.5) && r.CancelBeforeDays == null, $"{label}: fixed cancellation date was lost.");
            Check(!r.Notify && !r.Blink && r.Kind == ReminderKind.Subscription && !r.Completed, $"{label}: Notify, Blink, type or status changed.");
            Check(r.AlertDays is [5, 1] && r.AlertTime == "08:15" && r.AlertOnDue, $"{label}: alert moments were lost.");
        }
        bool FailedWrite(Func<bool> action)
        {
            Directory.CreateDirectory(lockPath);
            try { return action(); }
            finally { Directory.Delete(lockPath); }
        }

        var baseline = Saved();

        // B: invalid input is rejected on both paths and never becomes a fallback time or date.
        var q = Open("QA invalid");
        foreach (var bad in new[] { "27:81", "", "  " })
        {
            Time(q).Text = bad;
            Check(!q.Submit() && Banner(q).Contains("Enter a time"), $"Add reminder accepted time '{bad}'.");
            Check(!WithEditor(q, _ => { }), $"More options opened the editor with time '{bad}'.");
            Check(Banner(q).Contains("Enter a time") && Time(q).Text == bad, $"More options cleared the error or replaced time '{bad}'.");
        }
        Time(q).Text = "10:30";
        var picker = (DatePicker)q.FindName("ReminderDatePicker");
        picker.SelectedDate = null;
        Check(!q.Submit() && Banner(q).Contains("valid due date"), "Add reminder accepted an empty date.");
        Check(!WithEditor(q, _ => { }) && Banner(q).Contains("valid due date"), "More options opened the editor with an empty date.");
        // Simulates typing: WPF only parses the picker text when it loses focus, then reverts invalid text.
        picker.SelectedDate = due;
        picker.ApplyTemplate();
        ((TextBox)picker.Template.FindName("PART_TextBox", picker)).Text = "45/45/2026";
        Check(!q.Submit() && Banner(q).Contains("valid due date"), "Add reminder used the previous date for unparsable date text.");
        Check(!WithEditor(q, _ => { }) && Banner(q).Contains("valid due date"), "More options used the previous date for unparsable date text.");
        picker.SelectedDate = null;
        picker.SelectedDate = due;
        Check(Saved() == baseline, "Invalid Quick Add input created a reminder.");
        q.Close();

        // B (Windows QA): the picker commits typed text on focus loss or Enter and used to restore the previous date.
        // Each button alone on a fresh window, then the full chain, all with the picker's own commit applied.
        DatePicker TypeDate(QuickAddWindow w, string text)
        {
            var p = (DatePicker)w.FindName("ReminderDatePicker");
            p.ApplyTemplate();
            ((TextBox)p.Template.FindName("PART_TextBox", p)).Text = text;
            // Same path as focus loss and Enter inside DatePicker.
            typeof(DatePicker).GetMethod("SetSelectedDate", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(p, null);
            Flush();
            return p;
        }
        bool StillRejected(DatePicker p) => p.SelectedDate == null && p.Text == "45/45/2026";
        q = Open("QA bad date add");
        var typed = TypeDate(q, "45/45/2026");
        Check(StillRejected(typed), $"The picker restored a date after rejecting typed text ({typed.SelectedDate:d}, '{typed.Text}').");
        Check(!q.Submit() && Banner(q).Contains("valid due date"), "Add reminder accepted a rejected date.");
        Flush();
        Check(StillRejected(typed) && !q.Submit() && Banner(q).Contains("valid due date"), "A second Add reminder accepted the rejected date.");
        q.Close();
        q = Open("QA bad date more");
        typed = TypeDate(q, "45/45/2026");
        Check(!WithEditor(q, _ => { }) && Banner(q).Contains("valid due date") && StillRejected(typed), "More options opened with a rejected date.");
        q.Close();
        q = Open("QA bad date chain");
        typed = TypeDate(q, "45/45/2026");
        Check(!q.Submit() && Banner(q).Contains("valid due date"), "Chain: Add reminder accepted a rejected date.");
        Flush();
        // DateEntryGuard restores the rejected text on the dispatcher after focus has moved.
        Check(!WithEditor(q, _ => { }) && Banner(q).Contains("valid due date"), "Chain: More options reopened the previous date after Add reminder.");
        Flush();
        Check(StillRejected(typed), "Chain: More options cleared the invalid date.");
        Check(!q.Submit(), "Chain: Add reminder accepted the rejected date after More options.");
        Flush();
        Check(StillRejected(typed), "Chain: Add reminder cleared the invalid date.");
        TypeDate(q, "");
        Check(!q.Submit() && Banner(q).Contains("valid due date") && !WithEditor(q, _ => { }), "An empty typed date was accepted.");
        typed.SelectedDate = due;
        Flush();
        Check(typed.SelectedDate == due && q.Submit() && SavedNamed("QA bad date chain").DueAt == due.AddHours(10.5), "Picking a valid date after a rejected one did not save it.");
        Check(Saved() == baseline + 1, "Rejected dates created a reminder.");
        baseline = Saved();
        q = Open("QA invalid");

        // B: a missing name may continue into the editor; explicit 00:00 and 10:30 pass through intact.
        ((TextBox)q.FindName("TitleBox")).Text = "";
        EditorView? untitled = null;
        Check(WithEditor(q, e => untitled = Read(e)) && untitled!.Title == "" && untitled.Time == "10:30", "More options did not open for a missing name.");
        Time(q).Text = "00:00";
        EditorView? midnight = null;
        Check(WithEditor(q, e => midnight = Read(e)) && midnight!.Time == "00:00", "Explicit 00:00 did not reach the editor.");
        ((TextBox)q.FindName("TitleBox")).Text = "QA midnight";
        Check(q.Submit() && SavedNamed("QA midnight").DueAt == due, "Explicit 00:00 was not saved as midnight.");
        q = Open("QA ten thirty");
        Check(WithEditor(q, Save) && SavedNamed("QA ten thirty").DueAt == due.AddHours(10.5), "10:30 did not pass through More options.");
        baseline = Saved();

        // A1: failed write after More options, then retry with Add reminder; the name changed in the editor.
        q = Open("QA invoice");
        var opened = FailedWrite(() => WithEditor(q, e => { FillAdvanced(e, rename: "QA invoice renamed"); Save(e); }));
        Check(opened && Saved() == baseline && live.Reminders.All(r => r.Title != "QA invoice renamed"), "Failed write created or kept a reminder.");
        Check(ReferenceEquals(window.ActiveQuickAdd, q) && Banner(q).Contains("nothing was added"), "Failed write closed Quick Add or showed a misleading message.");
        Check(((Border)q.FindName("KeptBanner")).Visibility == Visibility.Visible && !((ComboBox)q.FindName("ReminderKindBox")).IsEnabled,
            "Kept More options were not shown or the type stayed editable.");
        Check(((TextBox)q.FindName("TitleBox")).Text == "QA invoice renamed" && Time(q).Text == "10:30", "Quick Add did not show the editor's name and time.");
        q.UpdateLayout();
        if (captureDir != null) await CaptureAsync(q, captureDir, "phase6-quickadd-kept.png");
        Check(q.Submit() && !q.Submit(), "Retry after the write failure did not save exactly once.");
        Check(Saved() == baseline + 1, "Retry after the write failure did not create exactly one reminder.");
        CheckAdvanced(SavedNamed("QA invoice renamed"), "Add reminder retry");

        // A2: failed write, then reopen More options; the editor shows the kept fields and saves them.
        q = Open("QA second");
        Check(FailedWrite(() => WithEditor(q, e => { FillAdvanced(e); Save(e); })) && Saved() == baseline + 1, "Second failed write created a reminder.");
        EditorView? reopened = null;
        Check(WithEditor(q, e => { reopened = Read(e); Save(e); }), "More options did not reopen after the write failure.");
        Check(reopened is { Amount: "123000", Currency: "USD", Notes: "Keep this note", Time: "10:30", Notify: false, Blink: false },
            $"Reopened editor lost kept fields: {reopened}.");
        Check(Saved() == baseline + 2 && window.ActiveQuickAdd == null, "Saving from the reopened editor did not create exactly one reminder.");
        CheckAdvanced(SavedNamed("QA second"), "More options retry");

        // A3: failed write, reopen and cancel the editor, then cancel Quick Add; nothing is saved.
        q = Open("QA cancelled");
        Check(FailedWrite(() => WithEditor(q, e => { FillAdvanced(e); Save(e); })), "Editor did not open for the cancel case.");
        Check(WithEditor(q, _ => { }) && ((Border)q.FindName("KeptBanner")).Visibility == Visibility.Visible, "Cancelling the editor discarded the kept fields.");
        q.Close();
        Check(Saved() == baseline + 2 && live.Reminders.All(r => r.Title != "QA cancelled"), "Cancelling after a write failure created a reminder.");

        Console.WriteLine("Phase 6 More options: invalid date/time on both paths, explicit 00:00/10:30, and full draft kept across failed writes passed.");
    }
}
