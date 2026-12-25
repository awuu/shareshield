using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using ShareShield.Capture;
using ShareShield.Core;

namespace StageLab;

internal enum Pattern { Solid, Clock }

/// <summary>Plain Win32 windows with known colours. They never take focus unless a test asks for it.</summary>
internal sealed unsafe partial class LabWindow
{
    /// <summary>The clock is this many black or white squares: the time in milliseconds, lowest bit first.</summary>
    public const int ClockBits = 20, ClockCell = 16;
    private const string ClassName = "StageLab.Window";
    private static readonly ConcurrentDictionary<nint, LabWindow> s_all = new();
    private readonly uint _color;
    private readonly Pattern _pattern;

    private LabWindow(nint handle, uint color, Pattern pattern) => (Handle, _color, _pattern) = (handle, color, pattern);

    public nint Handle { get; }
    public WindowKey Key => DesktopReader.TryGetKey(Handle, out var key) ? key : default;
    public PixelRect Bounds { get { Native.GetWindowRect(Handle, out var r); return new(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top); } }

    public static uint Clock => (uint)(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() & ((1 << ClockBits) - 1));

    public static LabWindow Create(string title, uint rgb, PixelRect at, Pattern pattern = Pattern.Solid, nint owner = 0, bool frame = false, bool topmost = false)
    {
        Register();
        uint style = Native.WS_POPUP | (frame ? Native.WS_CAPTION | Native.WS_THICKFRAME : 0) | 0x00020000;
        // Older Windows versions only capture windows that belong on the taskbar.
        uint ex = Native.WS_EX_NOACTIVATE | (topmost ? 8u : 0) | (owner == 0 && !topmost ? Native.WS_EX_APPWINDOW : 0);
        s_pending = (rgb, pattern);
        nint hwnd = Native.CreateWindowEx(ex, ClassName, title, style, at.X, at.Y, at.Width, at.Height, owner, 0, Native.GetModuleHandle(0), 0);
        if (hwnd == 0) throw new InvalidOperationException("Could not create a test window.");
        ShowWindow(hwnd, 4);
        if (pattern == Pattern.Clock) SetTimer(hwnd, 1, 10, 0);
        return s_all[hwnd];
    }

    public void MoveTo(PixelRect r) => Native.SetWindowPos(Handle, 0, r.X, r.Y, r.Width, r.Height, Native.SWP_NOACTIVATE | Native.SWP_NOZORDER);
    public void BringToTop() => Native.SetWindowPos(Handle, 0, 0, 0, 0, 0, Native.SWP_NOACTIVATE | Native.SWP_NOMOVE | Native.SWP_NOSIZE);
    public void Minimise() => ShowWindow(Handle, 7);
    public void Restore() => ShowWindow(Handle, 4);
    public void Close() => Native.DestroyWindow(Handle);

    /// <summary>Handles window messages for a while on the calling thread.</summary>
    public static void Pump(int milliseconds)
    {
        long end = Environment.TickCount64 + milliseconds;
        do
        {
            while (Native.PeekMessage(out var msg, 0, 0, 0, 1)) Native.DispatchMessage(msg);
            Thread.Sleep(1);
        } while (Environment.TickCount64 < end);
    }

    private static (uint Rgb, Pattern Pattern) s_pending;
    private static bool s_registered;

    private static void Register()
    {
        if (s_registered) return;
        s_registered = true;
        fixed (char* p = ClassName)
            Native.RegisterClassEx(new Native.WNDCLASSEXW { Size = (uint)sizeof(Native.WNDCLASSEXW), Style = 3, WndProc = &Proc, Instance = Native.GetModuleHandle(0), ClassName = p });
    }

    [UnmanagedCallersOnly]
    private static nint Proc(nint hwnd, uint msg, nuint w, nint l)
    {
        const uint create = 1, destroy = 2, paint = 0xF, erase = 0x14, timer = 0x113;
        if (msg == create) s_all[hwnd] = new LabWindow(hwnd, s_pending.Rgb, s_pending.Pattern);
        if (s_all.TryGetValue(hwnd, out var window))
        {
            switch (msg)
            {
                case erase: return 1;
                case timer: var strip = new Native.RECT { Right = ClockBits * ClockCell, Bottom = ClockCell }; InvalidateRect(hwnd, (nint)(&strip), 0); return 0;
                case paint: window.Paint(); return 0;
                case destroy: s_all.TryRemove(hwnd, out _); break;
            }
        }
        return Native.DefWindowProc(hwnd, msg, w, l);
    }

    private void Paint()
    {
        byte* ps = stackalloc byte[80];
        nint dc = BeginPaint(Handle, ps);
        Native.RECT client;
        GetClientRect(Handle, (int*)&client);
        if (_pattern == Pattern.Solid)
        {
            Fill(dc, client, _color);
        }
        else
        {
            uint now = Clock;
            Fill(dc, new() { Top = ClockCell, Right = client.Right, Bottom = client.Bottom }, _color);
            Fill(dc, new() { Left = ClockBits * ClockCell, Right = client.Right, Bottom = ClockCell }, _color);
            for (int i = 0; i < ClockBits; i++)
                Fill(dc, new() { Left = i * ClockCell, Right = (i + 1) * ClockCell, Bottom = ClockCell }, (now >> i & 1) != 0 ? 0xFFFFFFu : 0);
        }
        EndPaint(Handle, ps);
    }

    private static void Fill(nint dc, Native.RECT r, uint rgb)
    {
        nint brush = CreateSolidBrush((rgb & 0xFF) << 16 | (rgb & 0xFF00) | rgb >> 16);
        FillRect(dc, (int*)&r, brush);
        DeleteObject(brush);
    }

    [LibraryImport("user32")] private static partial int ShowWindow(nint hwnd, int command);
    [LibraryImport("user32")] private static partial nuint SetTimer(nint hwnd, nuint id, uint ms, nint proc);
    [LibraryImport("user32")] private static partial int InvalidateRect(nint hwnd, nint rect, int erase);
    [LibraryImport("user32")] private static partial nint BeginPaint(nint hwnd, byte* ps);
    [LibraryImport("user32")] private static partial int EndPaint(nint hwnd, byte* ps);
    [LibraryImport("user32")] private static partial int GetClientRect(nint hwnd, int* r);
    [LibraryImport("user32")] private static partial int FillRect(nint dc, int* r, nint brush);
    [LibraryImport("gdi32")] private static partial nint CreateSolidBrush(uint color);
    [LibraryImport("gdi32")] private static partial int DeleteObject(nint o);
}
