using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls.Primitives;
using Button = System.Windows.Controls.Button;
using UserControl = System.Windows.Controls.UserControl;
using Point = System.Windows.Point;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using MenuItem = System.Windows.Controls.MenuItem;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using FontFamily = System.Windows.Media.FontFamily;
using HorizontalAlignment = System.Windows.HorizontalAlignment;

namespace Dayframe;

public partial class LibraryView : UserControl
{
    private MainWindow _main = null!;
    private AppState _state = null!;
    private LibraryStore _store = null!;
    private string? _album;
    private Slide? _editing;
    private bool _newQuote;
    private Slide? Selected => (Tiles.SelectedItem as FrameworkElement)?.Tag as Slide;
    private readonly System.Threading.SemaphoreSlim _decoder = new(2);
    private readonly Dictionary<string, BitmapSource> _cache = new();
    private int _revision;
    internal string? Album => _album;

    public LibraryView()
    {
        InitializeComponent();
        Duration.ItemsSource = new[] { "Default", "5 sec", "10 sec", "15 sec", "30 sec", "1 min", "2 min", "5 min", "10 min", "30 min", "1 hour" };
    }

    internal void Open(MainWindow main, AppState state, LibraryStore store, Slide? current)
    {
        _main = main; _state = state; _store = store;
        _album = state.PlayingAlbum;
        Browse(current);
    }

    private void VisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (IsVisible) return;
        CancelDrag();
        if (Visibility != Visibility.Collapsed) return; // Preserve the active editor when hiding to tray.
        _revision++;
        Preview.Source = null;
        _cache.Clear();
        Tiles.Items.Clear();
        _editing = null;
    }

    internal void Changed(Slide? item = null)
    {
        if (Visibility == Visibility.Visible && Browser.Visibility == Visibility.Visible) Browse(item ?? Selected);
    }

    private void Browse(Slide? select = null)
    {
        _editing = null;
        Commit.IsEnabled = true;
        Preview.Source = null;
        _newQuote = false;
        Title.Text = "Library";
        Add.Visibility = Browser.Visibility = Visibility.Visible;
        AlbumForm.Visibility = Commit.Visibility = Editor.Visibility = Visibility.Collapsed;
        var revision = ++_revision;
        BuildAlbums();
        Tiles.Items.Clear();
        var slides = Gallery.Items(_state, _album);
        foreach (var slide in slides)
        {
            var tile = new Border { Tag = slide, CornerRadius = new CornerRadius(9), Background = (Brush)FindResource("IrisCard") };
            if (slide.Kind == SlideKind.Quote)
            {
                tile.Background = new LinearGradientBrush(Color.FromRgb(35, 48, 93), Color.FromRgb(117, 88, 150), 83);
                tile.Child = new TextBlock { Text = slide.Text, Foreground = Brushes.White, FontFamily = new FontFamily("Georgia"),
                    FontSize = slide.Text.Length <= 40 ? 15 : 13, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
                    VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxHeight = 78, Margin = new Thickness(6) };
            }
            else
            {
                tile.Loaded += (_, _) => LoadThumbnail(tile, slide, revision);
            }
            System.Windows.Automation.AutomationProperties.SetName(tile, slide.Kind == SlideKind.Photo ? $"Photo {Tiles.Items.Count + 1}" : slide.Text);
            Tiles.Items.Add(tile);
            if (slide == select) Tiles.SelectedItem = tile;
        }
        if (Tiles.SelectedIndex < 0 && slides.Count > 0) Tiles.SelectedIndex = 0;
        if (Tiles.SelectedItem != null) Tiles.ScrollIntoView(Tiles.SelectedItem);
        Empty.Visibility = slides.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Hint.Text = slides.Count < 2 ? "" : "⠿  Drag to reorder";
        Count.Text = slides.Count == 1 ? "1 item" : $"{slides.Count} items";
        UpdateButtons();
    }

    private async void LoadThumbnail(Border tile, Slide slide, int revision)
    {
        if (revision != _revision) return;
        var path = _store.GetPhotoPath(slide);
        if (!_cache.TryGetValue(path, out var image))
        {
            await _decoder.WaitAsync();
            try
            {
                if (_revision != revision) return;
                image = await System.Threading.Tasks.Task.Run(() => MainWindow.DecodePhoto(path, 240, 240, false));
                if (_revision != revision) return;
                if (_cache.Count >= 96) _cache.Remove(_cache.Keys.First());
                _cache[path] = image;
            }
            catch (Exception)
            {
                tile.Child = new TextBlock { Text = "Unavailable", VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Center };
                return;
            }
            finally { _decoder.Release(); }
        }
        var brush = new ImageBrush(image) { Stretch = Stretch.UniformToFill };
        if (slide.Crop is { } crop)
        {
            brush.ViewboxUnits = BrushMappingMode.Absolute;
            brush.Viewbox = crop.View(image.Width, image.Height, _main.FrameRatio);
        }
        tile.Background = brush;
    }

    private void BuildAlbums()
    {
        Albums.Children.Clear(); Albums.ColumnDefinitions.Clear();
        var names = Gallery.Albums(_state).ToList();
        var extra = names.Count > Gallery.Presets.Length;
        var visible = new List<string?> { null, "Family", "Motivation", "Memories" };
        if (extra && !visible.Contains(_album, Gallery.Names)) visible[3] = _album;
        foreach (var album in visible)
        {
            var text = album ?? "All";
            var button = new Button
            {
                Content = new TextBlock { Text = text, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 74 },
                ToolTip = text, Padding = new Thickness(2, 0, 2, 0),
                Style = (Style)FindResource("Action"), Height = 27, FontSize = extra ? 11.5 : 12.5,
                Background = Gallery.Names.Equals(_album, album) ? (Brush)FindResource("IrisSelection") : Brushes.Transparent,
                BorderThickness = new Thickness(0)
            };
            button.Click += (_, _) => ChooseAlbum(album);
            AddTab(button, album is null ? .55 : album == "Family" ? .82 : 1.1);
        }
        if (extra)
        {
            var more = new Button { Style = (Style)FindResource("Action"), Content = "⌄", Padding = new Thickness(0), Height = 27, ToolTip = "All albums" };
            more.Click += (_, _) =>
            {
                var menu = new ContextMenu();
                foreach (var name in names) Option(menu, name, () => ChooseAlbum(name));
                ShowMenu(more, menu);
            };
            AddTab(more, .34);
        }
    }

    private void AddTab(Button button, double width)
    {
        Grid.SetColumn(button, Albums.ColumnDefinitions.Count);
        Albums.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(width, GridUnitType.Star) });
        Albums.Children.Add(button);
    }

    private void ChooseAlbum(string? album) { _album = album; Browse(); }

    private void UpdateButtons()
    {
        Edit.IsEnabled = Move.IsEnabled = Selected != null;
        EditText.Text = Selected?.Kind == SlideKind.Quote ? "Edit quote" : "Edit photo";
    }

    private void SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateButtons();
    private static void Option(ContextMenu menu, string label, Action click, bool enabled = true)
    {
        var entry = new MenuItem { Header = label, IsEnabled = enabled };
        entry.Click += (_, _) => click();
        menu.Items.Add(entry);
    }

    private static void ShowMenu(object sender, ContextMenu menu)
    {
        menu.PlacementTarget = (UIElement)sender;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    private void AddMenu(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu();
        Option(menu, "Photos…", () => ImportClick(sender, e));
        Option(menu, "Text quote", () => EditSlide(new Slide { Kind = SlideKind.Quote, Album = _album }, true));
        Option(menu, "New album", CreateAlbum);
        ShowMenu(sender, menu);
    }

    private void ImportClick(object sender, RoutedEventArgs e) => _main.PickPhotos();

    private void MoveMenu(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } slide) return;
        var menu = new ContextMenu();
        foreach (var name in Gallery.Albums(_state))
            Option(menu, name, () => Assign(slide, name), !Gallery.Names.Equals(name, slide.Album));
        Option(menu, "No album", () => Assign(slide, null), slide.Album != null);
        Option(menu, "New album…", () => CreateAlbumFor(slide));
        ShowMenu(sender, menu);
    }

    private void Assign(Slide slide, string? album)
    {
        string? old = slide.Album;
        slide.Album = album;
        if (!_main.LibraryChanged(slide.Id)) slide.Album = old;
        Browse(slide);
    }

    private Slide? _moveOnCreate;
    private void CreateAlbum() => CreateAlbumFor(null);
    private void CreateAlbumFor(Slide? target)
    {
        _moveOnCreate = target;
        Title.Text = "New album";
        AlbumName.Text = AlbumError.Text = "";
        AlbumForm.Visibility = Commit.Visibility = Visibility.Visible;
        Browser.Visibility = Add.Visibility = Visibility.Collapsed;
        AlbumName.Focus();
    }

    private void SaveAlbum()
    {
        var name = AlbumName.Text.Trim();
        if (!Gallery.Valid(name) || Gallery.Albums(_state).Contains(name, Gallery.Names))
        {
            AlbumError.Text = "Choose a unique album name.";
            AlbumName.Focus();
            return;
        }
        var old = _state.PhotoAlbums;
        var previous = _moveOnCreate?.Album;
        _state.PhotoAlbums = [.. (old ?? []), name];
        if (_moveOnCreate != null) _moveOnCreate.Album = name;
        if (!_main.LibraryChanged(_moveOnCreate?.Id))
        {
            _state.PhotoAlbums = old;
            if (_moveOnCreate != null) _moveOnCreate.Album = previous;
            return;
        }
        _album = name;
        Browse(_moveOnCreate);
    }

    private void MoreMenu(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu();
        if (Selected is { } slide)
        {
            Option(menu, _album == null ? "Play all" : "Play this album", () => _main.PlayAlbum(_album, slide));
            Option(menu, "Move earlier", () => Reorder(slide, Tiles.SelectedIndex - 1), Tiles.SelectedIndex > 0);
            Option(menu, "Move later", () => Reorder(slide, Tiles.SelectedIndex + 2), Tiles.SelectedIndex < Tiles.Items.Count - 1);
            Option(menu, "Remove from library…", () => RemoveSlide(slide));
        }
        Option(menu, "New album…", CreateAlbum);
        if (_album != null && !Gallery.Presets.Contains(_album, Gallery.Names))
            Option(menu, "Delete album…", DeleteAlbum);
        ShowMenu(sender, menu);
    }

    private void DeleteAlbum()
    {
        if (_album == null || MessageBox.Show(_main, "Delete this album? Its slides will remain in All.", "Dayframe",
            MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        var original = _state.PhotoAlbums;
        var slides = Gallery.Items(_state, _album);
        _state.PhotoAlbums = original?.Where(n => !Gallery.Names.Equals(n, _album)).ToList();
        foreach (var s in slides) s.Album = null;
        if (!_main.LibraryChanged())
        {
            _state.PhotoAlbums = original;
            foreach (var s in slides) s.Album = _album;
            return;
        }
        ChooseAlbum(null);
    }

    private void RemoveSlide(Slide slide)
    {
        if (MessageBox.Show(_main, "Remove this slide from Dayframe? Your original file will stay where it is.", "Remove slide",
            MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        int i = _state.Slides.IndexOf(slide);
        if (i < 0) return;
        _state.Slides.RemoveAt(i);
        if (!_main.LibraryChanged()) { _state.Slides.Insert(i, slide); return; }
        try { _store.DeletePhotoCopy(slide); }
        catch (Exception ex) { MessageBox.Show(_main, ex.Message, "Could not remove the library copy"); }
        Browse();
    }

    private void Reorder(Slide slide, int insertion)
    {
        var before = _state.Slides.ToList();
        if (!Gallery.Reorder(_state.Slides, _album, slide, insertion)) return;
        if (!_main.LibraryChanged(slide.Id)) _state.Slides = before;
        Browse(slide);
    }

    private void BackClick(object sender, RoutedEventArgs e) => GoBack();
    internal void GoBack()
    {
        if (!Browser.IsVisible) Browse(Selected);
        else _main.LeaveLibrary();
    }

    private void GalleryKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            if (_dragging) CancelDrag();
            else if (_panStart != null) CancelPan();
            else if (!Duration.IsDropDownOpen && !Transition.IsDropDownOpen) GoBack();
            else return;
            e.Handled = true;
        }
        else if (AlbumForm.IsVisible && e.Key == Key.Enter) { SaveAlbum(); e.Handled = true; }
        else if (Browser.IsVisible && Tiles.IsKeyboardFocusWithin && Selected is { } slide)
        {
            if (e.Key == Key.Enter) EditSlide(slide);
            else if (e.Key == Key.Delete) RemoveSlide(slide);
            else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.Left) Reorder(slide, Tiles.SelectedIndex - 1);
            else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.Right) Reorder(slide, Tiles.SelectedIndex + 2);
            else return;
            e.Handled = true;
        }
        else if (Stage.IsVisible && !Duration.IsKeyboardFocusWithin && !Transition.IsKeyboardFocusWithin && !Zoom.IsKeyboardFocusWithin)
        {
            int dx = e.Key == Key.Left ? -1 : e.Key == Key.Right ? 1 : 0;
            int dy = e.Key == Key.Up ? -1 : e.Key == Key.Down ? 1 : 0;
            if (dx == 0 && dy == 0) return;
            Shift(_crop, dx * 3, dy * 3);
            e.Handled = true;
        }
    }

    internal static void Backup(Window owner, MainWindow main, TextBlock status)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Back up Dayframe",
            Filter = "Dayframe backup|*.zip",
            FileName = $"Dayframe backup {DateTime.Now:yyyy-MM-dd}.zip"
        };
        if (dialog.ShowDialog(owner) != true) return;
        try
        {
            main.ExportBackup(dialog.FileName);
            status.Text = $"Backed up to {System.IO.Path.GetFileName(dialog.FileName)}.";
        }
        catch (Exception ex) { MessageBox.Show(owner, "The backup could not be saved:\n" + ex.Message, "Dayframe", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    internal static void Restore(Window owner, MainWindow main, TextBlock status, Action? refresh = null)
    {
        var dialog = new OpenFileDialog { Title = "Restore a Dayframe backup", Filter = "Dayframe backup|*.zip" };
        if (dialog.ShowDialog(owner) != true) return;
        if (MessageBox.Show(owner, "Add the photos, quotes, timers, presets, reminders and tasks from this backup and apply its settings?\n\nNothing already in your library will be removed.", "Restore backup", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        try
        {
            var added = main.RestoreBackup(dialog.FileName);
            refresh?.Invoke();
            status.Text = added == 0 ? "Settings restored. Every slide was already in your library." : $"Restored {added} {(added == 1 ? "slide" : "slides")} and settings.";
        }
        catch (Exception ex) { MessageBox.Show(owner, "The backup could not be restored:\n" + ex.Message, "Dayframe", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

}
