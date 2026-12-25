using System.Collections.Concurrent;
using System.Windows.Input;

namespace ShareShield.App.Services;

/// <summary>What happened when a shortcut was registered.</summary>
/// <param name="Wanted">The user's choice.</param>
/// <param name="Used">The one that works now, or null when both are taken.</param>
public sealed record HotkeyResult(Shortcut Wanted, Shortcut? Used)
{
    public bool IsFallback => Used is { } used && used != Wanted;
}

/// <summary>
/// Global shortcuts on their own thread. The curtain must not wait for a busy interface,
/// so its action runs right here.
/// </summary>
public sealed class Hotkeys : IDisposable
{
    private const uint HotkeyMessage = 0x312, WorkMessage = 0x8001, NoRepeat = 0x4000;
    private readonly Thread _thread;
    private readonly ConcurrentQueue<Action> _work = new();
    private readonly Action<int> _pressed;
    private uint _threadId;

    public Hotkeys(Action<int> pressed)
    {
        _pressed = pressed;
        using var ready = new ManualResetEventSlim();
        _thread = new Thread(() =>
        {
            _threadId = Win32.GetCurrentThreadId();
            Win32.PostThreadMessage(_threadId, WorkMessage, 0, 0); // Creates the message queue.
            ready.Set();
            while (Win32.GetMessage(out var msg, 0, 0, 0) > 0)
            {
                if (msg.Id == HotkeyMessage) _pressed((int)msg.W);
                else if (msg.Id == WorkMessage) while (_work.TryDequeue(out var work)) work();
            }
        }) { Name = "Shortcuts", IsBackground = true, Priority = ThreadPriority.AboveNormal };
        _thread.Start();
        ready.Wait();
    }

    /// <summary>Registers a shortcut, or its fallback when another program already owns it.</summary>
    public HotkeyResult Register(int id, Shortcut wanted, Shortcut fallback) => Run(() =>
    {
        Win32.UnregisterHotKey(0, id);
        if (Win32.RegisterHotKey(0, id, wanted.Modifiers | NoRepeat, wanted.Key)) return new HotkeyResult(wanted, wanted);
        if (fallback != wanted && Win32.RegisterHotKey(0, id, fallback.Modifiers | NoRepeat, fallback.Key)) return new HotkeyResult(wanted, fallback);
        return new HotkeyResult(wanted, null);
    });

    /// <summary>Frees the shortcuts while the user records a new one.</summary>
    public void Release(params int[] ids) => Run(() =>
    {
        foreach (int id in ids) Win32.UnregisterHotKey(0, id);
        return true;
    });

    public static string Describe(Shortcut s)
    {
        var parts = new List<string>();
        if ((s.Modifiers & Shortcut.Control) != 0) parts.Add("Ctrl");
        if ((s.Modifiers & Shortcut.Win) != 0) parts.Add("Win");
        if ((s.Modifiers & Shortcut.Alt) != 0) parts.Add("Alt");
        if ((s.Modifiers & Shortcut.Shift) != 0) parts.Add("Shift");
        parts.Add(s.Key is >= '0' and <= '9' or >= 'A' and <= 'Z' ? ((char)s.Key).ToString() : KeyInterop.KeyFromVirtualKey((int)s.Key).ToString());
        return string.Join(" + ", parts);
    }

    /// <summary>A shortcut needs a strong modifier, so typing never triggers it.</summary>
    public static Shortcut? FromKeys(ModifierKeys modifiers, Key key)
    {
        bool allowedKey = key is >= Key.A and <= Key.Z or >= Key.D0 and <= Key.D9 or >= Key.F1 and <= Key.F11;
        bool strong = (modifiers & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Windows)) != 0;
        // ModifierKeys has the same bits as the Win32 flags.
        return allowedKey && strong ? new Shortcut((uint)modifiers, (uint)KeyInterop.VirtualKeyFromKey(key)) : null;
    }

    public void Dispose()
    {
        Win32.PostThreadMessage(_threadId, 0x12, 0, 0);
        _thread.Join(1000);
    }

    private TResult Run<TResult>(Func<TResult> work)
    {
        var done = new TaskCompletionSource<TResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        _work.Enqueue(() => done.SetResult(work()));
        Win32.PostThreadMessage(_threadId, WorkMessage, 0, 0);
        return done.Task.GetAwaiter().GetResult();
    }
}
