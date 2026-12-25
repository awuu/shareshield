namespace ShareShield.Core;

public enum LayoutMode { AsOnScreen, ActiveOnly }

public enum CurtainReason { None, Manual, SessionLocked, Suspended, GraphicsLost, CaptureFailed }

public sealed record Placement(WindowKey Key, PixelRect Bounds, bool IsPopup);

/// <summary>One picture of the stage. When the curtain is down there is nothing else in it.</summary>
public sealed record StageFrame(
    CurtainReason Curtain,
    PixelRect Canvas,
    double MaxScale,
    PixelRect HomeMonitor,
    IReadOnlyList<Placement> BottomToTop)
{
    public bool IsCurtainDown => Curtain != CurtainReason.None;
}

/// <summary>
/// Holds what the user put on the stage and turns a desktop snapshot into a stage frame.
/// A window can only get in through <see cref="Select"/>. Nothing else adds one.
/// </summary>
public sealed class StageModel
{
    private readonly List<WindowKey> _selected = [];
    private WindowKey? _lastActive;
    private PixelRect _lastCanvas;

    public IReadOnlyList<WindowKey> Selected => _selected;
    public LayoutMode Layout { get; set; }
    public CurtainReason Curtain { get; private set; }
    public bool IsCurtainDown => Curtain != CurtainReason.None;

    public bool Select(WindowKey key)
    {
        if (key.Handle == 0 || key.ProcessId == 0 || _selected.Contains(key)) return false;
        _selected.Add(key);
        return true;
    }

    public bool Deselect(WindowKey key)
    {
        if (_lastActive == key) _lastActive = null;
        return _selected.Remove(key);
    }

    public void Clear()
    {
        _selected.Clear();
        _lastActive = null;
    }

    /// <summary>Lowers the curtain. It stays down until <see cref="LiftCurtain"/>, whatever the cause.</summary>
    public void LowerCurtain(CurtainReason reason)
    {
        if (reason == CurtainReason.None) return;
        // A problem replaces the user's own reason, so the panel can explain what happened.
        if (Curtain is CurtainReason.None or CurtainReason.Manual) Curtain = reason;
    }

    public void LiftCurtain() => Curtain = CurtainReason.None;

    /// <summary>Forgets selected windows that no longer exist and returns them.</summary>
    public IReadOnlyList<WindowKey> DropClosed(DesktopSnapshot desktop)
    {
        List<WindowKey>? closed = null;
        for (int i = _selected.Count - 1; i >= 0; i--)
        {
            var key = _selected[i];
            if (Find(desktop, key) is not null) continue;
            (closed ??= []).Add(key);
            Deselect(key);
        }
        return closed ?? (IReadOnlyList<WindowKey>)[];
    }

    public StageFrame Compose(DesktopSnapshot desktop)
    {
        var drawable = desktop.Windows.Where(w => w.CanBeDrawn && _selected.Contains(w.Key)).ToList();
        TrackActiveWindow(desktop);

        if (Layout == LayoutMode.ActiveOnly)
        {
            var active = drawable.FirstOrDefault(w => w.Key == _lastActive) ?? drawable.FirstOrDefault();
            drawable = active is null ? [] : [active];
        }

        var canvas = CanvasFor(drawable, desktop.Monitors);
        var home = HomeMonitor(canvas, desktop.Monitors);
        double maxScale = Layout == LayoutMode.ActiveOnly ? 2 : 1;

        if (IsCurtainDown) return new StageFrame(Curtain, canvas, maxScale, home, []);

        var placements = new List<Placement>();
        for (int i = desktop.Windows.Count - 1; i >= 0; i--)
        {
            var window = desktop.Windows[i];
            if (drawable.Contains(window))
                placements.Add(new Placement(window.Key, window.Bounds, false));
            else if (!_selected.Contains(window.Key) &&
                     drawable.Any(owner => PopupRules.BelongsTo(window, owner, desktop.Foreground)))
                placements.Add(new Placement(window.Key, window.Bounds, true));
        }
        return new StageFrame(CurtainReason.None, canvas, maxScale, home, placements);
    }

    private void TrackActiveWindow(DesktopSnapshot desktop)
    {
        foreach (var key in _selected)
            if (key.Handle == desktop.Foreground && Find(desktop, key) is not null) _lastActive = key;
    }

    private PixelRect CanvasFor(List<DesktopWindow> drawable, IReadOnlyList<PixelRect> monitors)
    {
        PixelRect canvas = default;
        if (Layout == LayoutMode.ActiveOnly && drawable.Count == 1)
        {
            canvas = drawable[0].Bounds;
        }
        else
        {
            foreach (var monitor in monitors)
                if (drawable.Any(w => !w.Bounds.Intersect(monitor).IsEmpty)) canvas = canvas.Union(monitor);
        }

        // With nothing to show, keep the last area so the stage does not jump.
        if (canvas.IsEmpty) canvas = _lastCanvas;
        if (canvas.IsEmpty && monitors.Count > 0) canvas = monitors[0];
        return _lastCanvas = canvas;
    }

    private static PixelRect HomeMonitor(PixelRect canvas, IReadOnlyList<PixelRect> monitors) =>
        monitors.Count == 0 ? canvas : monitors.MaxBy(m => m.Intersect(canvas).Area);

    private static DesktopWindow? Find(DesktopSnapshot desktop, WindowKey key)
    {
        foreach (var window in desktop.Windows)
            if (window.Key == key) return window;
        return null;
    }
}
