using System.Runtime.InteropServices;

namespace StageLab;

/// <summary>Processor use of the whole computer, to judge whether a measurement was disturbed.</summary>
internal static partial class Load
{
    private static long s_idle, s_total;

    public static void Start() => Read(out s_idle, out s_total);

    public static double Percent()
    {
        Read(out long idle, out long total);
        return 100.0 * (1 - (double)(idle - s_idle) / Math.Max(1, total - s_total));
    }

    private static void Read(out long idle, out long total)
    {
        GetSystemTimes(out idle, out long kernel, out long user);
        total = kernel + user; // Kernel time already includes idle time.
    }

    [LibraryImport("kernel32")] private static partial int GetSystemTimes(out long idle, out long kernel, out long user);
}
