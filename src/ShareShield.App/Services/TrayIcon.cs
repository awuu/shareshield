using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace ShareShield.App.Services;

/// <summary>The icon in the notification area.</summary>
public sealed unsafe class TrayIcon : IDisposable
{
    private const uint Callback = 0x8002, Add = 0, Modify = 1, Delete = 2;
    private readonly HwndSource _window;
    private readonly uint _taskbarCreated = Win32.RegisterWindowMessage("TaskbarCreated");
    private readonly nint _icon;
    private string _tip = AppInfo.Name;

    public TrayIcon()
    {
        _window = new HwndSource(new HwndSourceParameters("ShareShield.Tray") { WindowStyle = unchecked((int)0x80000000), Width = 0, Height = 0 });
        _window.AddHook(OnMessage);
        int size = Win32.GetSystemMetricsForDpi(49, Win32.GetDpiForSystem());
        _icon = Win32.LoadImage(Win32.GetModuleHandleW(0), 32512, 1, size, size, 0);
        Send(Add);
    }

    public event Action? Clicked;
    public event Action? MenuRequested;

    public void SetTip(string tip)
    {
        if (tip == _tip) return;
        _tip = tip;
        Send(Modify);
    }

    /// <summary>Brings the app forward, so its menu closes when the user clicks elsewhere.</summary>
    public void TakeFocus() => Win32.SetForegroundWindow(_window.Handle);

    public void Dispose()
    {
        Send(Delete);
        _window.Dispose();
        if (_icon != 0) Win32.DestroyIcon(_icon);
    }

    private void Send(uint action)
    {
        var data = new Win32.NotifyIcon { Size = (uint)sizeof(Win32.NotifyIcon), Hwnd = _window.Handle, Id = 1, Flags = 1 | 2 | 4, Callback = Callback, Icon = _icon };
        _tip.AsSpan(0, Math.Min(_tip.Length, 127)).CopyTo(MemoryMarshal.CreateSpan(ref data.Tip[0], 128));
        Win32.ShellNotifyIcon(action, data);
    }

    private nint OnMessage(nint hwnd, int msg, nint w, nint l, ref bool handled)
    {
        if (msg == Callback)
        {
            if (l == 0x202) Clicked?.Invoke();
            else if (l == 0x205) MenuRequested?.Invoke();
            handled = true;
        }
        else if (msg == _taskbarCreated)
        {
            Send(Add); // Explorer restarted.
        }
        return 0;
    }
}
