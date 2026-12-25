using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace StageLab;

/// <summary>Draws the app icon: a bright stage between two halves of a curtain. Small sizes have their own, simpler drawing.</summary>
internal static class IconMaker
{
    public static int Run(Options o)
    {
        string path = o.Get("out", "ShareShield.ico");
        int[] sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256];
        if (path.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
        {
            File.WriteAllBytes(path, Png(o.Get("size", 256)));
            return 0;
        }
        var images = sizes.Select(Png).ToArray();
        using var writer = new BinaryWriter(File.Create(path));
        writer.Write((short)0);
        writer.Write((short)1);
        writer.Write((short)sizes.Length);
        int offset = 6 + 16 * sizes.Length;
        for (int i = 0; i < sizes.Length; i++)
        {
            writer.Write((byte)(sizes[i] % 256));
            writer.Write((byte)(sizes[i] % 256));
            writer.Write((short)0);
            writer.Write((short)1);
            writer.Write((short)32);
            writer.Write(images[i].Length);
            writer.Write(offset);
            offset += images[i].Length;
        }
        foreach (var image in images) writer.Write(image);
        return 0;
    }

    private static byte[] Png(int size)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen()) Draw(dc, size);
        var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    private static void Draw(DrawingContext dc, int size)
    {
        double s = size;
        Brush night = Solid(0x0F2529), stage = Solid(0xF4FAFA), cloth = Solid(0xCB3F33), fold = Solid(0xA92F25);
        double radius = s * 0.22;
        dc.DrawRoundedRectangle(night, null, new Rect(0, 0, s, s), radius, radius);

        if (size <= 24)
        {
            // Whole pixels only: a white stage and two red bars.
            double u = Math.Round(s / 16), bar = 3 * u, gap = 2 * u, top = 3 * u;
            dc.DrawRectangle(cloth, null, new Rect(gap, top, bar, s - 2 * top));
            dc.DrawRectangle(cloth, null, new Rect(s - gap - bar, top, bar, s - 2 * top));
            dc.DrawRectangle(stage, null, new Rect(gap + bar + u, top + u, s - 2 * (gap + bar + u), s - 2 * top - 3 * u));
            return;
        }

        var inner = new Rect(s * 0.15, s * 0.19, s * 0.70, s * 0.62);
        dc.DrawRoundedRectangle(stage, null, new Rect(inner.X + s * 0.04, inner.Y + s * 0.03, inner.Width - s * 0.08, inner.Height - s * 0.12), s * 0.03, s * 0.03);
        for (int side = 0; side < 2; side++)
        {
            if (side == 1) dc.PushTransform(new ScaleTransform(-1, 1, s / 2, 0));
            // The cloth hangs straight outside and is gathered towards the wall.
            var shape = new StreamGeometry();
            using (var g = shape.Open())
            {
                g.BeginFigure(inner.TopLeft, true, true);
                g.LineTo(new Point(s * 0.44, inner.Top), true, true);
                g.BezierTo(new Point(s * 0.43, s * 0.44), new Point(s * 0.36, s * 0.60), new Point(s * 0.27, s * 0.66), true, true);
                g.LineTo(new Point(s * 0.29, inner.Bottom), true, true);
                g.LineTo(inner.BottomLeft, true, true);
            }
            dc.DrawGeometry(cloth, null, shape);
            var crease = new StreamGeometry();
            using (var g = crease.Open())
            {
                g.BeginFigure(new Point(s * 0.24, inner.Top), true, true);
                g.LineTo(new Point(s * 0.32, inner.Top), true, true);
                g.BezierTo(new Point(s * 0.31, s * 0.44), new Point(s * 0.27, s * 0.58), new Point(s * 0.215, s * 0.655), true, true);
                g.BezierTo(new Point(s * 0.235, s * 0.54), new Point(s * 0.245, s * 0.40), new Point(s * 0.24, inner.Top), true, true);
            }
            dc.DrawGeometry(fold, null, crease);
            if (side == 1) dc.Pop();
        }
        dc.DrawRoundedRectangle(fold, null, new Rect(inner.X - s * 0.02, inner.Y - s * 0.045, inner.Width + s * 0.04, s * 0.075), s * 0.02, s * 0.02);
    }

    private static SolidColorBrush Solid(uint rgb) => new(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
}
