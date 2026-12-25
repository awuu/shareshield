using ShareShield.Core;

namespace ShareShield.Core.Tests;

public class LayoutTests
{
    private static readonly PixelRect Left = new(0, 0, 1920, 1080), Right = new(1920, 0, 2560, 1440);

    private static DesktopWindow Window(int handle, PixelRect bounds) => new(new WindowKey(handle, 10, 100), bounds) { ThreadId = 1 };

    private static StageModel Model(LayoutMode layout, params DesktopWindow[] windows)
    {
        var model = new StageModel { Layout = layout };
        foreach (var w in windows) model.Select(w.Key);
        return model;
    }

    [Fact]
    public void Windows_are_stacked_like_on_the_desktop()
    {
        var a = Window(1, new(0, 0, 500, 500));
        var b = Window(2, new(100, 100, 500, 500));
        var model = Model(LayoutMode.AsOnScreen, a, b);
        Assert.Equal([1, 2], model.Compose(new([b, a], 2, [Left])).BottomToTop.Select(p => (int)p.Key.Handle));
        Assert.Equal([2, 1], model.Compose(new([a, b], 1, [Left])).BottomToTop.Select(p => (int)p.Key.Handle));
    }

    [Fact]
    public void Canvas_covers_only_monitors_with_selected_windows()
    {
        var a = Window(1, new(10, 10, 500, 500));
        var b = Window(2, new(2000, 10, 500, 500));
        Assert.Equal(Left, Model(LayoutMode.AsOnScreen, a).Compose(new([a], 1, [Left, Right])).Canvas);
        var both = Model(LayoutMode.AsOnScreen, a, b).Compose(new([a, b], 1, [Left, Right]));
        Assert.Equal(new PixelRect(0, 0, 4480, 1440), both.Canvas);
        Assert.Equal(Right, both.HomeMonitor);
    }

    [Fact]
    public void Monitor_left_of_the_primary_one_works()
    {
        var far = new PixelRect(-1920, -200, 1920, 1080);
        var a = Window(1, new(-1800, -100, 500, 500));
        var frame = Model(LayoutMode.AsOnScreen, a).Compose(new([a], 1, [Left, far]));
        Assert.Equal(far, frame.Canvas);
        var (x, y, w, h) = StageTransform.Fit(frame.Canvas, 1920, 1080, 1).Apply(a.Bounds);
        Assert.Equal((120f, 100f, 500f, 500f), (x, y, w, h));
    }

    [Fact]
    public void Stage_does_not_jump_when_the_last_window_is_minimised()
    {
        var a = Window(1, new(2000, 10, 500, 500));
        var model = Model(LayoutMode.AsOnScreen, a);
        model.Compose(new([a], 1, [Left, Right]));
        Assert.Equal(Right, model.Compose(new([a with { IsMinimized = true }], 0, [Left, Right])).Canvas);
    }

    [Fact]
    public void Active_layout_follows_focus_and_ignores_other_programs()
    {
        var a = Window(1, new(0, 0, 500, 500));
        var b = Window(2, new(100, 100, 600, 400));
        var model = Model(LayoutMode.ActiveOnly, a, b);
        Assert.Equal(1, Assert.Single(model.Compose(new([a, b], 1, [Left])).BottomToTop).Key.Handle);
        // Focus moves to a window that is not on the stage: the last chosen one stays.
        Assert.Equal(1, Assert.Single(model.Compose(new([b, a], 77, [Left])).BottomToTop).Key.Handle);
        var frame = model.Compose(new([b, a], 2, [Left]));
        Assert.Equal(2, Assert.Single(frame.BottomToTop).Key.Handle);
        Assert.Equal(b.Bounds, frame.Canvas);
    }

    [Fact]
    public void Same_size_canvas_is_drawn_pixel_for_pixel() =>
        Assert.Equal(new StageTransform(1, 0, 0), StageTransform.Fit(Left, 1920, 1080, 1));

    [Theory]
    [InlineData(4480, 1440, 1920, 1080)]
    [InlineData(300, 900, 1920, 1080)]
    [InlineData(5000, 100, 1280, 720)]
    public void Scaled_canvas_stays_inside_the_stage(int w, int h, int stageW, int stageH)
    {
        var canvas = new PixelRect(-50, 30, w, h);
        var (x, y, dw, dh) = StageTransform.Fit(canvas, stageW, stageH, 2).Apply(canvas);
        Assert.True(x >= -0.51 && y >= -0.51 && x + dw <= stageW + 0.51 && y + dh <= stageH + 0.51);
        Assert.Equal((double)w / h, dw / dh, 2);
    }

    [Fact]
    public void Slow_computer_gets_fewer_frames_and_recovers()
    {
        var pacer = new FramePacer();
        double fast = pacer.IntervalMs;
        for (int i = 0; i < 40; i++) pacer.Report(60);
        Assert.True(pacer.IntervalMs > fast);
        for (int i = 0; i < 400; i++) pacer.Report(2);
        Assert.Equal(fast, pacer.IntervalMs);
    }
}
