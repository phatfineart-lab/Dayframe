using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using Button = System.Windows.Controls.Button;
using Forms = System.Windows.Forms;

namespace Dayframe;

public partial class MainWindow
{
    private string? _draftTaskColour;
    private bool _removingSwatches;

    private void SetDraftColour(string? hex)
    {
        var colour = TaskPalette.Resolve(hex);
        _draftTaskColour = colour?.Hex;
        TaskColourSample.Background = colour?.Fill ?? System.Windows.Media.Brushes.Transparent;
        TaskColourSample.BorderBrush = colour?.Edge ?? (System.Windows.Media.Brush)FindResource("Muted");
        TaskColourButton.ToolTip = $"Calendar colour · {colour?.Name ?? "Automatic"}";
    }

    private void TaskColour_Click(object sender, RoutedEventArgs e)
    {
        _removingSwatches = false;
        RefreshSwatches();
        TaskColourPopup.HorizontalOffset = TaskColourButton.ActualWidth - ((Border)TaskColourPopup.Child).Width;
        TaskColourPopup.IsOpen = true;
        var selected = PresetSwatches.Children.OfType<Button>().Concat(CustomSwatches.Children.OfType<Button>())
            .FirstOrDefault(button => Equals(button.Tag, _draftTaskColour));
        (selected ?? AutoColour).Focus();
    }

    private void PickColour(string? hex)
    {
        SetDraftColour(hex);
        TaskColourPopup.IsOpen = false;
        TaskColourButton.Focus();
    }

    private void AutoColour_Click(object sender, RoutedEventArgs e) => PickColour(null);

    private void TaskColourPopup_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        TaskColourPopup.IsOpen = false;
        TaskColourButton.Focus();
        e.Handled = true;
    }

    private void RefreshSwatches()
    {
        PresetSwatches.Children.Clear();
        CustomSwatches.Children.Clear();
        foreach (var preset in TaskPalette.Presets) PresetSwatches.Children.Add(Swatch(preset, false));
        foreach (var hex in _state.CustomTaskColors)
            if (TaskPalette.Resolve(hex) is { } custom) CustomSwatches.Children.Add(Swatch(custom, true));
        int count = _state.CustomTaskColors.Count;
        CustomColourLabel.Text = $"Custom · {count}/{TaskPalette.MaxCustom}";
        RemoveSwatch.IsEnabled = count > 0;
        RemoveSwatch.Content = _removingSwatches ? "Done" : "Remove";
        AddSwatch.IsEnabled = count < TaskPalette.MaxCustom;
        AddSwatch.ToolTip = AddSwatch.IsEnabled ? "Mix a custom colour" : "Remove a custom colour to add another";
        AutoColour.Content = _draftTaskColour == null ? "✓ Automatic" : "Automatic";
        AutoColour.ToolTip = "Use the calendar’s default colour for this task";
    }

    private Button Swatch(TaskColor colour, bool custom)
    {
        bool remove = custom && _removingSwatches;
        bool selected = colour.Hex == _draftTaskColour;
        var label = remove ? $"Remove {colour.Name} from palette" : colour.Name;
        var sample = custom ? TaskPalette.Paint(colour.Hex) : colour.Fill;
        var rgb = ((System.Windows.Media.SolidColorBrush)sample).Color;
        double luminance = .2126 * rgb.ScR + .7152 * rgb.ScG + .0722 * rgb.ScB;
        var button = new Button
        {
            Style = (Style)FindResource("FlatButton"), Height = 24, Margin = new Thickness(2),
            Padding = new Thickness(0), Background = sample, BorderBrush = colour.Edge,
            BorderThickness = new Thickness(selected ? 2 : 1),
            Foreground = luminance < .18 ? System.Windows.Media.Brushes.White : System.Windows.Media.Brushes.Black,
            Content = remove ? "×" : selected ? "✓" : "", Tag = colour.Hex, ToolTip = label
        };
        AutomationProperties.SetName(button, label + (selected ? ", selected" : ""));
        button.Click += (_, _) =>
        {
            if (!remove) { PickColour(colour.Hex); return; }
            var colours = _state.CustomTaskColors;
            int index = colours.IndexOf(colour.Hex);
            if (index < 0) return;
            colours.RemoveAt(index);
            if (!Save()) colours.Insert(index, colour.Hex);
            if (colours.Count == 0) _removingSwatches = false;
            RefreshSwatches();
            (RemoveSwatch.IsEnabled ? RemoveSwatch : AddSwatch).Focus();
        };
        return button;
    }

    private void RemoveSwatch_Click(object sender, RoutedEventArgs e)
    {
        _removingSwatches = !_removingSwatches;
        RefreshSwatches();
    }

    private sealed record ColourDialogOwner(IntPtr Handle) : Forms.IWin32Window;

    private void AddSwatch_Click(object sender, RoutedEventArgs e)
    {
        TaskColourPopup.IsOpen = false;
        using var dialog = new Forms.ColorDialog { FullOpen = true, SolidColorOnly = true };
        if (_draftTaskColour != null) dialog.Color = System.Drawing.ColorTranslator.FromHtml(_draftTaskColour);
        if (dialog.ShowDialog(new ColourDialogOwner(new WindowInteropHelper(this).Handle)) == Forms.DialogResult.OK)
            AcceptMixedColour($"#{dialog.Color.R:X2}{dialog.Color.G:X2}{dialog.Color.B:X2}");
        else TaskColourButton.Focus();
    }

    private void AcceptMixedColour(string hex)
    {
        if (TaskPalette.Clean(hex) is not { } key) return;
        var colours = _state.CustomTaskColors;
        if (!colours.Contains(key) && !TaskPalette.Presets.Any(preset => preset.Hex == key))
        {
            if (colours.Count >= TaskPalette.MaxCustom) return;
            colours.Add(key);
            if (!Save()) { colours.Remove(key); return; }
        }
        PickColour(key);
    }
}
