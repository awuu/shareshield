using System.Diagnostics;
using ShareShield.Capture;
using ShareShield.Core;

namespace StageLab;

/// <summary>Measures the stage while it is completely covered by another window.</summary>
internal static unsafe class Measure
{
    public static int Run(Options o)
    {
        int seconds = o.Get("seconds", 20);
        var screen = DesktopReader.Monitors()[0];
        var a = LabWindow.Create("Lab A", 0x2E7D5B, new(screen.X + 100, screen.Y + 100, 1000, 700), Pattern.Clock);
        var b = LabWindow.Create("Lab B", 0x2A5CAA, new(screen.X + 700, screen.Y + 300, 1000, 650), Pattern.Clock);
        using var engine = new StageEngine();
        engine.SetAnimation(false);
        engine.Select(a.Key);
        engine.Select(b.Key);
        engine.OpenStage();
        LabWindow.Pump(500);
        var cover = LabWindow.Create("Lab cover", 0x808080, screen);
        LabWindow.Pump(500);

        var ages = new List<int>();
        var direct = new List<int>();
        if (engine.LastProblem is { } problem) Console.WriteLine(problem);
        using var viewer = new Viewer(engine.StageHandle);
        using var source = new Viewer(a.Handle);
        // Warm up, then measure the processor without the reading viewer in the way.
        LabWindow.Pump(1000);
        long framesBefore = engine.FramesDrawn;
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed.TotalSeconds < seconds / 2.0)
        {
            LabWindow.Pump(1);
            viewer.TryRead((p, stride, w, h) => ages.Add(Viewer.Age(Viewer.ReadClock(p, stride, 100, 100))));
            source.TryRead((p, stride, w, h) => direct.Add(Viewer.Age(Viewer.ReadClock(p, stride, 0, 0))));
        }
        double fps = (engine.FramesDrawn - framesBefore) / clock.Elapsed.TotalSeconds;
        cover.Close();

        Report("Window to stage viewer", ages);
        Report("Window to direct viewer", direct);
        Console.WriteLine($"Stage frames per second: {fps:0.0}, last frame took {engine.LastRenderMs:0.0} ms");
        bool ok = ages.Count > 0 && Percentile(ages, 95) < 150 && fps > 27;
        Console.WriteLine(ok ? "OK" : "NOT OK");
        return ok ? 0 : 1;
    }

    private static void Report(string name, List<int> ages) =>
        Console.WriteLine(ages.Count == 0 ? name + ": no pictures" :
            $"{name}: {ages.Count} pictures, median {Percentile(ages, 50)} ms, 95% under {Percentile(ages, 95)} ms, worst {ages.Max()} ms");

    private static int Percentile(List<int> values, int p) => values.Order().ElementAt(Math.Min(values.Count - 1, values.Count * p / 100));
}
