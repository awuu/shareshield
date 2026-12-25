using System.Runtime.InteropServices;

namespace ShareShield.App.Services;

/// <summary>Win32 calls used by the interface.</summary>
internal static unsafe partial class Win32
{
    [StructLayout(LayoutKind.Sequential)]
    public struct Message { public nint Hwnd; public uint Id; public nuint W; public nint L; public uint Time; public int X, Y; public uint Private; }

    [StructLayout(LayoutKind.Sequential)]
    public struct NotifyIcon
    {
        public uint Size;
        public nint Hwnd;
        public uint Id, Flags, Callback;
        public nint Icon;
        public fixed char Tip[128];
        public uint State, StateMask;
        public fixed char Info[256];
        public uint Version;
        public fixed char InfoTitle[64];
        public uint InfoFlags;
        public Guid Guid;
        public nint BalloonIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct FileInfo { public nint Icon; public int Index; public uint Attributes; public fixed char DisplayName[260]; public fixed char TypeName[80]; }

    [LibraryImport("user32")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool RegisterHotKey(nint hwnd, int id, uint modifiers, uint key);
    [LibraryImport("user32")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool UnregisterHotKey(nint hwnd, int id);
    [LibraryImport("user32", EntryPoint = "GetMessageW")] public static partial int GetMessage(out Message msg, nint hwnd, uint min, uint max);
    [LibraryImport("user32", EntryPoint = "PostThreadMessageW")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool PostThreadMessage(uint thread, uint msg, nuint w, nint l);
    [LibraryImport("kernel32")] public static partial uint GetCurrentThreadId();
    [LibraryImport("user32", EntryPoint = "RegisterWindowMessageW", StringMarshalling = StringMarshalling.Utf16)] public static partial uint RegisterWindowMessage(string name);
    [LibraryImport("shell32", EntryPoint = "Shell_NotifyIconW")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool ShellNotifyIcon(uint action, in NotifyIcon icon);
    [LibraryImport("shell32", EntryPoint = "SHGetFileInfoW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint SHGetFileInfo(string path, uint attributes, ref FileInfo info, int size, uint flags);
    [LibraryImport("user32", EntryPoint = "LoadImageW")] public static partial nint LoadImage(nint instance, nint name, uint type, int w, int h, uint flags);
    [LibraryImport("user32")] public static partial int GetSystemMetricsForDpi(int index, uint dpi);
    [LibraryImport("user32")] public static partial uint GetDpiForSystem();
    [LibraryImport("user32")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool DestroyIcon(nint icon);
    [LibraryImport("user32")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool SetForegroundWindow(nint hwnd);
    [LibraryImport("user32")] public static partial int AllowSetForegroundWindow(int pid);
    [LibraryImport("user32", EntryPoint = "SendMessageTimeoutW")] public static partial nint SendMessageTimeout(nint hwnd, uint msg, nuint w, nint l, uint flags, uint ms, out nint result);
    [LibraryImport("user32", EntryPoint = "GetClassLongPtrW")] public static partial nint GetClassLongPtr(nint hwnd, int index);
    [LibraryImport("user32", EntryPoint = "GetWindowLongW")] public static partial int GetWindowLong(nint hwnd, int index);
    [LibraryImport("user32", EntryPoint = "SetWindowLongW")] public static partial int SetWindowLong(nint hwnd, int index, int value);
    [LibraryImport("dwmapi")] public static partial int DwmSetWindowAttribute(nint hwnd, uint attribute, in int value, int size);
    [LibraryImport("kernel32")] public static partial nint GetModuleHandleW(nint name);
}
