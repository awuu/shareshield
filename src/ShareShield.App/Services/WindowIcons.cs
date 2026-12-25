using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ShareShield.Capture;

namespace ShareShield.App.Services;

/// <summary>Icons and readable names of programs. Safe to call from a background thread.</summary>
public static unsafe class WindowIcons
{
    private static readonly Dictionary<string, string> s_names = new(StringComparer.OrdinalIgnoreCase);

    public static ImageSource? Icon(WindowInfo window)
    {
        nint hwnd = window.Key.Handle;
        // The window's own icon first. A program that does not answer in time gets its file icon.
        foreach (nuint kind in new nuint[] { 2, 1, 0 })
            if (Win32.SendMessageTimeout(hwnd, 0x7F, kind, 0, 2, 40, out nint icon) != 0 && icon != 0 && ToImage(icon) is { } image) return image;
        foreach (int index in new[] { -34, -14 })
            if (Win32.GetClassLongPtr(hwnd, index) is var icon and not 0 && ToImage(icon) is { } image) return image;

        if (window.ProgramPath.Length == 0) return null;
        var info = new Win32.FileInfo();
        if (Win32.SHGetFileInfo(window.ProgramPath, 0, ref info, sizeof(Win32.FileInfo), 0x100) == 0 || info.Icon == 0) return null;
        var file = ToImage(info.Icon);
        Win32.DestroyIcon(info.Icon);
        return file;
    }

    /// <summary>The product's own description, for example "Google Chrome" instead of "chrome".</summary>
    public static string Name(WindowInfo window)
    {
        // Store apps share one host program, so its name would say nothing.
        if (window.ProgramName.Length == 0 || window.ProgramName.Equals("ApplicationFrameHost", StringComparison.OrdinalIgnoreCase)) return "";
        lock (s_names)
        {
            if (s_names.TryGetValue(window.ProgramPath, out var known)) return known;
            string name = window.ProgramName;
            try
            {
                if (FileVersionInfo.GetVersionInfo(window.ProgramPath).FileDescription?.Trim() is { Length: > 0 and < 40 } description) name = description;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            return s_names[window.ProgramPath] = name;
        }
    }

    private static BitmapSource? ToImage(nint icon)
    {
        try
        {
            var image = Imaging.CreateBitmapSourceFromHIcon(icon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            image.Freeze();
            return image;
        }
        catch (Exception e) when (e is COMException or ArgumentException) { return null; }
    }
}
