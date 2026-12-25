using System.Diagnostics;
using ShareShield.Capture;

namespace StageLab;

/// <summary>Keeps the stage of the finished program open for a long time and watches memory, handles and processor use.</summary>
internal static class Soak
{
    public static int Run(Options o)
    {
        double minutes = o.Get("minutes", 120), every = o.Get("every", 5);
        var screen = DesktopReader.Monitors()[0];
        LabWindow[] windows =
        [
            LabWindow.Create("Lab A", 0x2E7D5B, new(screen.X + 60, screen.Y + 60, 700, 480), Pattern.Clock),
            LabWindow.Create("Lab B", 0x2A5CAA, new(screen.X + 500, screen.Y + 300, 700, 480), Pattern.Clock),
        ];
        using var host = new ExeHost(o.Get("exe", ""), windows);
        if (host.StageHandle == 0) { Console.WriteLine("The stage did not open."); return 1; }
        host.MinimisePanel();
        LabWindow.Pump(3000);

        var clock = Stopwatch.StartNew();
        var samples = new List<double>();
        double nextSample = 0, nextSwitch = 1;
        var cpu = host.Process.TotalProcessorTime;
        var at = clock.Elapsed;
        bool down = false;
        while (clock.Elapsed.TotalMinutes < minutes)
        {
            LabWindow.Pump(50);
            if (host.Process.HasExited) { Console.WriteLine($"The program ended after {clock.Elapsed.TotalMinutes:0.0} minutes."); return 1; }
            if (clock.Elapsed.TotalMinutes >= nextSwitch)
            {
                nextSwitch += 0.5;
                down = !down && nextSwitch % 3 == 0;
                if (nextSwitch % 3 is 0 or 0.5) host.Curtain(down);
                windows[1].MoveTo(new(screen.X + 400 + (int)(nextSwitch * 40 % 300), screen.Y + 300, 700, 480));
            }
            if (clock.Elapsed.TotalMinutes < nextSample) continue;
            nextSample += every;
            host.Process.Refresh();
            double memory = host.Process.PrivateMemorySize64 / 1e6;
            samples.Add(memory);
            double percent = (host.Process.TotalProcessorTime - cpu) / (clock.Elapsed - at) / Environment.ProcessorCount * 100;
            (cpu, at) = (host.Process.TotalProcessorTime, clock.Elapsed);
            Console.WriteLine($"{clock.Elapsed.TotalMinutes,6:0.0} min  memory {memory,6:0} MB  handles {host.Process.HandleCount,5}  threads {host.Process.Threads.Count,3}  processor {percent,5:0.0}%");
            Console.Out.Flush();
        }
        // The first samples include start-up. The end is compared with the state after a warm-up.
        double early = samples.Skip(samples.Count / 6).Take(3).Average(), late = samples.TakeLast(3).Average();
        bool ok = late < early * 1.1 + 10;
        Console.WriteLine($"Memory after warm-up {early:0} MB, at the end {late:0} MB. {(ok ? "OK" : "NOT OK")}");
        return ok ? 0 : 1;
    }
}
