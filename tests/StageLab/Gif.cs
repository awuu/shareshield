using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace StageLab;

/// <summary>A small animated GIF writer. Every picture after the first stores only the part that changed.</summary>
internal static class Gif
{
    public static void Save(string path, IReadOnlyList<(uint[] Pixels, double Seconds)> frames, int width, int height)
    {
        var palette = Palette(frames, width, height);
        var known = new Dictionary<uint, byte>();
        byte Index(uint color)
        {
            color &= 0xFFFFFF;
            if (known.TryGetValue(color, out byte index)) return index;
            int best = int.MaxValue;
            for (int i = 0; i < palette.Count; i++)
            {
                int r = palette[i].R - (int)(color >> 16), g = palette[i].G - (int)(color >> 8 & 255), b = palette[i].B - (int)(color & 255);
                int distance = r * r * 2 + g * g * 4 + b * b;
                if (distance < best) (best, index) = (distance, (byte)i);
            }
            return known[color] = index;
        }

        using var file = new BinaryWriter(File.Create(path));
        file.Write("GIF89a"u8);
        file.Write((ushort)width); file.Write((ushort)height);
        file.Write((byte)0xF7); file.Write((byte)0); file.Write((byte)0);
        for (int i = 0; i < 256; i++)
        {
            var c = i < palette.Count ? palette[i] : Colors.Black;
            file.Write(c.R); file.Write(c.G); file.Write(c.B);
        }
        file.Write([0x21, 0xFF, 11]); file.Write("NETSCAPE2.0"u8); file.Write([3, 1, 0, 0, 0]); // Repeats for ever.

        byte[]? before = null;
        double written = 0;
        for (int f = 0; f < frames.Count; f++)
        {
            byte[] now = Array.ConvertAll(frames[f].Pixels, Index);
            var area = Changed(before, now, width, height);
            before = now;
            double end = f + 1 < frames.Count ? frames[f + 1].Seconds : frames[f].Seconds + 0.1;
            int delay = Math.Max(2, (int)Math.Round(end * 100 - written));
            written += delay;
            file.Write([0x21, 0xF9, 4, 4]); file.Write((ushort)delay); file.Write([0, 0]);
            file.Write((byte)0x2C);
            file.Write((ushort)area.X); file.Write((ushort)area.Y); file.Write((ushort)area.Width); file.Write((ushort)area.Height);
            file.Write((byte)0);
            var part = new byte[area.Width * area.Height];
            for (int y = 0; y < area.Height; y++) Array.Copy(now, (area.Y + y) * width + area.X, part, y * area.Width, area.Width);
            Compress(file, part);
        }
        file.Write((byte)0x3B);
    }

    private static IList<Color> Palette(IReadOnlyList<(uint[] Pixels, double Seconds)> frames, int width, int height)
    {
        // A few pictures from the whole recording decide the colours.
        var picks = Enumerable.Range(0, 8).Select(i => frames[i * (frames.Count - 1) / 7].Pixels).ToArray();
        var all = picks.SelectMany(p => p).ToArray();
        var image = BitmapSource.Create(width, height * picks.Length, 96, 96, PixelFormats.Bgr32, null, all, width * 4);
        return new BitmapPalette(image, 256).Colors;
    }

    private static Int32Rect Changed(byte[]? before, byte[] now, int width, int height)
    {
        if (before is null) return new(0, 0, width, height);
        int left = width, top = height, right = -1, bottom = -1;
        for (int y = 0; y < height; y++) for (int x = 0; x < width; x++)
            if (before[y * width + x] != now[y * width + x])
                (left, top, right, bottom) = (Math.Min(left, x), Math.Min(top, y), Math.Max(right, x), Math.Max(bottom, y));
        return right < 0 ? new(0, 0, 1, 1) : new(left, top, right - left + 1, bottom - top + 1);
    }

    /// <summary>The LZW compression that GIF uses, for 8-bit pixels.</summary>
    private static void Compress(BinaryWriter file, byte[] pixels)
    {
        const int clear = 256, end = 257;
        var output = new List<byte>();
        var table = new Dictionary<int, int>();
        int size = 9, next = 258, bits = 0, count = 0;
        void Emit(int code)
        {
            bits |= code << count;
            count += size;
            while (count >= 8) { output.Add((byte)bits); bits >>= 8; count -= 8; }
        }
        Emit(clear);
        int prefix = pixels[0];
        for (int i = 1; i < pixels.Length; i++)
        {
            int key = prefix << 8 | pixels[i];
            if (table.TryGetValue(key, out int code)) { prefix = code; continue; }
            Emit(prefix);
            if (next == 4096)
            {
                Emit(clear);
                table.Clear();
                (size, next) = (9, 258);
            }
            else
            {
                if (next == 1 << size) size++;
                table[key] = next++;
            }
            prefix = pixels[i];
        }
        Emit(prefix);
        Emit(end);
        if (count > 0) output.Add((byte)bits);
        file.Write((byte)8);
        foreach (byte[] block in output.Chunk(255)) { file.Write((byte)block.Length); file.Write(block); }
        file.Write((byte)0);
    }
}
