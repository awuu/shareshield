using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ShareShield.Capture;

namespace ShareShield.App.Services;

/// <summary>Background colours of the stage and the words on the curtain.</summary>
public static class CurtainCard
{
    public static readonly IReadOnlyList<(string TextKey, uint Rgb)> Backgrounds =
    [
        ("settings.background.mist", 0xF4F9F9), ("settings.background.white", 0xFFFFFF), ("settings.background.sand", 0xEDE6DA),
        ("settings.background.teal", 0x12343B), ("settings.background.night", 0x0C1719),
    ];

    public static StageLook Look(int background)
    {
        uint rgb = Backgrounds[Math.Clamp(background, 0, Backgrounds.Count - 1)].Rgb;
        return new StageLook(rgb, 0xCB3F33, Words(Texts.Current["curtain.text"]));
    }

    /// <summary>Text is drawn once by WPF and then used as a texture on the graphics card.</summary>
    private static Bitmap32 Words(string text)
    {
        var font = (FontFamily)Application.Current.Resources["AppFont"];
        var words = new FormattedText(text, Texts.Current.Culture, FlowDirection.LeftToRight,
            new Typeface(font, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), 84, Brushes.White, 1);
        const int margin = 12;
        int width = (int)Math.Ceiling(words.Width) + 2 * margin, height = (int)Math.Ceiling(words.Height) + 2 * margin;
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen()) dc.DrawText(words, new Point(margin, margin));
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var pixels = new byte[width * height * 4];
        bitmap.CopyPixels(pixels, width * 4, 0);
        return new Bitmap32(width, height, pixels);
    }
}
