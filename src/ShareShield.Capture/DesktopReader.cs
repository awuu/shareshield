using System.Runtime.InteropServices;
using ShareShield.Core;

namespace ShareShield.Capture;

/// <summary>A window the user can put on the stage, as shown in the list.</summary>
public sealed record WindowInfo(WindowKey Key, string Title, string ProgramPath)
{
    public bool IsMinimized { get; init; }

    /// <summary>The program asked Windows to keep this window out of captures. Viewers get a black box.</summary>
    public bool IsProtected { get; init; }

    public bool IsElevated { get; init; }

    public string ProgramName => Path.GetFileNameWithoutExtension(ProgramPath);
}

/// <summary>Reads window positions and properties. It never changes another program's window.</summary>
public static unsafe class DesktopReader
{
    private const uint QueryLimitedInformation = 0x1000;
    private const uint DwmExtendedFrameBounds = 9, DwmCloaked = 14;

    /// <summary>The selected windows that still exist plus possible popups of the same programs, top to bottom.</summary>
    internal static DesktopSnapshot Read(IReadOnlyList<WindowKey> selected)
    {
        var windows = new List<DesktopWindow>();
        if (selected.Count > 0)
        {
            foreach (nint hwnd in TopLevelWindows())
            {
                uint thread = Native.GetWindowThreadProcessId(hwnd, out uint pid);
                if (thread == 0 || !HasProcess(selected, pid)) continue;

                var key = new WindowKey(hwnd, pid, ProcessStart(pid));
                bool isSelected = selected.Contains(key);
                if (!isSelected && !Native.IsWindowVisible(hwnd)) continue;

                nint owner = Native.GetWindow(hwnd, Native.GW_OWNER);
                string cls = ClassName(hwnd);
                if (!isSelected && owner == 0 && cls is not (PopupRules.MenuClass or PopupRules.ComboListClass)) continue;
                windows.Add(Describe(key, thread, owner, cls));
            }
        }
        return new DesktopSnapshot(windows, Native.GetForegroundWindow(), Monitors());
    }

    /// <summary>Windows that make sense in the list: visible, titled, and not helpers of another window.</summary>
    /// <param name="onlyProgram">Limits the list to one program. Tests use it to stay away from real windows.</param>
    public static List<WindowInfo> ListWindows(string? onlyProgram = null)
    {
        var result = new List<WindowInfo>();
        foreach (nint hwnd in TopLevelWindows())
        {
            if (!Native.IsWindowVisible(hwnd) || IsCloaked(hwnd)) continue;
            uint ex = (uint)Native.GetWindowLong(hwnd, Native.GWL_EXSTYLE);
            bool forced = (ex & Native.WS_EX_APPWINDOW) != 0;
            if (!forced && ((ex & Native.WS_EX_TOOLWINDOW) != 0 || Native.GetWindow(hwnd, Native.GW_OWNER) != 0)) continue;

            Native.GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == 0 || pid == Environment.ProcessId) continue;
            string title = Title(hwnd);
            if (title.Length == 0 || ClassName(hwnd) is "Progman" or "WorkerW") continue;

            string path = ProgramPath(pid);
            var info = new WindowInfo(new WindowKey(hwnd, pid, ProcessStart(pid)), title, path)
            {
                IsMinimized = Native.IsIconic(hwnd),
                IsProtected = Native.GetWindowDisplayAffinity(hwnd, out uint affinity) && affinity != 0,
                // Only a problem when this program has fewer rights than the other one.
                IsElevated = !Environment.IsPrivilegedProcess && IsElevated(pid),
            };
            if (onlyProgram is null || info.ProgramName.Equals(onlyProgram, StringComparison.OrdinalIgnoreCase)) result.Add(info);
        }
        return result;
    }

    public static bool TryGetKey(nint hwnd, out WindowKey key)
    {
        key = default;
        if (Native.GetWindowThreadProcessId(hwnd, out uint pid) == 0) return false;
        key = new WindowKey(hwnd, pid, ProcessStart(pid));
        return true;
    }

    public static IReadOnlyList<PixelRect> Monitors()
    {
        var list = new List<PixelRect>();
        var handle = GCHandle.Alloc(list);
        Native.EnumDisplayMonitors(0, 0, &OnMonitor, GCHandle.ToIntPtr(handle));
        handle.Free();
        // The primary monitor starts at 0,0 and goes first.
        return [.. list.OrderByDescending(m => m is { X: 0, Y: 0 })];
    }

    internal static bool Exists(WindowKey key) => TryGetKey(key.Handle, out var now) && now == key;

    private static DesktopWindow Describe(WindowKey key, uint thread, nint owner, string cls)
    {
        nint hwnd = key.Handle;
        uint style = (uint)Native.GetWindowLong(hwnd, Native.GWL_STYLE);
        uint ex = (uint)Native.GetWindowLong(hwnd, Native.GWL_EXSTYLE);
        nint menuOwner = 0;
        if (cls == PopupRules.MenuClass)
        {
            var gui = new Native.GUITHREADINFO { Size = (uint)sizeof(Native.GUITHREADINFO) };
            if (Native.GetGUIThreadInfo(thread, ref gui) && gui.MenuOwner != 0) menuOwner = Native.GetAncestor(gui.MenuOwner, Native.GA_ROOT);
        }
        return new DesktopWindow(key, Bounds(hwnd))
        {
            IsVisible = Native.IsWindowVisible(hwnd) && !IsCloaked(hwnd),
            IsMinimized = Native.IsIconic(hwnd),
            ThreadId = thread,
            Owner = owner,
            MenuOwner = menuOwner,
            ClassName = cls,
            HasPopupStyle = (style & Native.WS_POPUP) != 0,
            HasCaption = (style & Native.WS_CAPTION) == Native.WS_CAPTION,
            HasSizingBorder = (style & Native.WS_THICKFRAME) != 0,
            ForcesTaskbarButton = (ex & Native.WS_EX_APPWINDOW) != 0,
        };
    }

    private static bool HasProcess(IReadOnlyList<WindowKey> selected, uint pid)
    {
        for (int i = 0; i < selected.Count; i++)
            if (selected[i].ProcessId == pid) return true;
        return false;
    }

    private static List<nint> TopLevelWindows()
    {
        var list = new List<nint>(256);
        var handle = GCHandle.Alloc(list);
        Native.EnumWindows(&OnWindow, GCHandle.ToIntPtr(handle));
        handle.Free();
        return list;
    }

    [UnmanagedCallersOnly]
    private static int OnWindow(nint hwnd, nint param)
    {
        ((List<nint>)GCHandle.FromIntPtr(param).Target!).Add(hwnd);
        return 1;
    }

    [UnmanagedCallersOnly]
    private static int OnMonitor(nint monitor, nint dc, Native.RECT* r, nint param)
    {
        ((List<PixelRect>)GCHandle.FromIntPtr(param).Target!).Add(new(r->Left, r->Top, r->Right - r->Left, r->Bottom - r->Top));
        return 1;
    }

    private static PixelRect Bounds(nint hwnd)
    {
        Native.RECT r;
        if (Native.DwmGetWindowAttribute(hwnd, DwmExtendedFrameBounds, &r, sizeof(Native.RECT)) != 0) Native.GetWindowRect(hwnd, out r);
        return new PixelRect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
    }

    private static bool IsCloaked(nint hwnd)
    {
        int cloaked = 0;
        return Native.DwmGetWindowAttribute(hwnd, DwmCloaked, &cloaked, sizeof(int)) == 0 && cloaked != 0;
    }

    private static string ClassName(nint hwnd)
    {
        char* buffer = stackalloc char[128];
        return new string(buffer, 0, Native.GetClassName(hwnd, buffer, 128));
    }

    private static string Title(nint hwnd)
    {
        // Reads the title Windows already has, so a frozen program cannot freeze the list.
        char* buffer = stackalloc char[512];
        return new string(buffer, 0, Native.InternalGetWindowText(hwnd, buffer, 512)).Trim();
    }

    private static long ProcessStart(uint pid)
    {
        nint process = Native.OpenProcess(QueryLimitedInformation, false, pid);
        if (process == 0) return 0;
        bool ok = Native.GetProcessTimes(process, out long start, out _, out _, out _);
        Native.CloseHandle(process);
        return ok ? start : 0;
    }

    private static string ProgramPath(uint pid)
    {
        nint process = Native.OpenProcess(QueryLimitedInformation, false, pid);
        if (process == 0) return "";
        char* buffer = stackalloc char[1024];
        uint size = 1024;
        string path = Native.QueryFullProcessImageName(process, 0, buffer, ref size) ? new string(buffer, 0, (int)size) : "";
        Native.CloseHandle(process);
        return path;
    }

    private static bool IsElevated(uint pid)
    {
        nint process = Native.OpenProcess(QueryLimitedInformation, false, pid);
        if (process == 0) return true;
        int elevated = 0;
        // A normal program may not open the token of an elevated one, which is an answer in itself.
        bool ok = Native.OpenProcessToken(process, 0x8, out nint token);
        if (ok)
        {
            ok = Native.GetTokenInformation(token, 20, &elevated, sizeof(int), out _);
            Native.CloseHandle(token);
        }
        Native.CloseHandle(process);
        return !ok || elevated != 0;
    }
}
