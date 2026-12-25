namespace ShareShield.Core;

/// <summary>
/// Decides whether a window is a menu or drop-down list that certainly belongs to a selected window.
/// Any doubt means no.
/// </summary>
public static class PopupRules
{
    public const string MenuClass = "#32768";
    public const string ComboListClass = "ComboLBox";

    public static bool BelongsTo(DesktopWindow popup, DesktopWindow owner, nint foreground)
    {
        if (popup.Key == owner.Key || !popup.CanBeDrawn || !owner.CanBeDrawn) return false;

        // Same process instance and same UI thread as the selected window.
        if (popup.Key.ProcessId != owner.Key.ProcessId || popup.Key.ProcessStart != owner.Key.ProcessStart) return false;
        if (popup.ThreadId != owner.ThreadId) return false;

        // Dialogs, tool palettes and ordinary windows have a frame. They are new windows: the user adds them.
        if (!popup.HasPopupStyle && popup.ClassName != ComboListClass) return false;
        if (popup.HasCaption || popup.HasSizingBorder || popup.ForcesTaskbarButton) return false;

        // A menu opens because someone is using the window. A bubble over an inactive window is a notification.
        if (foreground != owner.Key.Handle && foreground != popup.Key.Handle) return false;

        // It has to open from the window, not in a far corner of the screen like a toast does.
        if (popup.Bounds.Intersect(owner.Bounds.Inflate(2)).IsEmpty) return false;

        if (popup.ClassName is MenuClass or ComboListClass)
            return popup.Owner == owner.Key.Handle || (popup.Owner == 0 && popup.MenuOwner == owner.Key.Handle);

        return popup.Owner == owner.Key.Handle;
    }
}
