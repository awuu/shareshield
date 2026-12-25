using System.Runtime.InteropServices;
using ShareShield.Core;

namespace ShareShield.Capture;

/// <summary>
/// The window people pick in their meeting app. It has no buttons, never takes focus
/// and always stays below every other window.
/// </summary>
internal sealed unsafe class StageWindow : IDisposable
{
    public const string Title = "ShareShield Stage";
    private const string StageClass = "ShareShield.Stage", ControlClass = "ShareShield.Control";
    private const uint PowerSuspend = 4, PowerResumeAutomatic = 18, PowerResume = 7;
    private const uint SessionLock = 7, ConsoleDisconnect = 2, RemoteDisconnect = 4;

    [ThreadStatic] private static StageWindow? t_current;
    private readonly nint _control;
    private bool _mayHide;

    /// <summary>Creates the hidden window that hears about sleep, screen lock and monitor changes.</summary>
    public StageWindow()
    {
        t_current = this;
        Register(StageClass);
        Register(ControlClass);
        _control = Native.CreateWindowEx(Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE, ControlClass, "", Native.WS_POPUP,
            0, 0, 0, 0, 0, 0, Native.GetModuleHandle(0), 0);
        Native.WTSRegisterSessionNotification(_control, 0);
    }

    public nint Handle { get; private set; }
    public PixelRect Bounds { get; private set; }

    public event Action<CurtainReason>? Interrupted;
    public event Action? CloseRequested;
    public event Action? DisplayChanged;

    public void Create(PixelRect bounds)
    {
        Bounds = bounds;
        _mayHide = false;
        Handle = Native.CreateWindowEx(Native.WS_EX_NOACTIVATE | Native.WS_EX_APPWINDOW | Native.WS_EX_NOREDIRECTIONBITMAP,
            StageClass, Title, Native.WS_POPUP | Native.WS_SYSMENU,
            bounds.X, bounds.Y, bounds.Width, bounds.Height, 0, 0, Native.GetModuleHandle(0), 0);
        if (Handle == 0) throw new InvalidOperationException("The stage window could not be created.");
        // A window as large as the monitor is not a full-screen game: keep the taskbar and notifications as they are.
        Native.SetProp(Handle, "NonRudeHWND", 1);
    }

    public void Show() => Native.SetWindowPos(Handle, Native.HWND_BOTTOM, 0, 0, 0, 0,
        Native.SWP_NOSIZE | Native.SWP_NOMOVE | Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);

    public void Move(PixelRect bounds)
    {
        Bounds = bounds;
        Native.SetWindowPos(Handle, Native.HWND_BOTTOM, bounds.X, bounds.Y, bounds.Width, bounds.Height, Native.SWP_NOACTIVATE);
    }

    public void Destroy()
    {
        if (Handle == 0) return;
        nint handle = Handle;
        Handle = 0;
        _mayHide = true;
        Native.DestroyWindow(handle);
    }

    public void Dispose()
    {
        Destroy();
        Native.WTSUnRegisterSessionNotification(_control);
        Native.DestroyWindow(_control);
        t_current = null;
    }

    private static void Register(string name)
    {
        fixed (char* p = name)
        {
            Native.RegisterClassEx(new Native.WNDCLASSEXW
            {
                Size = (uint)sizeof(Native.WNDCLASSEXW), WndProc = &WndProc, Instance = Native.GetModuleHandle(0),
                Cursor = Native.LoadCursor(0, 32512), ClassName = p,
                Icon = Native.LoadIcon(Native.GetModuleHandle(0), 32512),
            });
        }
    }

    [UnmanagedCallersOnly]
    private static nint WndProc(nint hwnd, uint msg, nuint w, nint l)
    {
        try
        {
            if (t_current is { } window && window.OnMessage(hwnd, msg, w, l) is { } result) return result;
        }
        catch (Exception e)
        {
            // An exception cannot cross into Windows. Ending the process also ends the stage.
            Environment.FailFast("ShareShield stage window failed.", e);
        }
        return Native.DefWindowProc(hwnd, msg, w, l);
    }

    private nint? OnMessage(nint hwnd, uint msg, nuint w, nint l)
    {
        if (hwnd == _control)
        {
            switch (msg)
            {
                case Native.WM_POWERBROADCAST when w is PowerSuspend or PowerResumeAutomatic or PowerResume:
                    Interrupted?.Invoke(CurtainReason.Suspended);
                    return 1;
                case Native.WM_WTSSESSION_CHANGE when w is SessionLock or ConsoleDisconnect or RemoteDisconnect:
                    Interrupted?.Invoke(CurtainReason.SessionLocked);
                    return 0;
                case Native.WM_DISPLAYCHANGE:
                    DisplayChanged?.Invoke();
                    return 0;
            }
            return null;
        }

        switch (msg)
        {
            case Native.WM_CLOSE:
                CloseRequested?.Invoke();
                return 0;
            // A minimised window sends no picture to the meeting, so the stage refuses to be minimised, moved or resized.
            case Native.WM_SYSCOMMAND when (w & 0xFFF0) is 0xF020 or 0xF010 or 0xF000 or 0xF030:
                return 0;
            case Native.WM_SIZE when w == 1:
                Native.ShowWindowAsync(hwnd, 4); // SW_SHOWNOACTIVATE
                return 0;
            case Native.WM_MOUSEACTIVATE:
                return 3; // MA_NOACTIVATE
            case Native.WM_WINDOWPOSCHANGING:
                var pos = (Native.WINDOWPOS*)l;
                pos->InsertAfter = Native.HWND_BOTTOM;
                pos->Flags = (pos->Flags & ~Native.SWP_NOZORDER) | Native.SWP_NOACTIVATE;
                // Meeting apps sometimes move the window they share. The stage stays where it is.
                if ((pos->Flags & Native.SWP_NOMOVE) == 0) { pos->X = Bounds.X; pos->Y = Bounds.Y; }
                if ((pos->Flags & Native.SWP_NOSIZE) == 0) { pos->Cx = Bounds.Width; pos->Cy = Bounds.Height; }
                if (!_mayHide) pos->Flags &= ~Native.SWP_HIDEWINDOW;
                return 0;
        }
        return null;
    }
}
