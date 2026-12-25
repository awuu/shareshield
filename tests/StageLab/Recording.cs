using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ShareShield.Capture;
using ShareShield.Core;

namespace StageLab;

/// <summary>
/// Records the picture for the README. The left half is a pretend desktop made only of sample windows,
/// so the real desktop is never captured. The right half is the stage of the real program.
/// </summary>
internal static unsafe class Recording
{
    internal const int Width = 1328, Height = 428, PartWidth = 640, PartHeight = 360, Top = 52, Left = 16, Right = 672;

    public static int Run(Options o)
    {
        using var demo = new DemoDesktop();
        demo.Do("Mail", w => w.Hide());
        demo.Do("Team chat", w => w.Hide());
        demo.Do("Quarterly plan", w => (w.Left, w.Top) = (40, 40));
        demo.Do("Travel guide", w => (w.Left, w.Top) = (600, 215));

        long started = Stopwatch.GetTimestamp();
        using var app = new AppDriver(o.Get("exe", ""), new AppSettings { Language = "en", RunInBackground = false, SeenIntroduction = true, Theme = ThemeChoice.Light }.ToJson());
        app.Find("Quarterly plan");
        Console.WriteLine($"The panel was ready after {Stopwatch.GetElapsedTime(started).TotalMilliseconds:0} ms.");
        app.Switch("Quarterly plan");
        app.Switch("Travel guide");
        app.Click("Open stage");
        nint stage = app.Window("ShareShield Stage");
        app.Click("Minimise");

        using var desktop = new StageEngine();
        foreach (string title in new[] { "Quarterly plan", "Travel guide", "Team chat" }) desktop.Select(Key(demo.Handle(title)));
        desktop.SetLook(new StageLook(0x7F9FA6, 0xCB3F33, null));
        desktop.OpenStage();
        for (int i = 0; i < 100 && desktop.StageHandle == 0; i++) Thread.Sleep(50);
        Thread.Sleep(1500);

        using var left = new Viewer(desktop.StageHandle);
        using var right = new Viewer(stage);
        uint[] picture = Base();
        var frames = new List<(uint[], double)>();
        Window? toast = null;
        var steps = new Queue<(double At, Action Do)>(
        [
            (1.0, () =>
            {
                nint handle = 0;
                demo.Do("Mail", _ => { toast = Toast(); toast.Show(); handle = new WindowInteropHelper(toast).Handle; });
                desktop.Select(Key(handle));
            }),
            (3.0, () => demo.Do("Team chat", w => { (w.Left, w.Top) = (420, 150); w.Show(); w.Topmost = true; w.Topmost = false; })),
            (4.2, () => demo.Do("Mail", _ => toast!.Close())),
            (6.0, () => Press(app)),
            (7.9, () => Press(app)),
        ]);
        left.WaitAndRead((p, s, w, h) => Shrink(p, s, w, h, picture, Left));
        right.WaitAndRead((p, s, w, h) => Shrink(p, s, w, h, picture, Right));
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed.TotalSeconds < 9.5)
        {
            double now = clock.Elapsed.TotalSeconds;
            while (steps.TryPeek(out var step) && step.At <= now) steps.Dequeue().Do();
            // The plan slides a little, so it is clear that the stage is live.
            if (now is > 4.4 and < 5.6) demo.Do("Quarterly plan", w => w.Left = 40 + 60 * Math.Sin((now - 4.4) / 1.2 * Math.PI));
            left.TryRead((p, s, w, h) => Shrink(p, s, w, h, picture, Left));
            right.TryRead((p, s, w, h) => Shrink(p, s, w, h, picture, Right));
            frames.Add(((uint[])picture.Clone(), now));
            int rest = (int)(frames.Count * 80 - clock.ElapsedMilliseconds);
            if (rest > 0) Thread.Sleep(rest);
        }
        string file = o.Get("out", "demo.gif");
        Gif.Save(file, frames, Width, Height);
        foreach (double at in new[] { 0.5, 2.5, 4.0, 5.0, 7.0, 9.0 }) SavePng(frames.Last(f => f.Item2 <= at).Item1, Path.ChangeExtension(file, $".{at:0.0}.png"));
        Console.WriteLine($"{frames.Count} pictures, {new FileInfo(file).Length / 1024} KB");
        return 0;
    }

    private static void Press(AppDriver app) => Input.Press(Input.Win, Input.Alt, (byte)'C');
    private static WindowKey Key(nint handle) => DesktopReader.TryGetKey(handle, out var key) ? key : default;

    private static Window Toast() => new()
    {
        Title = "Notification", Width = 330, Height = 104, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowActivated = false, ShowInTaskbar = false, Topmost = true,
        Left = 930, Top = 20, Background = Brushes.White, FontFamily = new FontFamily("Segoe UI"),
        Content = new StackPanel
        {
            Margin = new(20, 14, 20, 12),
            Children =
            {
                new TextBlock { Text = "Robin", FontSize = 20, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(0x1F, 0x2D, 0x37)) },
                new TextBlock { Text = "Is it true you are leaving?", FontSize = 18, Margin = new(0, 6, 0, 0), Foreground = new SolidColorBrush(Color.FromRgb(0x3F, 0x50, 0x5C)) },
            },
        },
    };

    internal static uint[] Base()
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0xE6, 0xEF, 0xF0)), null, new Rect(0, 0, Width, Height));
            Label(dc, "Your desktop", Left);
            Label(dc, "What others see", Right);
        }
        var target = new RenderTargetBitmap(Width, Height, 96, 96, PixelFormats.Pbgra32);
        target.Render(visual);
        var pixels = new uint[Width * Height];
        target.CopyPixels(pixels, Width * 4, 0);
        return pixels;
    }

    private static void Label(DrawingContext dc, string text, double x) => dc.DrawText(new FormattedText(text, System.Globalization.CultureInfo.InvariantCulture,
        FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), 19,
        new SolidColorBrush(Color.FromRgb(0x10, 0x23, 0x2A)), 1), new Point(x, 14));

    /// <summary>Averages source pixels into a small copy.</summary>
    internal static void Shrink(uint* source, int stride, int w, int h, uint[] target, int left)
    {
        for (int y = 0; y < PartHeight; y++)
        for (int x = 0; x < PartWidth; x++)
        {
            int x0 = x * w / PartWidth, x1 = Math.Max(x0 + 1, (x + 1) * w / PartWidth), y0 = y * h / PartHeight, y1 = Math.Max(y0 + 1, (y + 1) * h / PartHeight);
            uint r = 0, g = 0, b = 0, n = 0;
            for (int sy = y0; sy < y1; sy++) for (int sx = x0; sx < x1; sx++)
            {
                uint p = source[sy * stride + sx];
                r += p >> 16 & 255; g += p >> 8 & 255; b += p & 255; n++;
            }
            target[(Top + y) * Width + left + x] = 0xFF000000 | r / n << 16 | g / n << 8 | b / n;
        }
    }

    internal static void SavePng(uint[] pixels, string path)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(Width, Height, 96, 96, PixelFormats.Bgr32, null, pixels, Width * 4)));
        using var file = File.Create(path);
        encoder.Save(file);
    }
}
