using System;
using System.Collections.Generic;
using System.Windows.Media;
// WindowsForms is referenced for the folder and colour dialogs, so Color alone is ambiguous here.
using Color = System.Windows.Media.Color;
using ColorConverter = System.Windows.Media.ColorConverter;

namespace Dayframe;

/// <summary>A chip's two colours: the pale fill the task sits on and the saturated accent its edge
/// is drawn in. <see cref="Hex"/> is what gets stored on the task, so a preset keeps its hand-tuned
/// pair while a colour the user mixed keeps the value they actually picked.</summary>
public sealed class TaskColor
{
    public TaskColor(string name, string hex, string fill, string edge)
    {
        Name = name; Hex = hex;
        Fill = TaskPalette.Paint(fill); Edge = TaskPalette.Paint(edge);
        FillHex = fill; EdgeHex = edge;
    }

    public string Name { get; }
    /// <summary>The value stored on a task, which is what <see cref="TaskPalette.Resolve"/> looks up.</summary>
    public string Hex { get; }
    public string FillHex { get; }
    public string EdgeHex { get; }
    public Brush Fill { get; }
    public Brush Edge { get; }
}

/// <summary>Every colour a task can be given: ten presets, plus whatever the user has mixed. Pure
/// and UI-free so the smoke harness can check the whole mapping without drawing a calendar.</summary>
public static class TaskPalette
{
    /// <summary>How many colours of their own the user may keep alongside the presets.</summary>
    public const int MaxCustom = 10;

    private static readonly TaskColor[] _presets =
    [
        new("Blue",     "#D3E3FD", "#D3E3FD", "#1967D2"),
        new("Green",    "#C4EED0", "#C4EED0", "#137333"),
        new("Purple",   "#E9DDFB", "#E9DDFB", "#8430CE"),
        new("Amber",    "#FCE1C4", "#FCE1C4", "#B06000"),
        new("Red",      "#FAD2CF", "#FAD2CF", "#C5221F"),
        new("Teal",     "#CBF0F8", "#CBF0F8", "#007B83"),
        new("Pink",     "#FDCFE8", "#FDCFE8", "#A8158A"),
        new("Lime",     "#E6F4C4", "#E6F4C4", "#5B7F00"),
        new("Indigo",   "#D7D8F8", "#D7D8F8", "#3F51B5"),
        new("Graphite", "#DCE1E6", "#DCE1E6", "#5F6368"),
    ];

    /// <summary>The ten colours offered first, in the order they are shown.</summary>
    public static IReadOnlyList<TaskColor> Presets => _presets;

    // Derived pairs are cached because Resolve runs once per chip per frame of a drag. Only ever
    // touched from the UI thread, like the rest of the drawing code.
    private static readonly Dictionary<string, TaskColor> _mixed = [];

    internal static Brush Paint(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }

    /// <summary>The stored form of <paramref name="hex"/> — <c>#RRGGBB</c> in upper case — or null
    /// when it is not a colour. Everything that reaches here may have been hand-edited into
    /// library.json, so anything unrecognised is dropped rather than guessed at.</summary>
    public static string? Clean(string? hex)
    {
        var text = (hex ?? "").Trim();
        if (text.StartsWith('#')) text = text[1..];
        if (text.Length != 6) return null;
        foreach (var digit in text) if (!Uri.IsHexDigit(digit)) return null;
        return "#" + text.ToUpperInvariant();
    }

    /// <summary>The pair to paint a task in, or null when it has no colour of its own and the chip
    /// should fall back to priority or to the task's identity colour.</summary>
    public static TaskColor? Resolve(string? hex)
    {
        if (Clean(hex) is not { } key) return null;
        foreach (var preset in _presets) if (preset.Hex == key) return preset;
        if (_mixed.TryGetValue(key, out var known)) return known;
        return _mixed[key] = Mix(key);
    }

    // Keep the selected RGB colour in the accent. Mix a little of it into white for a legible
    // label surface, and darken very light accents just enough to separate them from the fill.
    private static TaskColor Mix(string hex)
    {
        var rgb = (Color)ColorConverter.ConvertFromString(hex);
        static byte Tint(byte channel) => (byte)Math.Round(255 * .77 + channel * .23);
        double brightness = .2126 * rgb.R + .7152 * rgb.G + .0722 * rgb.B;
        double shade = brightness > 150 ? 150 / brightness : 1;
        byte Edge(byte channel) => (byte)Math.Round(channel * shade);
        return new TaskColor(hex, hex,
            $"#{Tint(rgb.R):X2}{Tint(rgb.G):X2}{Tint(rgb.B):X2}",
            $"#{Edge(rgb.R):X2}{Edge(rgb.G):X2}{Edge(rgb.B):X2}");
    }
}
