using System.Runtime.InteropServices;

namespace StageLab;

/// <summary>Real key presses and a few window messages used by the behaviour checks.</summary>
internal static partial class Input
{
    public const byte Win = 0x5B, Alt = 0x12, Control = 0x11, Shift = 0x10, Tab = 9, Space = 0x20, Escape = 0x1B;

    public static void Press(params byte[] keys)
    {
        foreach (byte key in keys) keybd_event(key, 0, 0, 0);
        foreach (byte key in keys.Reverse()) keybd_event(key, 0, 2, 0);
    }

    /// <summary>Types only when the expected window is in front, so keys never land in another program.</summary>
    public static void PressIn(nint window, params byte[] keys)
    {
        for (int i = 0; i < 20 && GetForegroundWindow() != window; i++) Thread.Sleep(50);
        if (GetForegroundWindow() != window) throw new InvalidOperationException("Another window is in front.");
        Press(keys);
    }

    public static nint HiddenWindow(int pid, string className)
    {
        for (nint h = 0; (h = FindWindowEx(0, h, className, null)) != 0;)
            if (GetWindowThreadProcessId(h, out int owner) != 0 && owner == pid) return h;
        return 0;
    }

    [StructLayout(LayoutKind.Sequential)] public struct Rect { public int Left, Top, Right, Bottom; }

    /// <summary>Tells one of our windows that its monitor now uses another scale.</summary>
    public static unsafe void ChangeDpi(nint window, int from, int to)
    {
        GetWindowRect(window, out var r);
        var suggested = new Rect { Left = r.Left, Top = 0, Right = r.Left + (r.Right - r.Left) * to / from, Bottom = (r.Bottom - r.Top) * to / from };
        nint memory = Marshal.AllocHGlobal(sizeof(Rect));
        *(Rect*)memory = suggested;
        SendMessage(window, 0x2E0, (nuint)(to << 16 | to), memory);
        Marshal.FreeHGlobal(memory);
    }

    [LibraryImport("user32")] private static partial void keybd_event(byte key, byte scan, uint flags, nuint extra);
    [LibraryImport("user32")] public static partial nint GetForegroundWindow();
    [LibraryImport("user32", EntryPoint = "FindWindowExW", StringMarshalling = StringMarshalling.Utf16)] private static partial nint FindWindowEx(nint parent, nint after, string cls, string? title);
    [LibraryImport("user32")] private static partial uint GetWindowThreadProcessId(nint hwnd, out int pid);
    [LibraryImport("user32", EntryPoint = "PostMessageW")] public static partial int PostMessage(nint hwnd, uint msg, nuint w, nint l);
    [LibraryImport("user32", EntryPoint = "SendMessageW")] public static partial nint SendMessage(nint hwnd, uint msg, nuint w, nint l);
    [LibraryImport("user32")] private static partial int GetWindowRect(nint hwnd, out Rect r);
    [LibraryImport("user32")] public static partial int RegisterHotKey(nint hwnd, int id, uint modifiers, uint key);
    [LibraryImport("user32")] public static partial int UnregisterHotKey(nint hwnd, int id);
    [LibraryImport("user32")] public static partial int SetWindowDisplayAffinity(nint hwnd, uint affinity);
    [LibraryImport("user32")] public static partial int IsWindow(nint hwnd);
    [LibraryImport("user32")] public static partial int IsWindowVisible(nint hwnd);
    [LibraryImport("user32")] public static partial int SetForegroundWindow(nint hwnd);
    [LibraryImport("user32")] public static partial int GetDpiForWindow(nint hwnd);
}
