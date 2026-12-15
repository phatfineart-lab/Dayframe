using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Button = System.Windows.Controls.Button;
using RadioButton = System.Windows.Controls.RadioButton;
using Color = System.Windows.Media.Color;

namespace Dayframe;

public partial class MainWindow
{
    private bool MotionEnabled => !_state.ReduceMotion && SystemParameters.ClientAreaAnimation;
    private Button? _settingsOrigin;
    private int _activeAccent = -1;

    private void OpenGroup_Click(object sender, RoutedEventArgs e)
    {
        _settingsOrigin = (Button)sender;
        OpenSettingsGroup((string)_settingsOrigin.Tag);
        SettingsBack.Focus();
    }

    private void SettingsBack_Click(object sender, RoutedEventArgs e)
    {
        var origin = _settingsOrigin;
        OpenSettingsGroup(null);
        (origin ?? OpenGeneral).Focus();
    }

    private void OpenSettingsGroup(string? key)
    {
        if (key == null) _settingsOrigin = null;
        SettingsTitle.Text = key switch
        {
            null => "Settings", "Music" => "Music & Lyrics", "Data" => "Data & Backup", _ => key
        };
        SettingsBack.Visibility = SettingsDetails.Visibility = key == null ? Visibility.Collapsed : Visibility.Visible;
        SettingsHome.Visibility = key == null ? Visibility.Visible : Visibility.Collapsed;
        foreach (FrameworkElement group in SettingsDetails.Children)
            group.Visibility = Equals(group.Tag, key) ? Visibility.Visible : Visibility.Collapsed;
        SettingsPage.ScrollToTop();
        UpdateSettingsStatus();
    }

    private void UpdateSettingsStatus()
    {
        if (SettingsSave == null) return;
        if (ProductivityGroup?.Visibility == Visibility.Visible && !string.IsNullOrEmpty(_hotkeyError))
        {
            SettingsSave.Text = "Not updated";
            SettingsSave.ToolTip = _hotkeyError;
            SettingsSave.Foreground = (Brush)FindResource("ErrorText");
            return;
        }
        SettingsSave.Text = SaveStatus.StartsWith("✓ Saved") ? "✓ Saved"
            : SaveStatus.StartsWith("Save failed") ? "Save failed"
            : SaveStatus.StartsWith("Saving") ? SaveStatus : "";
        SettingsSave.ToolTip = SaveStatus;
        SettingsSave.Foreground = (Brush)FindResource(SaveStatus.StartsWith("Save failed") ? "ErrorText" : "Cream");
    }

    private void Appearance_Changed(object sender, RoutedEventArgs e)
    {
        if (_syncingPreferences || !IsLoaded) return;
        if (sender is RadioButton choice && choice.GroupName == "Accent")
            _state.AccentIndex = AccentChoices.Children.IndexOf(choice);
        _state.ReduceMotion = MotionBox.IsChecked != true;
        _state.Comfortable = ComfortableDensity.IsChecked == true;
        ApplyAppearance();
        Save();
    }

    private void ApplyAppearance()
    {
        if (_activeAccent != _state.AccentIndex)
        {
            _activeAccent = _state.AccentIndex;
            var color = new[] { "#B44BDD", "#3475D5", "#008E85", "#CF437E", "#CF642C" }[_activeAccent];
            var accent = (Color)System.Windows.Media.ColorConverter.ConvertFromString(color);
            Resources["AccentFill"] = new SolidColorBrush(accent);
            if (_activeAccent == 0) Resources.Remove("IrisSelection");
            else
            {
                Color Tint(double amount) => Color.FromRgb((byte)(255 - (255 - accent.R) * amount),
                    (byte)(255 - (255 - accent.G) * amount), (byte)(255 - (255 - accent.B) * amount));
                var selection = new LinearGradientBrush(Tint(.18), Tint(.47), 83);
                selection.GradientStops.Add(new GradientStop(Tint(.35), .5));
                selection.Freeze();
                Resources["IrisSelection"] = selection;
            }
            if (_activeAccent == 0) Resources.Remove("SelectedGlass");
            else Resources["SelectedGlass"] = Resources["IrisSelection"];
            var glowHex = new[] { "#D59BFF", "#72B2FF", "#4DD8C8", "#FF99C3", "#FFBC87" }[_activeAccent];
            var glow = new System.Windows.Media.Effects.DropShadowEffect
            {
                BlurRadius = 14, ShadowDepth = 0, Opacity = 0.78,
                Color = (Color)System.Windows.Media.ColorConverter.ConvertFromString(glowHex)
            };
            glow.Freeze();
            Resources["RailGlowEffect"] = glow;
            SelectDuration(TimerMinutesBox.Text);
        }
        Resources["ListInset"] = new Thickness(6, _state.Comfortable ? 6 : 2, 6, _state.Comfortable ? 6 : 2);
        Resources["TimerRowHeight"] = _state.Comfortable ? 58d : 49d;
        if (!Equals(TaskPlanner.Tag, !_state.ReduceMotion))
        {
            TaskPlanner.Tag = !_state.ReduceMotion;
            _signalCount = -1;
            UpdateReminderSignal();
        }
        _todayFingerprint = "";
        if (_currentTab == "Today") RefreshToday(force: true);
    }

    private void CreateBackup_Click(object sender, RoutedEventArgs e) => LibraryView.Backup(this, this, BackupResult);
    private void RestoreSettings_Click(object sender, RoutedEventArgs e) => LibraryView.Restore(this, this, BackupResult);
}
