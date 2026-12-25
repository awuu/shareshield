using System.Runtime.InteropServices;

namespace ShareShield.Capture;

/// <summary>The Win32 calls used by the capture layer. All of them only read other windows.</summary>
internal static unsafe partial class Native
{
    public const uint WS_POPUP = 0x80000000, WS_CAPTION = 0x00C00000, WS_THICKFRAME = 0x00040000, WS_SYSMENU = 0x00080000;
    public const uint WS_EX_TOOLWINDOW = 0x80, WS_EX_APPWINDOW = 0x40000, WS_EX_NOACTIVATE = 0x08000000, WS_EX_NOREDIRECTIONBITMAP = 0x00200000;
    public const int GWL_STYLE = -16, GWL_EXSTYLE = -20;
    public const uint GW_OWNER = 4, GA_ROOT = 2;
    public const uint WM_CLOSE = 0x10, WM_SIZE = 5, WM_SYSCOMMAND = 0x112, WM_DISPLAYCHANGE = 0x7E, WM_WINDOWPOSCHANGING = 0x46, WM_MOUSEACTIVATE = 0x21,
        WM_POWERBROADCAST = 0x218, WM_WTSSESSION_CHANGE = 0x2B1, WM_SETCURSOR = 0x20;
    public const uint SWP_NOSIZE = 1, SWP_NOMOVE = 2, SWP_NOZORDER = 4, SWP_NOACTIVATE = 0x10, SWP_SHOWWINDOW = 0x40, SWP_HIDEWINDOW = 0x80;
    public const nint HWND_BOTTOM = 1;

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    public struct POINT { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    public struct MSG { public nint Hwnd; public uint Message; public nuint WParam; public nint LParam; public uint Time; public POINT Point; public uint Private; }

    [StructLayout(LayoutKind.Sequential)]
    public struct WINDOWPOS { public nint Hwnd, InsertAfter; public int X, Y, Cx, Cy; public uint Flags; }

    [StructLayout(LayoutKind.Sequential)]
    public struct GUITHREADINFO { public uint Size, Flags; public nint Active, Focus, Capture, MenuOwner, MoveSize, Caret; public RECT CaretRect; }

    [StructLayout(LayoutKind.Sequential)]
    public struct WNDCLASSEXW
    {
        public uint Size, Style;
        public delegate* unmanaged<nint, uint, nuint, nint, nint> WndProc;
        public int ClsExtra, WndExtra;
        public nint Instance, Icon, Cursor, Background;
        public char* MenuName, ClassName;
        public nint IconSm;
    }

    [LibraryImport("user32")] [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool EnumWindows(delegate* unmanaged<nint, nint, int> callback, nint param);
    [LibraryImport("user32")] [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool EnumDisplayMonitors(nint dc, nint clip, delegate* unmanaged<nint, nint, RECT*, nint, int> callback, nint param);
    [LibraryImport("user32")] public static partial uint GetWindowThreadProcessId(nint hwnd, out uint processId);
    [LibraryImport("user32")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool IsWindow(nint hwnd);
    [LibraryImport("user32")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool IsWindowVisible(nint hwnd);
    [LibraryImport("user32")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool IsIconic(nint hwnd);
    [LibraryImport("user32")] public static partial int ShowWindowAsync(nint hwnd, int command);
    [LibraryImport("user32")] public static partial nint GetWindow(nint hwnd, uint command);
    [LibraryImport("user32")] public static partial nint GetAncestor(nint hwnd, uint flags);
    [LibraryImport("user32")] public static partial nint GetForegroundWindow();
    [LibraryImport("user32", EntryPoint = "GetWindowLongW")] public static partial int GetWindowLong(nint hwnd, int index);
    [LibraryImport("user32", EntryPoint = "GetClassNameW")] public static partial int GetClassName(nint hwnd, char* text, int max);
    [LibraryImport("user32", EntryPoint = "InternalGetWindowText")] public static partial int InternalGetWindowText(nint hwnd, char* text, int max);
    [LibraryImport("user32")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool GetWindowRect(nint hwnd, out RECT rect);
    [LibraryImport("user32")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool GetGUIThreadInfo(uint thread, ref GUITHREADINFO info);
    [LibraryImport("user32")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool GetWindowDisplayAffinity(nint hwnd, out uint affinity);
    [LibraryImport("dwmapi")] public static partial int DwmGetWindowAttribute(nint hwnd, uint attribute, void* value, int size);

    [LibraryImport("user32", EntryPoint = "RegisterClassExW")] public static partial ushort RegisterClassEx(in WNDCLASSEXW cls);
    [LibraryImport("user32", EntryPoint = "CreateWindowExW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint CreateWindowEx(uint exStyle, string cls, string title, uint style, int x, int y, int w, int h, nint parent, nint menu, nint instance, nint param);
    [LibraryImport("user32")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool DestroyWindow(nint hwnd);
    [LibraryImport("user32", EntryPoint = "DefWindowProcW")] public static partial nint DefWindowProc(nint hwnd, uint msg, nuint w, nint l);
    [LibraryImport("user32")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool SetWindowPos(nint hwnd, nint after, int x, int y, int cx, int cy, uint flags);
    [LibraryImport("user32", EntryPoint = "SetPropW", StringMarshalling = StringMarshalling.Utf16)] [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetProp(nint hwnd, string name, nint value);
    [LibraryImport("user32", EntryPoint = "LoadIconW")] public static partial nint LoadIcon(nint instance, nint id);
    [LibraryImport("user32", EntryPoint = "LoadCursorW")] public static partial nint LoadCursor(nint instance, nint id);
    [LibraryImport("user32", EntryPoint = "PeekMessageW")] [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool PeekMessage(out MSG msg, nint hwnd, uint min, uint max, uint remove);
    [LibraryImport("user32", EntryPoint = "DispatchMessageW")] public static partial nint DispatchMessage(in MSG msg);
    [LibraryImport("user32")] public static partial uint MsgWaitForMultipleObjectsEx(uint count, nint* handles, uint ms, uint mask, uint flags);
    [LibraryImport("kernel32", EntryPoint = "GetModuleHandleW")] public static partial nint GetModuleHandle(nint name);

    [LibraryImport("wtsapi32")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool WTSRegisterSessionNotification(nint hwnd, uint flags);
    [LibraryImport("wtsapi32")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool WTSUnRegisterSessionNotification(nint hwnd);

    [LibraryImport("kernel32", EntryPoint = "CreateWaitableTimerExW")] public static partial nint CreateWaitableTimerEx(nint attributes, nint name, uint flags, uint access);
    [LibraryImport("kernel32")] [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetWaitableTimer(nint timer, in long due, int period, nint routine, nint arg, [MarshalAs(UnmanagedType.Bool)] bool resume);
    [LibraryImport("kernel32")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool QueryUnbiasedInterruptTime(out ulong time);

    [LibraryImport("kernel32")] public static partial nint OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint pid);
    [LibraryImport("kernel32")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool CloseHandle(nint handle);
    [LibraryImport("kernel32")] [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetProcessTimes(nint process, out long creation, out long exit, out long kernel, out long user);
    [LibraryImport("kernel32", EntryPoint = "QueryFullProcessImageNameW")] [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool QueryFullProcessImageName(nint process, uint flags, char* name, ref uint size);
    [LibraryImport("advapi32")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool OpenProcessToken(nint process, uint access, out nint token);
    [LibraryImport("advapi32")] [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetTokenInformation(nint token, int cls, void* info, int size, out int needed);

    [LibraryImport("d3d11")] public static partial int CreateDirect3D11DeviceFromDXGIDevice(nint dxgiDevice, out nint inspectable);
}
