using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        if (args.Length != 1) throw new ArgumentException("Pass the output icon path.");
        var output = Path.GetFullPath(args[0]);
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        var sizes = new[] { 16, 24, 32, 48, 64, 128, 256 };
        var pngs = sizes.Select(RenderPng).ToArray();
        using var file = File.Create(output);
        using var writer = new BinaryWriter(file);
        writer.Write((ushort)0);
        writer.Write((ushort)1);
        writer.Write((ushort)sizes.Length);
        var offset = 6 + sizes.Length * 16;
        for (var i = 0; i < sizes.Length; i++)
        {
            writer.Write((byte)(sizes[i] == 256 ? 0 : sizes[i]));
            writer.Write((byte)(sizes[i] == 256 ? 0 : sizes[i]));
            writer.Write((byte)0);
            writer.Write((byte)0);
            writer.Write((ushort)1);
            writer.Write((ushort)32);
            writer.Write(pngs[i].Length);
            writer.Write(offset);
            offset += pngs[i].Length;
        }
        foreach (var png in pngs) writer.Write(png);
        File.WriteAllBytes(Path.ChangeExtension(output, ".preview.png"), pngs[^1]);
        Console.WriteLine($"Created {output} with {sizes.Length} icon sizes.");
    }

    private static byte[] RenderPng(int size)
    {
        var scale = size / 256.0;
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            var dark = new SolidColorBrush(Color.FromRgb(23, 42, 38));
            var cream = new SolidColorBrush(Color.FromRgb(250, 242, 228));
            var gold = new SolidColorBrush(Color.FromRgb(225, 171, 102));
            dc.PushTransform(new ScaleTransform(scale, scale));
            dc.DrawRoundedRectangle(dark, null, new Rect(2, 2, 252, 252), 53, 53);
            dc.DrawRoundedRectangle(null, new Pen(cream, 14) { LineJoin = PenLineJoin.Round }, new Rect(47, 50, 162, 156), 14, 14);
            dc.DrawEllipse(gold, null, new Point(159, 105), 25, 25);
            var landscape = new StreamGeometry();
            using (var context = landscape.Open())
            {
                context.BeginFigure(new Point(61, 179), true, true);
                context.LineTo(new Point(103, 122), true, false);
                context.LineTo(new Point(133, 156), true, false);
                context.LineTo(new Point(151, 138), true, false);
                context.LineTo(new Point(195, 185), true, false);
                context.LineTo(new Point(61, 185), true, false);
            }
            landscape.Freeze();
            dc.DrawGeometry(cream, null, landscape);
            dc.Pop();
        }
        var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }
}
