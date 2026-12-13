using Dayframe;
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

internal static partial class VisualReview
{
    private static async Task CheckGallery(MainWindow window, AppState live, LibraryStore store, string output, string background)
    {
        static void Check(bool ok, string message)
        {
            if (!ok) throw new Exception("Gallery: " + message);
        }
        static void Call(object host, string name, params object?[] args) =>
            host.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(host, args);
        window.Width = 420; window.Height = 440;
        window.SelectPage("Image");
        live.Slides.Clear();
        var inputs = Environment.GetEnvironmentVariable("DAYFRAME_SAMPLE_PHOTOS")?.Split('|') ?? [];
        Slide Photo(int i) => store.ImportPhoto(i < inputs.Length ? inputs[i] : background);
        var first = Photo(0);
        var quote = new Slide { Kind = SlideKind.Quote, Text = "Keep going." };
        var third = Photo(1);
        live.Slides.AddRange([first, quote, third, Photo(2), new Slide { Kind = SlideKind.Quote, Text = "One day at a time." }, Photo(3)]);
        first.Album = third.Album = "Family";
        first.Crop = new PhotoCrop();
        first.Seconds = 15;
        window.LibraryChanged(first.Id);
        Call(window, "Library_Click", window, new RoutedEventArgs());
        var page = (LibraryView)window.FindName("GalleryPage");
        T Find<T>(string name) => (T)page.FindName(name);
        void Click(string name) => Find<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Task.Delay(500);
        await Shot(window, output, "12-library");
        var tiles = Find<ListBox>("Tiles");
        Check(page.IsVisible && tiles.Items.Count == 6 && window.Width == 420 && window.Height == 440, "size or count");
        var last = (FrameworkElement)tiles.ItemContainerGenerator.ContainerFromIndex(5);
        Check(last.TranslatePoint(new Point(0, last.ActualHeight), tiles).Y <= tiles.ActualHeight + 1, "six tiles must fit");
        Call(page, "Locate", new Point(190, 40));
        Check(Find<Border>("Insertion").IsVisible && Field<int>(page, "_insertion") == 2, "insertion cue");
        await Shot(window, output, "phase5-insertion");
        Call(page, "CancelDrag");
        window.Hide(); window.Show();
        Check(tiles.Items.Count == 6, "tray round-trip cleared tiles");
        var bytes = File.ReadAllBytes(store.GetPhotoPath(first));
        Click("Edit");
        for (int i = 0; i < 80 && !Find<Button>("Commit").IsEnabled; i++) await Task.Delay(50);
        Check(Find<Button>("Commit").IsEnabled, "photo decode");
        await Shot(window, output, "phase5-edit");
        var rect = Find<Grid>("Viewport");
        Check(Math.Abs(rect.Width / rect.Height - 348d / 440) < .001, "incorrect crop aspect");
        Call(page, "StartPan", new Point(15, 50));
        Check(Find<Grid>("Thirds").IsVisible, "drag guide");
        await Shot(window, output, "phase5-grid");
        Call(page, "CancelPan");
        Check(!Find<Grid>("Thirds").IsVisible, "drag guide stayed on");
        Find<Slider>("Zoom").Value = 1.5;
        Call(page, "Shift", new PhotoCrop(.5, .5, 1.5), 17d, -9d);
        Find<ComboBox>("Duration").SelectedIndex = 2;
        Find<ComboBox>("Transition").SelectedIndex = 1;
        Click("Commit");
        Check(first.Crop?.Zoom == 1.5 && first.Crop.X < .5 && first.Cut && first.Seconds == 10, "crop, cut or duration");
        Check(bytes.SequenceEqual(File.ReadAllBytes(store.GetPhotoPath(first))), "crop rewrote the original file");
        Click("Edit");
        Find<Slider>("Zoom").Value = 2;
        Click("Back");
        Check(first.Crop?.Zoom == 1.5 && Find<Button>("Commit").IsEnabled, "cancel changed crop or locked save");
        Call(page, "ChooseAlbum", "Family");
        Call(page, "Reorder", first, 2);
        var reopened = store.Load();
        Check(reopened.Slides[0].Id == third.Id && reopened.Slides[1].Id == quote.Id && reopened.Slides[2].Id == first.Id, "filtered order");
        Check(reopened.Slides[2].Crop == first.Crop && reopened.Slides[2].Seconds == 10 && reopened.Slides[2].Cut, "reopened edits");
        Call(page, "CreateAlbumFor", third);
        Find<TextBox>("AlbumName").Text = "family";
        Click("Commit");
        Check(Find<TextBlock>("AlbumError").Text.Length > 0, "duplicate album");
        Find<TextBox>("AlbumName").Text = "Kỳ nghỉ";
        Click("Commit");
        Check(store.Load().PhotoAlbums!.Contains("Kỳ nghỉ") && third.Album == "Kỳ nghỉ", "custom album");
        await Shot(window, output, "phase5-album");
        Call(page, "Assign", third, "Family");
        Call(page, "ChooseAlbum", "Family");
        Call(window, "PlayAlbum", "Family", first);
        await Task.Delay(500);
        Check(store.Load().PlayingAlbum == "Family" && Field<System.Windows.Threading.DispatcherTimer>(window, "_slideTimer").Interval.TotalSeconds == 10, "playback interval");
        var image = (Image)window.FindName("PhotoImage");
        Check(image.Source is CroppedBitmap, "slideshow did not apply framing");
        Call(window, "Advance", 1);
        var fade = (Image)window.FindName("FadingSlide");
        if (SystemParameters.ClientAreaAnimation && !live.ReduceMotion) Check(fade.Source != null, "missing crossfade");
        await Task.Delay(750);
        Check(fade.Source == null && live.Slides[Field<int>(window, "_index")] == third, "fade cleanup or album rotation");
        Call(window, "Advance", 1);
        Check(fade.Source == null, "cut animated");
        var zip = Path.Combine(store.Root, "gallery.zip");
        window.ExportBackup(zip);
        var imported = store.ImportBackup(zip);
        Check(imported.Slides[2].Crop == first.Crop && imported.PhotoAlbums!.Contains("Kỳ nghỉ"), "backup");
        window.SelectPage("Library");
        Call(page, "ChooseAlbum", new object?[] { null });
        tiles.SelectedIndex = 1;
        Click("Edit");
        Find<TextBox>("Words").Text = "A new day.";
        Click("Commit");
        Check(store.Load().Slides[1].Text == "A new day.", "quote");
        foreach (var aspect in new[] { .5, .79, 1.2, 2.0 })
        foreach (var zoom in new[] { 1, 1.5, 4 })
        {
            var crop = new PhotoCrop(0, 1, zoom).Pixels(1920, 1080, aspect);
            Check(crop.X == 0 && crop.Y + crop.Height == 1080 && Math.Abs(crop.Width / (double)crop.Height - aspect) < .01, "edge clamping");
        }
        Console.WriteLine("Gallery passed: six tiles at 420x440, crop, cancellation, persistence, albums, order, duration, cut, crossfade, backup and quotes.");
    }
}
