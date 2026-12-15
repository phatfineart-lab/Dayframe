using System.Windows.Controls;
using System.Windows.Threading;

namespace Dayframe;

/// <summary>Keeps a rejected date entry rejected. When typed text cannot be parsed (on focus loss or Enter),
/// WPF's DatePicker silently restores the previous date, which would turn a refused entry into a valid-looking
/// one on the next click. The guard clears the date before that restore can happen, so every action keeps
/// failing until the user types or picks a valid date, then shows the typed text again.</summary>
public static class DateEntryGuard
{
    public static void Attach(DatePicker picker) =>
        picker.DateValidationError += (_, e) =>
        {
            var typed = e.Text;
            // Synchronous: the picker reads SelectedDate right after this event to decide what to restore.
            picker.SelectedDate = null;
            picker.Dispatcher.BeginInvoke(() => ShowTyped(picker, typed), DispatcherPriority.Normal);
        };

    private static void ShowTyped(DatePicker picker, string? typed)
    {
        // A date chosen or typed since then wins.
        if (picker.SelectedDate != null || !string.IsNullOrEmpty(picker.Text) || string.IsNullOrEmpty(typed)) return;
        picker.ApplyTemplate();
        if (picker.Template?.FindName("PART_TextBox", picker) is System.Windows.Controls.TextBox box) box.Text = typed;
    }
}
