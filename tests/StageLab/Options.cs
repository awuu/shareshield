using System.Runtime.InteropServices;
using ShareShield.Capture;

namespace StageLab;

internal sealed class Options
{
    private readonly Dictionary<string, string> _values = [];

    public Options(string[] args)
    {
        Command = args.FirstOrDefault() ?? "";
        for (int i = 1; i + 1 < args.Length; i += 2) _values[args[i].TrimStart('-')] = args[i + 1];
    }

    public string Command { get; }
    public string Get(string name, string fallback) => _values.GetValueOrDefault(name, fallback);
    public int Get(string name, int fallback) => _values.TryGetValue(name, out var v) ? int.Parse(v) : fallback;
    public bool Has(string name) => _values.ContainsKey(name);
}

internal static unsafe class Finder
{
    private sealed record Search(string Title, string Process) { public nint Found; }

    /// <summary>Finds a visible window by exact title and process name.</summary>
    public static nint Window(string title, string process, int timeoutMs = 5000)
    {
        long end = Environment.TickCount64 + timeoutMs;
        do
        {
            var search = new Search(title, process);
            var handle = GCHandle.Alloc(search);
            Native.EnumWindows(&Match, GCHandle.ToIntPtr(handle));
            handle.Free();
            if (search.Found != 0) return search.Found;
            Thread.Sleep(50);
        } while (Environment.TickCount64 < end);
        throw new TimeoutException($"No window '{title}' in {process}.");
    }

    /// <summary>Visible top-level windows of one process.</summary>
    public static string ClassOf(nint hwnd)
    {
        char* text = stackalloc char[256];
        return new string(text, 0, Native.GetClassName(hwnd, text, 256));
    }

    public static string TitleOf(nint hwnd)
    {
        char* text = stackalloc char[256];
        return new string(text, 0, Native.InternalGetWindowText(hwnd, text, 256));
    }

    public static List<(nint Handle, string Title, int Height)> WindowsOf(int pid)
    {
        var found = new List<(nint, string, int)>();
        var state = GCHandle.Alloc((pid, found));
        Native.EnumWindows(&Collect, GCHandle.ToIntPtr(state));
        state.Free();
        return found;
    }

    [UnmanagedCallersOnly]
    private static int Collect(nint hwnd, nint param)
    {
        var (pid, found) = ((int, List<(nint, string, int)>))GCHandle.FromIntPtr(param).Target!;
        Native.GetWindowThreadProcessId(hwnd, out uint owner);
        if (owner != pid || !Native.IsWindowVisible(hwnd)) return 1;
        char* text = stackalloc char[256];
        int length = Native.InternalGetWindowText(hwnd, text, 256);
        Native.GetWindowRect(hwnd, out var r);
        found.Add((hwnd, new string(text, 0, length), r.Bottom - r.Top));
        return 1;
    }

    [UnmanagedCallersOnly]
    private static int Match(nint hwnd, nint param)
    {
        var search = (Search)GCHandle.FromIntPtr(param).Target!;
        if (!Native.IsWindowVisible(hwnd)) return 1;
        char* text = stackalloc char[256];
        int length = Native.InternalGetWindowText(hwnd, text, 256);
        if (!new ReadOnlySpan<char>(text, length).SequenceEqual(search.Title)) return 1;
        Native.GetWindowThreadProcessId(hwnd, out uint pid);
        try
        {
            using var process = System.Diagnostics.Process.GetProcessById((int)pid);
            if (!process.ProcessName.Equals(search.Process, StringComparison.OrdinalIgnoreCase)) return 1;
        }
        catch (ArgumentException) { return 1; }
        search.Found = hwnd;
        return 0;
    }
}
