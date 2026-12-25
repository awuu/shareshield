namespace ShareShield.Core;

/// <summary>A rectangle in physical desktop pixels.</summary>
public readonly record struct PixelRect(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;
    public int Bottom => Y + Height;
    public bool IsEmpty => Width <= 0 || Height <= 0;
    public long Area => IsEmpty ? 0 : (long)Width * Height;

    public PixelRect Intersect(PixelRect other)
    {
        int x = Math.Max(X, other.X), y = Math.Max(Y, other.Y);
        int right = Math.Min(Right, other.Right), bottom = Math.Min(Bottom, other.Bottom);
        return right <= x || bottom <= y ? default : new PixelRect(x, y, right - x, bottom - y);
    }

    public PixelRect Union(PixelRect other)
    {
        if (IsEmpty) return other;
        if (other.IsEmpty) return this;
        int x = Math.Min(X, other.X), y = Math.Min(Y, other.Y);
        return new PixelRect(x, y, Math.Max(Right, other.Right) - x, Math.Max(Bottom, other.Bottom) - y);
    }

    public PixelRect Inflate(int by) => new(X - by, Y - by, Width + 2 * by, Height + 2 * by);
}

/// <summary>Maps a desktop area onto the stage, keeping its proportions and centring it.</summary>
public readonly record struct StageTransform(double Scale, double OffsetX, double OffsetY)
{
    public static StageTransform Fit(PixelRect canvas, int stageWidth, int stageHeight, double maxScale)
    {
        if (canvas.IsEmpty || stageWidth <= 0 || stageHeight <= 0) return new(1, 0, 0);
        double scale = Math.Min((double)stageWidth / canvas.Width, (double)stageHeight / canvas.Height);
        scale = Math.Min(scale, maxScale);
        // Whole-pixel offsets keep unscaled text sharp.
        double x = Math.Round((stageWidth - canvas.Width * scale) / 2) - canvas.X * scale;
        double y = Math.Round((stageHeight - canvas.Height * scale) / 2) - canvas.Y * scale;
        return new(scale, x, y);
    }

    public (float X, float Y, float Width, float Height) Apply(PixelRect rect) =>
        ((float)(rect.X * Scale + OffsetX), (float)(rect.Y * Scale + OffsetY),
         (float)(rect.Width * Scale), (float)(rect.Height * Scale));
}
