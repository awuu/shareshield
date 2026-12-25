namespace ShareShield.Core;

/// <summary>
/// Identifies one window for its whole life. Windows reuses handles, so a handle alone could later
/// point at somebody else's window. The process and its start time close that gap.
/// </summary>
public readonly record struct WindowKey(nint Handle, uint ProcessId, long ProcessStart);

/// <summary>Everything the rules need to know about a window at one moment.</summary>
public sealed record DesktopWindow(WindowKey Key, PixelRect Bounds)
{
    /// <summary>False when hidden, or when it lives on another virtual desktop.</summary>
    public bool IsVisible { get; init; } = true;
    public bool IsMinimized { get; init; }
    public uint ThreadId { get; init; }

    /// <summary>The window's owner handle, or zero.</summary>
    public nint Owner { get; init; }

    /// <summary>The top-level window whose menu is open on this window's thread, or zero.</summary>
    public nint MenuOwner { get; init; }

    public string ClassName { get; init; } = "";
    public bool HasPopupStyle { get; init; }
    public bool HasCaption { get; init; }
    public bool HasSizingBorder { get; init; }
    public bool ForcesTaskbarButton { get; init; }

    public bool CanBeDrawn => IsVisible && !IsMinimized && !Bounds.IsEmpty;
}

/// <summary>
/// The desktop as seen by the stage: the selected windows that still exist, and possible popups.
/// Windows are ordered from top to bottom.
/// </summary>
public sealed record DesktopSnapshot(
    IReadOnlyList<DesktopWindow> Windows,
    nint Foreground,
    IReadOnlyList<PixelRect> Monitors);
