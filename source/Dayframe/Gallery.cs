using System.Windows;

namespace Dayframe;

// Store the focal point in image coordinates. Recompute the viewport on resize
// so the source copy and the original photo are never resampled on disk.
public sealed record PhotoCrop(double X = .5, double Y = .5, double Zoom = 1)
{
    public PhotoCrop Clamp() => new(Math.Clamp(X, 0, 1), Math.Clamp(Y, 0, 1), Math.Clamp(Zoom, 1, 4));

    public Rect View(double width, double height, double ratio)
    {
        var crop = Clamp();
        var w = Math.Min(width, height * ratio) / crop.Zoom;
        var h = Math.Min(height, width / ratio) / crop.Zoom;
        return new Rect(Math.Clamp(width * crop.X - w / 2, 0, Math.Max(0, width - w)),
                        Math.Clamp(height * crop.Y - h / 2, 0, Math.Max(0, height - h)), w, h);
    }

    public Int32Rect Pixels(int width, int height, double ratio)
    {
        var viewport = View(width, height, ratio);
        int w = Math.Clamp((int)Math.Round(viewport.Width), 1, width);
        int h = Math.Clamp((int)Math.Round(viewport.Height), 1, height);
        return new Int32Rect(Math.Clamp((int)Math.Round(viewport.X), 0, width - w),
            Math.Clamp((int)Math.Round(viewport.Y), 0, height - h), w, h);
    }
}

public static class Gallery
{
    public static readonly string[] Presets = ["Family", "Motivation", "Memories"];
    public static readonly StringComparer Names = StringComparer.OrdinalIgnoreCase;
    public static bool Valid(string? name) => !string.IsNullOrWhiteSpace(name) && name.Trim().Length <= 32
        && !Names.Equals(name.Trim(), "All") && !Names.Equals(name.Trim(), "No album");

    public static IEnumerable<string> Albums(AppState state) => Presets.Concat(state.PhotoAlbums ?? [])
        .Concat(state.Slides.Select(s => s.Album).OfType<string>()).Where(Valid).Distinct(Names);

    public static void Normalize(AppState state)
    {
        if (state.PhotoAlbums != null)
        {
            state.PhotoAlbums = state.PhotoAlbums.Where(Valid).Select(n => n.Trim()).Except(Presets, Names).ToList();
            if (state.PhotoAlbums.Count == 0) state.PhotoAlbums = null;
        }
        foreach (var slide in state.Slides)
        {
            slide.Album = Valid(slide.Album) ? slide.Album!.Trim() : null;
            slide.Crop = slide.Crop?.Clamp();
            if (slide.Seconds is < 1 or > 86400) slide.Seconds = null;
        }
        if (!state.Slides.Any(s => Names.Equals(s.Album, state.PlayingAlbum))) state.PlayingAlbum = null;
    }

    public static List<Slide> Items(AppState state, string? album) =>
        album == null ? state.Slides : state.Slides.Where(s => Names.Equals(s.Album, album)).ToList();

    // Only rotate the slots belonging to this album. Unrelated items stay in place.
    public static bool Reorder(List<Slide> slides, string? album, Slide source, int insertion)
    {
        var slots = Enumerable.Range(0, slides.Count).Where(i => album == null || Names.Equals(slides[i].Album, album)).ToArray();
        int from = Array.FindIndex(slots, i => slides[i] == source);
        if (from < 0 || insertion < 0 || insertion > slots.Length) return false;
        int to = insertion > from ? insertion - 1 : insertion;
        if (to == from) return false;
        int step = Math.Sign(to - from);
        for (int i = from; i != to; i += step) slides[slots[i]] = slides[slots[i + step]];
        slides[slots[to]] = source;
        return true;
    }
}
