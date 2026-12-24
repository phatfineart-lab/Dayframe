using Microsoft.Win32;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace Dayframe;

public partial class MainWindow : Window
{
    private readonly LibraryStore _store = new();
    private readonly AppState _state;
    private readonly DispatcherTimer _slideTimer = new();
    private readonly DispatcherTimer _geometryTimer = new();
    private readonly DispatcherTimer _focusTick = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly DispatcherTimer _chromeHide = new() { Interval = TimeSpan.FromMilliseconds(350) };
    private readonly ObservableCollection<TimerRow> _timers = [];
    private readonly PomodoroSession _pomodoro = new();
    private readonly TopmostGuard _topmostGuard;
    private readonly List<(Animatable Target, DependencyProperty Property, AnimationClock Clock)> _photoClocks = [];
    private Forms.NotifyIcon? _tray;
    private Forms.ContextMenuStrip? _trayMenu;
    private Drawing.Icon? _trayIcon;
    private int _index;
    private bool _paused;
    private bool _shownSaveError;
    internal string SaveStatus { get; private set; } = "✓ Library loaded";
    private void SetSaveStatus(string status)
    {
        if (SaveStatus == status) return;
        SaveStatus = status;
        UpdateSettingsStatus();
        if (_tray != null) _tray.Text = "Dayframe · " + status;
    }
    private bool _panelOpen;
    private bool _settingStartupBox;
    private bool _updatingPresetSelection;

    public MainWindow()
    {
        InitializeComponent();
#if DEBUG
        // Makes the window discoverable by visual inspection tools in debug builds.
        ShowInTaskbar = true;
#endif
        _state = _store.Load(message => MessageBox.Show(message, "Recover Dayframe library",
            MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes, deferDailyRollover: true);
        _topmostGuard = new TopmostGuard(this, () => _state.AlwaysOnTop);
        InitializeMaximize();
        _pomodoro.Clock.DeadlineArmed += SyncFocusTick;
        _timers.CollectionChanged += (_, change) =>
        {
            if (change.OldItems != null)
                foreach (TimerRow row in change.OldItems) row.Clock.DeadlineArmed -= SyncFocusTick;
            if (change.NewItems != null)
                foreach (TimerRow row in change.NewItems) row.Clock.DeadlineArmed += SyncFocusTick;
            SyncFocusTick();
        };
        foreach (var timer in _state.Timers) _timers.Add(new TimerRow(timer));
        _pomodoro.SetDurations(_state.FocusMinutes, _state.ShortRestMinutes, _state.LongRestMinutes);
        _pomodoro.Restore(_state.PomodoroRuntime);
        _slideTimer.Tick += (_, _) => Advance(1);
        _geometryTimer.Interval = TimeSpan.FromMilliseconds(600);
        _geometryTimer.Tick += (_, _) => { _geometryTimer.Stop(); Save(); };
        _focusTick.Tick += (_, _) => UpdateFocusClocks();
        _chromeHide.Tick += (_, _) => ChromeHideElapsed();
    }

    private void MainGrid_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (MainGrid.ActualWidth > 0 && MainGrid.ActualHeight > 0)
            MainGrid.Clip = new RectangleGeometry(new Rect(0, 0, MainGrid.ActualWidth, MainGrid.ActualHeight), 26, 26);
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        // Revision 1 forced compact widgets to 640 DIP when Music was added.
        if (_state.LayoutRevision < 2)
        {
            if (_state.LayoutRevision == 1 && _state.Height == 640) _state.Height = Height;
            _state.LayoutRevision = 2;
        }
        if (_state.Width is >= 340 and < double.PositiveInfinity) Width = _state.Width.Value + 72;
        if (_state.Height is >= 440 and < double.PositiveInfinity) Height = Math.Max(_state.Height.Value, MinHeight);
        if (_state.Left is { } left && _state.Top is { } top &&
            left + Width > SystemParameters.VirtualScreenLeft &&
            top + Height > SystemParameters.VirtualScreenTop &&
            left < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth &&
            top < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight)
        {
            Left = left;
            Top = top;
        }
        ResolveSlide(null);
        ApplySettings();
        SetChromeVisible(_state.Slides.Count == 0 || IsMouseOver, false);
        CreateTrayIcon();
        LoadStartupSetting();
        TimerItemsControl.ItemsSource = _timers;
        SelectDuration(TimerMinutesBox.Text);
        LoadPomodoroSettings();
        UpdatePomodoroUi();
        InitializeWorkspace();
        if (_store.TaskDatesAddedOnLoad) Save();
        if (_currentTab == "Image") DisplayCurrent();
        UpdateFocusClocks();
        SyncFocusTick();
        if (_store.RecoveredPhotoCount > 0)
        {
            Save();
            NotifyTimer("Photos recovered", $"{_store.RecoveredPhotoCount} photo(s) were found in your library folder and added back.");
        }
    }

    public void ShowFromAnotherLaunch() => ShowWidget();

    private void ApplySettings()
    {
        Topmost = _state.AlwaysOnTop;
        _topmostGuard.QueueCheck();
        UpdateHeaderPills();
        PhotoImage.Stretch = _state.FillPhotos ? Stretch.UniformToFill : Stretch.Uniform;
        RestartTimer();
    }

    private void UpdateHeaderPills()
    {
        var gold = (Brush)FindResource("Gold");
        var cream = (Brush)FindResource("Cream");
        var muted = (Brush)FindResource("Muted");
        var activeBg = (Brush)FindResource("SelectedGlass");
        var defaultBg = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x65, 0xDC, 0xEA, 0xF9));
        var defaultBorder = (Brush)FindResource("GlassEdge");

        PinButton.Foreground = _state.AlwaysOnTop ? cream : (Brush)FindResource("PhotoText");
        PinButton.Background = _state.AlwaysOnTop ? activeBg : defaultBg;
        PinButton.BorderBrush = _state.AlwaysOnTop ? gold : defaultBorder;
        PinButton.ToolTip = _state.AlwaysOnTop ? "Always on top: on" : "Always on top: off";

        PanelButton.Foreground = _panelOpen ? gold : cream;
        PanelButton.Background = _panelOpen ? activeBg : defaultBg;
        PanelButton.BorderBrush = _panelOpen ? gold : defaultBorder;
        WorkspacePin.Foreground = PinButton.Foreground;
        WorkspacePin.Background = PinButton.Background;
        WorkspacePin.BorderBrush = PinButton.BorderBrush;

        var order = PlayOrder;
        int position = CurrentSlide is { } current ? order.IndexOf(current) + 1 : 0;
        SlidePositionText.Text = position == 0 ? "" : $"·  {position} / {order.Count}" + (_paused ? "  ·  PAUSED" : "");
        SlidePositionText.ToolTip = _state.PlayingAlbum ?? "All";
    }

    private void RestartTimer()
    {
        _slideTimer.Stop();
        _slideTimer.Interval = TimeSpan.FromSeconds(SlideSeconds);
        if (IsVisible && _currentTab == "Image" && !_paused && PlayOrder.Count > 1) _slideTimer.Start();
    }

    public bool LibraryChanged(string? preferredId = null)
    {
        var old = (_state.PlayingAlbum, _index);
        ResolveSlide(preferredId);
        if (!Save()) { (_state.PlayingAlbum, _index) = old; return false; }
        ApplySettings();
        DisplayCurrent();
        return true;
    }

    private int _photoVersion;
    private readonly System.Threading.SemaphoreSlim _photoDecoder = new(1, 1);
    private (string File, int Width, int Height, bool Fill, PhotoCrop? Crop)? _shownPhoto;
    private readonly DispatcherTimer _photoResize = new() { Interval = TimeSpan.FromMilliseconds(350) };

    internal static BitmapImage DecodePhoto(string path, int width, int height, bool fill)
    {
        using var stream = File.OpenRead(path);
        var info = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0];
        double x = width / (double)info.PixelWidth, y = height / (double)info.PixelHeight;
        double scale = Math.Min(1, fill ? Math.Max(x, y) : Math.Min(x, y));
        int pixels = Math.Max(1, (int)Math.Ceiling(info.PixelWidth * scale));
        stream.Position = 0;
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.DecodePixelWidth = pixels;
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        return image;
    }

    private async void DisplayCurrent(bool transition = false)
    {
        var version = ++_photoVersion;
        if (!IsVisible || _currentTab != "Image") return;
        BeginFade(transition);
        var showingPhoto = _state.Slides.Count > 0 && _state.Slides[_index].Kind == SlideKind.Photo;
        if (!showingPhoto)
        {
            _shownPhoto = null;
            PhotoImage.Source = null;
            PhotoImage.Visibility = Visibility.Collapsed;
        }
        PhotoBackdrop.Visibility = Visibility.Collapsed;
        QuoteCard.Visibility = Visibility.Collapsed;
        EmptyPanel.Visibility = Visibility.Collapsed;
        Root.Background = System.Windows.Media.Brushes.Transparent;
        StopPhotoMotion();

        if (_state.Slides.Count == 0)
        {
            Root.Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(178, 191, 219));
            EmptyTitle.Text = "Make room for good moments.";
            EmptyDetail.Text = "Add family photos, favorite memories, or a few words you want to see each day.";
            EmptyPanel.Visibility = Visibility.Visible;
            UpdateHeaderPills();
            SetChromeVisible(true, false);
            return;
        }

        var slide = _state.Slides[_index];
        if (slide.Kind == SlideKind.Photo)
        {
            try
            {
                var path = _store.GetPhotoPath(slide);
                var dpi = VisualTreeHelper.GetDpi(this);
                int w = (int)Math.Ceiling((Width - 72) * dpi.DpiScaleX * 1.12);
                int h = (int)Math.Ceiling(Height * dpi.DpiScaleY * 1.12);
                var crop = slide.Crop;
                var ratio = FrameRatio;
                var key = (path, w, h, _state.FillPhotos, crop);
                if (_shownPhoto != key)
                {
                    if (_shownPhoto?.File == path) StartPhotoMotion();
                    await _photoDecoder.WaitAsync();
                    try
                    {
                        if (version != _photoVersion) return;
                        var image = await Task.Run(() => RenderSlide(path, w, h, key.FillPhotos, crop, ratio));
                        if (version != _photoVersion || !IsVisible || _currentTab != "Image") return;
                        PhotoImage.Source = image;
                        _shownPhoto = key;
                    }
                    finally { _photoDecoder.Release(); }
                }
                PhotoImage.Stretch = crop != null ? Stretch.Fill : _state.FillPhotos ? Stretch.UniformToFill : Stretch.Uniform;
                PhotoImage.Visibility = Visibility.Visible;
                PhotoBackdrop.Visibility = _state.FillPhotos ? Visibility.Visible : Visibility.Collapsed;
                StartPhotoMotion();
            }
            catch
            {
                if (version != _photoVersion || !IsVisible || _currentTab != "Image") return;
                _shownPhoto = null;
                PhotoImage.Source = null;
                PhotoImage.Visibility = Visibility.Collapsed;
                Root.Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(178, 191, 219));
                EmptyTitle.Text = "Photo unavailable";
                EmptyDetail.Text = "This image could not be opened. You can remove it from the library and add it again.";
                EmptyPanel.Visibility = Visibility.Visible;
            }
        }
        else
        {
            QuoteText.Text = slide.Text;
            QuoteText.FontSize = slide.Text.Length > 220 ? 20 : slide.Text.Length > 125 ? 24 : 28;
            QuoteText.LineHeight = QuoteText.FontSize * 1.43;
            var hasAttribution = !string.IsNullOrWhiteSpace(slide.Attribution);
            QuoteRule.Visibility = hasAttribution ? Visibility.Visible : Visibility.Collapsed;
            QuoteAttribution.Text = hasAttribution ? "— " + slide.Attribution : "";
            QuoteCard.Visibility = Visibility.Visible;
        }
        FinishFade();
        UpdateHeaderPills();
        SetChromeVisible(IsMouseOver, false);
    }

    private void StartPhotoMotion()
    {
        StopPhotoMotion();
        if (_currentTab != "Image") return;
        if (!MotionEnabled || CurrentSlide?.Crop != null)
        {
            PhotoScale.ScaleX = PhotoScale.ScaleY = 1;
            PhotoPan.X = PhotoPan.Y = 0;
            return;
        }
        PhotoScale.ScaleX = 1.025;
        PhotoScale.ScaleY = 1.025;
        PhotoPan.X = -3;
        PhotoPan.Y = 2;
        var duration = TimeSpan.FromSeconds(Math.Clamp(SlideSeconds / 2.0, 3.0, 25.0));
        AddMotion(PhotoScale, ScaleTransform.ScaleXProperty, 1.025, 1.085, duration);
        AddMotion(PhotoScale, ScaleTransform.ScaleYProperty, 1.025, 1.085, duration);
        AddMotion(PhotoPan, TranslateTransform.XProperty, -3, 3, duration);
        AddMotion(PhotoPan, TranslateTransform.YProperty, 2, -2, duration);
        if (_paused) foreach (var item in _photoClocks) item.Clock.Controller?.Pause();
    }

    private void AddMotion(Animatable target, DependencyProperty property, double from, double to, TimeSpan duration)
    {
        var animation = new DoubleAnimation(from, to, new Duration(duration))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
        };
        var clock = (AnimationClock)animation.CreateClock(true);
        target.ApplyAnimationClock(property, clock);
        _photoClocks.Add((target, property, clock));
    }

    private void StopPhotoMotion()
    {
        foreach (var item in _photoClocks) item.Target.ApplyAnimationClock(item.Property, null);
        _photoClocks.Clear();
    }

    private void Window_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e) => SetChromeVisible(true);

    // A brush past the window edge on the way to the rail used to hide the tabs at once.
    // Wait a moment and confirm the pointer really is outside before hiding.
    private void Window_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        _chromeHide.Stop();
        _chromeHide.Start();
    }

    private void ChromeHideElapsed()
    {
        _chromeHide.Stop();
        if (!PointerInsideWindow())
        {
            SetChromeVisible(false);
            return;
        }
        // The pointer is still inside the window's rectangle even though WPF saw it leave: it is over
        // a fully transparent region, which a layered window reports as outside. A photo letterboxed
        // by Stretch="Uniform" leaves such bands, and no further MouseLeave would ever arrive from
        // there — so keep checking rather than leaving the controls on screen for good.
        SetChromeVisible(true);
        _chromeHide.Start();
    }

    private bool PointerInsideWindow()
    {
        if (!IsVisible) return false;
        try
        {
            var cursor = Forms.Cursor.Position;
            var point = PointFromScreen(new System.Windows.Point(cursor.X, cursor.Y));
            return point.X >= 0 && point.Y >= 0 && point.X < ActualWidth && point.Y < ActualHeight;
        }
        catch (InvalidOperationException) { return false; }
    }

    private void SetChromeVisible(bool visible, bool animated = true)
    {
        _chromeHide.Stop();
        if (_state.Slides.Count == 0 || _currentTab != "Image" || _usingKeyboard) visible = true;
        SetNavigationVisible(visible, animated);
        ChromeOverlay.IsHitTestVisible = visible;
        ChromeOverlay.IsEnabled = visible;
        if (!animated || !MotionEnabled)
        {
            ChromeOverlay.BeginAnimation(OpacityProperty, null);
            ChromeShift.BeginAnimation(TranslateTransform.YProperty, null);
            ChromeOverlay.Opacity = visible ? 1 : 0;
            ChromeShift.Y = visible ? 0 : -8;
            return;
        }
        var easing = new CubicEase { EasingMode = EasingMode.EaseOut };
        ChromeOverlay.BeginAnimation(OpacityProperty, new DoubleAnimation(visible ? 1 : 0, TimeSpan.FromMilliseconds(visible ? 260 : 320)) { EasingFunction = easing });
        ChromeShift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(visible ? 0 : -8, TimeSpan.FromMilliseconds(visible ? 260 : 320)) { EasingFunction = easing });
    }

    private void CreateTrayIcon()
    {
        try
        {
            using var stream = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Dayframe;component/Assets/Dayframe.ico"))!.Stream;
            _trayIcon = new Drawing.Icon(stream);
            _trayMenu = new Forms.ContextMenuStrip();
            var showItem = new Forms.ToolStripMenuItem("Show widget", null, (_, _) => Dispatcher.BeginInvoke(() => { if (IsVisible) HideWidget(); else ShowWidget(); }));
            var pauseItem = new Forms.ToolStripMenuItem("Pause", null, (_, _) => Dispatcher.BeginInvoke(() => Pause_Click(this, new RoutedEventArgs())));
            _trayMenu.Items.Add(showItem);
            _trayMenu.Items.Add(new Forms.ToolStripMenuItem("Next image", null, (_, _) => Dispatcher.BeginInvoke(() => Advance(1))));
            _trayMenu.Items.Add(pauseItem);
            _trayMenu.Items.Add(new Forms.ToolStripMenuItem("Timer & Pomodoro", null, (_, _) => Dispatcher.BeginInvoke(() => { ShowWidget(); SetPanelOpen(true); })));
            _trayMenu.Items.Add(new Forms.ToolStripMenuItem("Library", null, (_, _) => Dispatcher.BeginInvoke(() => { ShowWidget(); Library_Click(this, new RoutedEventArgs()); })));
            _trayMenu.Items.Add(new Forms.ToolStripSeparator());
            var retry = new Forms.ToolStripMenuItem("Retry saving library", null, (_, _) => Dispatcher.BeginInvoke(() => Save()));
            _trayMenu.Items.Add(retry);
            _trayMenu.Opening += (_, _) => retry.Visible = SaveStatus.StartsWith("Save failed");
            _trayMenu.Items.Add(new Forms.ToolStripMenuItem("Exit Dayframe", null, (_, _) => Dispatcher.BeginInvoke(Close)));
            _trayMenu.Opening += (_, _) => { showItem.Text = IsVisible ? "Hide widget" : "Show widget"; pauseItem.Text = _paused ? "Resume" : "Pause"; };
            _tray = new Forms.NotifyIcon { Icon = _trayIcon, Text = "Dayframe", ContextMenuStrip = _trayMenu, Visible = true };
            _tray.DoubleClick += (_, _) => Dispatcher.BeginInvoke(ShowWidget);
            _tray.BalloonTipClicked += (_, _) => Dispatcher.BeginInvoke(OpenTrayBalloon);
            _tray.BalloonTipShown += (_, _) => Dispatcher.BeginInvoke(() => OnReminderBalloon(clicked: false));
            _trayMenu.Items.Insert(1, new Forms.ToolStripMenuItem("Quick Add", null, (_, _) => Dispatcher.BeginInvoke(() => OpenQuickAdd(fromHotkey: false))));
            _trayMenu.Items.Insert(2, new Forms.ToolStripMenuItem("Today", null, (_, _) => Dispatcher.BeginInvoke(() => { ShowWidget(); SelectPage("Today"); })));
            _trayMenu.Items.Insert(6, new Forms.ToolStripMenuItem("Reminders", null, (_, _) => Dispatcher.BeginInvoke(() => { ShowWidget(); SelectPage("Reminder"); })));
            _trayMenu.Items.Insert(7, new Forms.ToolStripMenuItem("Calendar", null, (_, _) => Dispatcher.BeginInvoke(() => { ShowWidget(); SelectPage("Calendar"); })));
        }
        catch (Exception ex)
        {
            ShowInTaskbar = true;
            MessageBox.Show($"The system tray icon could not start. Dayframe will stay in the taskbar.\n\n{ex.Message}", "Dayframe", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void ShowWidget()
    {
        // --after-update suppresses activation on first launch. Explicit tray restore needs it for maximized WPF windows.
        if (WindowState == WindowState.Maximized) ShowActivated = true;
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        SetChromeVisible(IsMouseOver, false);
    }

    private void HideWidget()
    {
        if (_tray == null) { WindowState = WindowState.Minimized; return; }
        Hide();
    }

    private void Panel_Click(object sender, RoutedEventArgs e) => SetPanelOpen(!_panelOpen);

    private void SetPanelOpen(bool open) => SelectPage(open ? "Focus" : "Image");

    private void SyncFocusTick()
    {
        var active = _timerAlarm.IsRinging || _pomodoro.Clock.IsRunning || _timers.Any(t => t.Clock.IsRunning);
        _focusTick.IsEnabled = active;
    }

    private void UpdateFocusClocks()
    {
        UpdateTimerAlarmUi();
        var completed = new List<TimerRow>();
        foreach (var timer in _timers)
        {
            if (!timer.Clock.IsRunning) continue;
            if (timer.Clock.Tick())
            {
                timer.Status = "Time is up.";
                completed.Add(timer);
            }
            if (_panelOpen && IsVisible || !timer.Clock.IsRunning) timer.Refresh();
        }
        var phaseChanged = _pomodoro.Tick();
        if (phaseChanged || (_panelOpen && IsVisible && _pomodoro.Clock.IsRunning)) UpdatePomodoroUi();
        SyncFocusTick();
        if (completed.Count == 0 && !phaseChanged) return;
        StartTimerAlarm(completed.Count > 1 ? $"{completed.Count} timers finished" : completed.Count == 1 ? "Timer finished" : "Pomodoro phase finished");
        // Persist consumed deadlines before notifying, so reopening cannot repeat old alerts.
        if (!Save()) return;
        var messages = new List<string>();
        if (completed.Count > 0)
            messages.Add(completed.Count == 1
                ? $"Your {completed[0].Definition.Minutes} minute timer is finished."
                : $"{completed.Count} countdown timers finished.");
        if (phaseChanged)
        {
            var phase = _pomodoro.Phase switch
            {
                PomodoroPhase.Focus => "Time to focus",
                PomodoroPhase.ShortBreak => "Take a short rest",
                _ => "Take a long rest"
            };
            PomodoroStatus.Text = "In progress.";
            messages.Add(phase + ". Pomodoro has continued to the current phase.");
        }
        NotifyTimer(completed.Count > 0 ? "Timer complete" : "Pomodoro", string.Join("\n", messages));
    }

    private void NotifyTimer(string title, string message)
    {
        _balloonPage = "Focus";
        if (!IsTestHost && _tray is { Visible: true }) _tray.ShowBalloonTip(5000, title, message, Forms.ToolTipIcon.Info);
    }

    private void UpdatePomodoroUi()
    {
        PomodoroDisplay.Text = CountdownClock.Format(_pomodoro.Clock.Remaining);
        PomodoroPhaseText.Text = _pomodoro.Phase switch
        {
            PomodoroPhase.Focus => "Focus",
            PomodoroPhase.ShortBreak => "Short rest",
            _ => "Long rest"
        };
        PomodoroRound.Text = $"  ·  {_pomodoro.Round}/4";
        // Dash lengths are measured in stroke widths on the 112-unit ring.
        double arc = Math.Round(_pomodoro.Progress * Math.PI * 106 / 6, 2);
        if (PomoRing.StrokeDashArray.Count == 0 || PomoRing.StrokeDashArray[0] != arc)
            PomoRing.StrokeDashArray = new DoubleCollection { arc, 60 };
        PomoRing.Opacity = arc > 0 ? 1 : 0;

        PomodoroStartButton.Content = _pomodoro.Clock.IsRunning ? "Pause" : "Start";
        PresetBox.IsEnabled = !_pomodoro.Clock.IsRunning;
        PresetNameBox.IsEnabled = !_pomodoro.Clock.IsRunning;
        FocusMinutesBox.IsEnabled = !_pomodoro.Clock.IsRunning;
        ShortRestMinutesBox.IsEnabled = !_pomodoro.Clock.IsRunning;
        LongRestMinutesBox.IsEnabled = !_pomodoro.Clock.IsRunning;
        ApplyLengthsButton.IsEnabled = !_pomodoro.Clock.IsRunning;
        SavePresetButton.IsEnabled = !_pomodoro.Clock.IsRunning;
        DeletePresetButton.IsEnabled = !_pomodoro.Clock.IsRunning && PresetBox.SelectedItem is PomodoroPreset && _state.PomodoroPresets.Count > 1;
    }

    private void QuickTimerChip_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is string minutes)
        {
            TimerMinutesBox.Text = minutes;
            SelectDuration(minutes);
            if (TimerForm.IsVisible) TimerLabelBox.Focus();
            else TimerAdd_Click(sender, e);
        }
    }

    private void SelectDuration(string value)
    {
        foreach (System.Windows.Controls.Button button in TimerChoices.Children)
            button.Background = (Brush)FindResource(Equals(button.Tag, value) ? "IrisSelection" : "GlassFill");
    }

    private void FocusPreferences_Click(object sender, RoutedEventArgs e)
    {
        SelectPage("Settings");
        OpenSettingsGroup("Productivity");
        FocusSettingsExpander.IsExpanded = true;
        SettingsPage.UpdateLayout();
        FocusSettingsExpander.BringIntoView(new Rect(0, 0, 1, 1));
        FocusMinutesBox.Focus();
    }

    private void TimerForm_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter) TimerAdd_Click(sender, e);
        else if (e.Key == Key.Escape) AddTimerToggle_Click(sender, e);
        else return;
        e.Handled = true;
    }

    private void AddTimerToggle_Click(object sender, RoutedEventArgs e)
    {
        bool open = TimerForm.Visibility != Visibility.Visible;
        TimerForm.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        AddTimerToggle.Content = open ? "Cancel" : "+ Timer";
        TimerAddStatus.Text = "";
        TimerLabelBox.Clear();
        if (open) { PanelScroller.ScrollToTop(); TimerMinutesBox.Focus(); TimerMinutesBox.SelectAll(); }
        else AddTimerToggle.Focus();
    }

    private bool TryGetTimerMinutes(out int minutes)
    {
        if (int.TryParse(TimerMinutesBox.Text, NumberStyles.None, CultureInfo.InvariantCulture, out minutes) && minutes is >= 1 and <= 999) return true;
        TimerAddStatus.Foreground = (Brush)FindResource("ErrorText");
        TimerAddStatus.Text = "Enter 1 to 999 minutes.";
        TimerMinutesBox.Focus();
        TimerMinutesBox.SelectAll();
        return false;
    }

    private void TimerAdd_Click(object sender, RoutedEventArgs e)
    {
        if (!TryGetTimerMinutes(out var minutes)) return;
        string label = TimerLabelBox.Text.Trim();
        var definition = new TimerDefinition { Minutes = minutes, Label = label.Length == 0 ? null : label };
        _state.Timers.Add(definition);
        var timer = new TimerRow(definition) { Status = "Counting down." };
        _timers.Add(timer);
        timer.Clock.Start();
        timer.Refresh();
        if (!Save())
        {
            _timers.Remove(timer);
            _state.Timers.Remove(definition);
            return;
        }
        SelectDuration(TimerMinutesBox.Text);
        if (TimerForm.IsVisible) AddTimerToggle_Click(sender, e);
        TimerItemsControl.UpdateLayout();
        (TimerItemsControl.ItemContainerGenerator.ContainerFromItem(timer) as FrameworkElement)?.BringIntoView();
    }

    private static TimerRow? TimerFromButton(object sender) => (sender as FrameworkElement)?.Tag as TimerRow;

    private void TimerStart_Click(object sender, RoutedEventArgs e)
    {
        var timer = TimerFromButton(sender);
        if (timer == null) return;
        if (timer.Clock.IsRunning)
        {
            timer.Clock.Pause();
            timer.Status = "Paused.";
        }
        else
        {
            if (timer.Clock.Remaining == TimeSpan.Zero)
                timer.Clock.Reset(TimeSpan.FromMinutes(timer.Definition.Minutes));
            timer.Clock.Start();
            timer.Status = "Counting down.";
        }
        timer.Refresh();
        Save();
    }

    private void TimerReset_Click(object sender, RoutedEventArgs e)
    {
        var timer = TimerFromButton(sender);
        if (timer == null) return;
        timer.Clock.Reset(TimeSpan.FromMinutes(timer.Definition.Minutes));
        timer.Status = "Ready when you are.";
        timer.Refresh();
        Save();
    }

    private void TimerRemove_Click(object sender, RoutedEventArgs e)
    {
        var timer = TimerFromButton(sender);
        if (timer == null) return;
        timer.Clock.Pause();
        _timers.Remove(timer);
        _state.Timers.Remove(timer.Definition);
        TimerAddStatus.Text = "Timer removed.";
        Save();
    }

    private void PomodoroStart_Click(object sender, RoutedEventArgs e)
    {
        UpdateFocusClocks();
        if (_pomodoro.Clock.IsRunning) _pomodoro.Clock.Pause();
        else
        {
            if (_pomodoro.Clock.Remaining == TimeSpan.Zero) _pomodoro.Advance();
            _pomodoro.Clock.Start();
        }
        PomodoroStatus.Text = _pomodoro.Clock.IsRunning ? "In progress." : "Paused.";
        UpdatePomodoroUi();
        Save();
    }

    private void PomodoroSkip_Click(object sender, RoutedEventArgs e)
    {
        _pomodoro.Advance();
        PomodoroStatus.Text = "Ready for the next phase.";
        UpdatePomodoroUi();
        Save();
    }

    private void PomodoroReset_Click(object sender, RoutedEventArgs e)
    {
        _pomodoro.Reset();
        PomodoroStatus.Text = $"{_pomodoro.FocusMinutes} min focus · {_pomodoro.ShortRestMinutes} min rest";
        UpdatePomodoroUi();
        Save();
    }

    private void LoadPomodoroSettings()
    {
        _updatingPresetSelection = true;
        PresetBox.ItemsSource = _state.PomodoroPresets;
        var selected = _state.PomodoroPresets.FirstOrDefault(p => p.Id == _state.SelectedPomodoroPresetId);
        PresetBox.SelectedItem = selected;
        PresetNameBox.Text = selected?.Name ?? "";
        SetLengthInputs(_state.FocusMinutes, _state.ShortRestMinutes, _state.LongRestMinutes);
        PomodoroStatus.Text = _pomodoro.Clock.IsRunning ? "In progress."
            : _state.PomodoroRuntime is not null ? "Ready to continue."
            : $"{_state.FocusMinutes} min focus · {_state.ShortRestMinutes} min rest";
        _updatingPresetSelection = false;
    }

    private void SetLengthInputs(int focus, int shortRest, int longRest)
    {
        FocusMinutesBox.Text = focus.ToString(CultureInfo.InvariantCulture);
        ShortRestMinutesBox.Text = shortRest.ToString(CultureInfo.InvariantCulture);
        LongRestMinutesBox.Text = longRest.ToString(CultureInfo.InvariantCulture);
    }

    private bool TryReadPomodoroLengths(out int focus, out int shortRest, out int longRest)
    {
        focus = shortRest = longRest = 0;
        foreach (var box in new[] { FocusMinutesBox, ShortRestMinutesBox, LongRestMinutesBox })
        {
            if (int.TryParse(box.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var value) && value is >= 1 and <= 999) continue;
            LengthsValidation.Text = "Enter 1 to 999 minutes in each field.";
            box.Focus();
            box.SelectAll();
            return false;
        }
        focus = int.Parse(FocusMinutesBox.Text, CultureInfo.InvariantCulture);
        shortRest = int.Parse(ShortRestMinutesBox.Text, CultureInfo.InvariantCulture);
        longRest = int.Parse(LongRestMinutesBox.Text, CultureInfo.InvariantCulture);
        LengthsValidation.Text = "";
        return true;
    }

    private void ApplyPomodoroLengths(int focus, int shortRest, int longRest)
    {
        _state.FocusMinutes = focus;
        _state.ShortRestMinutes = shortRest;
        _state.LongRestMinutes = longRest;
        _pomodoro.SetDurations(focus, shortRest, longRest);
        PomodoroStatus.Text = $"{focus} min focus · {shortRest} min rest";
        UpdatePomodoroUi();
    }

    private void ApplyLengths_Click(object sender, RoutedEventArgs e)
    {
        if (!TryReadPomodoroLengths(out var focus, out var shortRest, out var longRest)) return;
        ApplyPomodoroLengths(focus, shortRest, longRest);
        if (PresetBox.SelectedItem is not PomodoroPreset preset ||
            preset.FocusMinutes != focus || preset.ShortRestMinutes != shortRest || preset.LongRestMinutes != longRest)
        {
            _updatingPresetSelection = true;
            PresetBox.SelectedItem = null;
            _updatingPresetSelection = false;
            _state.SelectedPomodoroPresetId = null;
        }
        PresetStatus.Text = "Lengths applied. Save a preset to reuse them.";
        UpdatePomodoroUi();
        Save();
    }

    private void PresetBox_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_updatingPresetSelection || !IsLoaded || PresetBox.SelectedItem is not PomodoroPreset preset) return;
        SetLengthInputs(preset.FocusMinutes, preset.ShortRestMinutes, preset.LongRestMinutes);
        PresetNameBox.Text = preset.Name;
        _state.SelectedPomodoroPresetId = preset.Id;
        ApplyPomodoroLengths(preset.FocusMinutes, preset.ShortRestMinutes, preset.LongRestMinutes);
        PresetStatus.Text = "Preset loaded. A fresh focus round is ready.";
        Save();
    }

    private void RefreshPresetBox(PomodoroPreset selected)
    {
        _updatingPresetSelection = true;
        PresetBox.ItemsSource = null;
        PresetBox.ItemsSource = _state.PomodoroPresets;
        PresetBox.SelectedItem = selected;
        PresetNameBox.Text = selected.Name;
        _updatingPresetSelection = false;
        UpdatePomodoroUi();
    }

    private void SavePreset_Click(object sender, RoutedEventArgs e)
    {
        if (!TryReadPomodoroLengths(out var focus, out var shortRest, out var longRest)) return;
        var name = PresetNameBox.Text.Trim();
        if (name.Length == 0)
        {
            PresetNameValidation.Text = "Give this preset a name.";
            PresetNameBox.Focus();
            return;
        }
        PresetNameValidation.Text = "";
        var preset = _state.PomodoroPresets.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
        if (preset == null)
        {
            preset = new PomodoroPreset { Id = Guid.NewGuid().ToString("N"), Name = name };
            _state.PomodoroPresets.Add(preset);
        }
        preset.Name = name;
        preset.FocusMinutes = focus;
        preset.ShortRestMinutes = shortRest;
        preset.LongRestMinutes = longRest;
        _state.SelectedPomodoroPresetId = preset.Id;
        ApplyPomodoroLengths(focus, shortRest, longRest);
        RefreshPresetBox(preset);
        PresetStatus.Text = $"Saved {name}.";
        Save();
    }

    private void DeletePreset_Click(object sender, RoutedEventArgs e)
    {
        if (PresetBox.SelectedItem is not PomodoroPreset preset || _state.PomodoroPresets.Count <= 1) return;
        _state.PomodoroPresets.Remove(preset);
        var next = _state.PomodoroPresets[0];
        _state.SelectedPomodoroPresetId = next.Id;
        SetLengthInputs(next.FocusMinutes, next.ShortRestMinutes, next.LongRestMinutes);
        ApplyPomodoroLengths(next.FocusMinutes, next.ShortRestMinutes, next.LongRestMinutes);
        RefreshPresetBox(next);
        PresetStatus.Text = "Preset deleted. Another preset is ready.";
        Save();
    }

    private void LoadStartupSetting()
    {
        try
        {
            _settingStartupBox = true;
            var enabled = StartupRegistration.IsEnabled();
            if (enabled && !_state.StartWithWindows)
            {
                // Older libraries kept this choice only in Windows; remember it in the library too.
                _state.StartWithWindows = true;
                Save();
            }
            else if (!enabled && _state.StartWithWindows && StartupRegistration.IsDayframeExecutable)
            {
                // The saved choice wins, e.g. after Dayframe.exe was rebuilt or moved.
                StartupRegistration.SetEnabled(true);
                enabled = true;
            }
            StartWithWindowsBox.IsChecked = enabled;
        }
        catch (Exception ex)
        {
            StartWithWindowsBox.IsEnabled = false;
            StartWithWindowsBox.ToolTip = "Windows startup settings could not be read: " + ex.Message;
        }
        finally { _settingStartupBox = false; }
    }

    private void StartWithWindows_Changed(object sender, RoutedEventArgs e)
    {
        if (_settingStartupBox || !IsLoaded) return;
        try
        {
            StartupRegistration.SetEnabled(StartWithWindowsBox.IsChecked == true);
            _state.StartWithWindows = StartWithWindowsBox.IsChecked == true;
            Save();
        }
        catch (Exception ex)
        {
            LoadStartupSetting();
            MessageBox.Show("Dayframe could not update your Windows startup setting:\n" + ex.Message, "Dayframe", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void Advance(int direction)
    {
        if (_state.Slides.Count == 0) return;
        var order = PlayOrder;
        if (order.Count < 2) return;
        int from = order.IndexOf(_state.Slides[_index]);
        _index = _state.Slides.IndexOf(order[(from + direction + order.Count) % order.Count]);
        DisplayCurrent(true);
        RestartTimer();
    }

    private void AddPhotos_Click(object sender, RoutedEventArgs e) => PickPhotos();

    internal void PickPhotos()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Choose photos or quote images",
            Filter = "Images|*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.tif;*.tiff|All files|*.*",
            Multiselect = true
        };
        if (dialog.ShowDialog(this) == true) AddPhotos(dialog.FileNames);
    }

    public void AddPhotos(IEnumerable<string> paths)
    {
        var failures = new List<string>();
        var previousCount = _state.Slides.Count;
        string? lastId = null;
        foreach (var path in paths)
        {
            try
            {
                if (!File.Exists(path)) throw new FileNotFoundException("File not found");
                var slide = _store.ImportPhoto(path);
                slide.Album = _currentTab == "Library" ? GalleryPage.Album : _state.PlayingAlbum;
                _state.Slides.Add(slide);
                lastId = slide.Id;
            }
            catch (Exception ex) { failures.Add($"{Path.GetFileName(path)}: {ex.Message}"); }
        }
        if (lastId != null && !LibraryChanged(lastId))
        {
            foreach (var added in _state.Slides.Skip(previousCount))
                try { _store.DeletePhotoCopy(added); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            _state.Slides.RemoveRange(previousCount, _state.Slides.Count - previousCount);
        }
        if (lastId != null) GalleryPage.Changed(CurrentSlide);
        if (failures.Count > 0)
            MessageBox.Show("Some images could not be added:\n\n" + string.Join("\n", failures.Take(8)), "Dayframe", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    // Called on the UI thread by the local import server; success means the library was saved.
    public string ImportPhotoFromCommand(string path)
    {
        var slide = _store.ImportPhoto(path);
        slide.Album = _state.PlayingAlbum;
        _state.Slides.Add(slide);
        try { SaveOrThrow(); }
        catch
        {
            _state.Slides.Remove(slide);
            try { _store.DeletePhotoCopy(slide); } catch { }
            throw;
        }
        _index = _state.Slides.Count - 1;
        ApplySettings();
        DisplayCurrent();
        GalleryPage.Changed(slide);
        return slide.Id;
    }

    public void ExportBackup(string zipPath)
    {
        Save();
        _store.ExportBackup(_state, zipPath);
    }

    /// <summary>Adds the backup's slides, timers and presets that are not already present, and applies its settings.</summary>
    public int RestoreBackup(string zipPath)
    {
        var today = DailyClock().Date;
        var restored = _store.ImportBackup(zipPath, today);
        var added = 0;
        if (restored.PhotoAlbums != null)
            _state.PhotoAlbums = (_state.PhotoAlbums ?? []).Union(restored.PhotoAlbums, Gallery.Names).ToList();
        _state.PlayingAlbum = restored.PlayingAlbum;
        foreach (var slide in restored.Slides.Where(slide => _state.Slides.All(s => s.Id != slide.Id)))
        {
            _state.Slides.Add(slide);
            added++;
        }
        foreach (var timer in restored.Timers.Where(timer => _state.Timers.All(t => t.Id != timer.Id)))
        {
            _state.Timers.Add(timer);
            _timers.Add(new TimerRow(timer));
        }
        foreach (var preset in restored.PomodoroPresets.Where(preset => _state.PomodoroPresets.All(p => p.Id != preset.Id)))
            _state.PomodoroPresets.Add(preset);
        foreach (var reminder in restored.Reminders.Where(item => _state.Reminders.All(r => r.Id != item.Id)))
            _state.Reminders.Add(reminder);
        foreach (var preset in restored.AlertPresets.Where(preset => _state.AlertPresets.All(p => p.Kind != preset.Kind)))
            _state.AlertPresets.Add(preset);
        _state.IntervalSeconds = restored.IntervalSeconds;
        _state.AlwaysOnTop = restored.AlwaysOnTop;
        _state.FillPhotos = restored.FillPhotos;
        _state.StartPage = TodayBuilder.NormalizeStartPage(restored.StartPage);
        _state.GlobalQuickAddEnabled = restored.GlobalQuickAddEnabled;
        _state.GlobalQuickAddShortcut = GlobalHotkeyShortcut.Normalize(restored.GlobalQuickAddShortcut);
        _state.CalendarTransparency = restored.CalendarTransparency;
        _state.AccentIndex = restored.AccentIndex;
        _state.Comfortable = restored.Comfortable;
        _state.ReduceMotion = restored.ReduceMotion;
        _state.TaskCalendarMode = restored.TaskCalendarMode;
        _state.TaskHourHeight = TaskCalendarView.ClampHourHeight(restored.TaskHourHeight);
        _state.TaskColorByPriority = restored.TaskColorByPriority;
        _state.CustomTaskColors = _state.CustomTaskColors.Concat(restored.CustomTaskColors)
            .Distinct().Take(TaskPalette.MaxCustom).ToList();
        TaskPlanner.HourHeight = _state.TaskHourHeight;
        TaskPlanner.ColourByPriority = _state.TaskColorByPriority;
        // The backup carries the playlist too; merging it keeps restore additive like everything else.
        foreach (var track in restored.MusicTracks.Where(track => _state.MusicTracks.All(t => t.Id != track.Id)))
            _state.MusicTracks.Add(track);
        _state.MusicShuffle = restored.MusicShuffle;
        _state.MusicRepeat = restored.MusicRepeat;
        _state.MusicVolume = restored.MusicVolume;
        _queue.Repeat = _state.MusicRepeat;
        _queue.SetShuffle(_state.MusicShuffle);
        _queue.SetTracks(_state.MusicTracks.Select(t => t.Id));
        MusicVolume.Value = _state.MusicVolume;
        RefreshMusic();
        foreach (var task in restored.OneTimeTasks.Where(task => _state.OneTimeTasks.All(item => item.Id != task.Id)))
            _state.OneTimeTasks.Add(task);
        SyncPreferences();
        SyncGlobalHotkey();
        _todayFingerprint = "";
        UpdateCalendarGlass();
        _state.FocusMinutes = restored.FocusMinutes;
        _state.ShortRestMinutes = restored.ShortRestMinutes;
        _state.LongRestMinutes = restored.LongRestMinutes;
        _state.SelectedPomodoroPresetId = restored.SelectedPomodoroPresetId;
        _pomodoro.SetDurations(_state.FocusMinutes, _state.ShortRestMinutes, _state.LongRestMinutes);
        _state.PomodoroRuntime = restored.PomodoroRuntime;
        _pomodoro.Restore(_state.PomodoroRuntime);
        PresetBox.ItemsSource = null;
        LoadPomodoroSettings();
        UpdatePomodoroUi();
        if (restored.StartWithWindows && !_state.StartWithWindows)
        {
            _state.StartWithWindows = true;
            LoadStartupSetting();
        }
        var saved = ActivityLog.TryReplace(_state, ActivityLog.Merge(_state, restored), () =>
            HabitTracker.TryChange(_state.DailyTasks, today,
                () => HabitTracker.Merge(_state.DailyTasks, restored.DailyTasks), () => LibraryChanged()));
        if (_currentTab is "Daily" or "Tasks") RefreshDaily();
        if (_currentTab == "Today") RefreshToday(force: true);
        if (!saved) throw new IOException("Daily and activity changes were rolled back. Retry restoring the backup.");
        _reminderWorkspace?.Refresh();
        TickReminders();
        return added;
    }

    private void Library_Click(object sender, RoutedEventArgs e)
    {
        if (_currentTab == "Library") return;
        _galleryReturn = _currentTab == "Settings" ? "Settings" : "Image";
        SelectPage("Library");
    }

    private void Previous_Click(object sender, RoutedEventArgs e) => Advance(-1);
    private void Next_Click(object sender, RoutedEventArgs e) => Advance(1);
    private void Pause_Click(object sender, RoutedEventArgs e)
    {
        _paused = !_paused;
        PauseGlyph.Data = Geometry.Parse(_paused ? "M 1,0 L 9,5 L 1,10 Z" : "M 0,0 L 0,10 M 6,0 L 6,10");
        PauseGlyph.Fill = _paused ? (Brush)FindResource("Gold") : System.Windows.Media.Brushes.Transparent;
        PauseGlyph.Stroke = _paused ? (Brush)FindResource("Gold") : (Brush)FindResource("Cream");
        PauseButton.ToolTip = _paused ? "Resume (Space)" : "Pause (Space)";
        foreach (var item in _photoClocks)
        {
            if (_paused) item.Clock.Controller?.Pause();
            else item.Clock.Controller?.Resume();
        }
        UpdateHeaderPills();
        RestartTimer();
    }
    private void Pin_Click(object sender, RoutedEventArgs e) { _state.AlwaysOnTop = !_state.AlwaysOnTop; SyncPreferences(); ApplySettings(); Save(); }
    private void Minimize_Click(object sender, RoutedEventArgs e) => HideWidget();
    private void Close_Click(object sender, RoutedEventArgs e) => HideWidget();
    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2) Maximize_Click(sender, e);
        else if (WindowState == WindowState.Normal) DragMove();
    }
    private void Resize_DragDelta(object sender, System.Windows.Controls.Primitives.DragDeltaEventArgs e)
    {
        if (WindowState != WindowState.Normal) return;
        Width = Math.Clamp(Width + e.HorizontalChange, MinWidth, MaxWidth);
        Height = Math.Clamp(Height + e.VerticalChange, MinHeight, MaxHeight);
    }
    internal static string? ResolveAltTab(Key key) => key switch
    {
        Key.D1 => "Image",
        Key.D2 => "Focus",
        Key.D3 => "Reminder",
        Key.D4 => "Calendar",
        Key.D5 => "Daily",
        Key.D6 => "Settings",
        Key.D7 => "Tasks",
        Key.D8 => "Music",
        Key.D9 => "Today",
        _ => null
    };

    private void Window_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.System && Keyboard.Modifiers == ModifierKeys.Alt && ResolveAltTab(e.SystemKey) is { } altPage)
        { SelectPage(altPage); e.Handled = true; return; }
        if (ActivityPage.IsVisible)
        {
            if (e.Key == Key.Escape) { ActivityPage.Back(); e.Handled = true; }
            return;
        }
        if (_currentTab == "Library")
        {
            if (e.Key == Key.Escape) { GalleryPage.GoBack(); e.Handled = true; }
            return;
        }
        if (e.Key == Key.Escape && (_currentTab is "Daily" or "Tasks") && DailyForm.IsVisible)
        {
            CloseDailyForm();
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Escape && _currentTab == "Calendar" && CalendarPage.Back()) { e.Handled = true; return; }
        if (e.Key == Key.Escape && _currentTab is "Tasks" or "LocalCalendar")
        { SelectPage("Calendar"); e.Handled = true; return; }
        if (e.Key == Key.Escape && _currentTab == "Settings" && SettingsDetails.IsVisible)
        { SettingsBack_Click(sender, e); e.Handled = true; return; }
        if (e.Key == Key.Escape && _currentTab != "Image") { SetPanelOpen(false); e.Handled = true; return; }
        if (Keyboard.FocusedElement is System.Windows.Controls.TextBox) return;
        if (e.Key == Key.F) { SetPanelOpen(!_panelOpen); e.Handled = true; return; }
        if (e.Key == Key.L) { Library_Click(sender, e); e.Handled = true; return; }
        if (Keyboard.FocusedElement is System.Windows.Controls.Control || _currentTab != "Image") return;
        if (e.Key == Key.Right) { Advance(1); e.Handled = true; }
        if (e.Key == Key.Left) { Advance(-1); e.Handled = true; }
        if (e.Key == Key.Space) { Pause_Click(sender, e); e.Handled = true; }
    }
    private void Window_DragOver(object sender, System.Windows.DragEventArgs e)
    {
        var hasFiles = e.Data.GetDataPresent(DataFormats.FileDrop);
        e.Effects = hasFiles ? DragDropEffects.Copy : DragDropEffects.None;
        DropOverlay.Visibility = hasFiles ? Visibility.Visible : Visibility.Collapsed;
        e.Handled = true;
    }
    private void Window_DragLeave(object sender, System.Windows.DragEventArgs e)
    {
        DropOverlay.Visibility = Visibility.Collapsed;
    }
    private void Window_Drop(object sender, System.Windows.DragEventArgs e)
    {
        DropOverlay.Visibility = Visibility.Collapsed;
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] paths) return;
        var files = new List<string>();
        foreach (var path in paths)
        {
            if (File.Exists(path)) files.Add(path);
            // A dropped folder is how most people hand over an album, and the music page invites it.
            else if (Directory.Exists(path))
            {
                try { files.AddRange(MusicQueue.FindInFolder(path)); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        }
        // Music goes to the playlist wherever it is dropped; everything else is still a photo import.
        var music = files.Where(MusicQueue.IsAudio).ToList();
        var added = music.Count > 0 ? AddMusic(music) : 0;
        var images = files.Except(music).ToList();
        if (images.Count > 0) AddPhotos(images);
        if (added > 0 && _currentTab != "Music") NotifyTimer("Music added", $"{added} track(s) added to your playlist.");
        else if (added == 0 && images.Count == 0 && paths.Length > 0)
            NotifyTimer("Nothing to add", "Dayframe found no new photos or music in what you dropped.");
    }
    private void Window_GeometryChanged(object? sender, EventArgs e)
    {
        if (!IsLoaded || WindowState != WindowState.Normal) return;
        SchedulePreferenceSave();
    }
    private void SchedulePreferenceSave()
    {
        if (!SaveStatus.StartsWith("Save failed")) SetSaveStatus("Saving…");
        _geometryTimer.Stop();
        _geometryTimer.Start();
    }
    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        try { SaveOrThrow(); }
        catch (Exception ex)
        {
            if (MessageBox.Show(this, $"Dayframe could not save. Exit and lose unsaved changes?\n\n{ex.Message}",
                "Dayframe", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
            { e.Cancel = true; return; }
        }
        CalendarPage.Stop();
        _timerAlarm.Dispose();
        DisposeTodayAndQuickAdd();
        _photoVersion++;
        _photoResize.Stop();
        _reminderTick.Stop();
        _noticeTimeout.Stop();
        _topmostGuard.Dispose();
        _geometryTimer.Stop();
        _slideTimer.Stop();
        _focusTick.Stop();
        _reflectionTick.Stop();
        _chromeHide.Stop();
        _musicTick.Stop();
        CancelLyricRequest();
        _whisperRequest?.Cancel();
        _music.Close();
        StopPhotoMotion();
        if (_tray != null) { _tray.Visible = false; _tray.Dispose(); }
        _trayMenu?.Dispose();
        _trayIcon?.Dispose();
    }

    private bool Save() => SaveCore(showDialog: true);
    private bool SaveQuiet() => SaveCore(showDialog: false);

    private bool SaveCore(bool showDialog)
    {
        try { SaveOrThrow(); return true; }
        catch (Exception ex)
        {
            if (showDialog && !_shownSaveError)
            {
                _shownSaveError = true;
                // Let the calling editor roll back first, before opening a nested message loop.
                Dispatcher.BeginInvoke(() =>
                {
                    if (IsLoaded && _shownSaveError)
                        MessageBox.Show($"Dayframe could not save changes. Check the library and try again.\n{ex.Message}", "Dayframe", MessageBoxButton.OK, MessageBoxImage.Error);
                });
            }
            return false;
        }
    }

    private void SaveOrThrow()
    {
        SyncFocusTick();
        foreach (var timer in _timers) timer.Definition.Runtime = timer.Clock.Capture();
        _state.PomodoroRuntime = _pomodoro.Capture();
        if (IsLoaded && WindowState == WindowState.Normal)
        {
            _state.Left = Left; _state.Top = Top;
            // The library stores image-content width, excluding the 72 DIP navigation rail.
            _state.Width = Width - 72;
            _state.Height = Height;
        }
        try { _store.Save(_state); }
        catch { SetSaveStatus("Save failed · retry in tray"); throw; }
        _geometryTimer.Stop();
        _shownSaveError = false;
        _pendingNotificationSave = false;
        SetSaveStatus("✓ Saved " + DateTime.Now.ToString("HH:mm:ss"));
    }
}
