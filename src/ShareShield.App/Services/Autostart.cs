using Microsoft.Win32;

namespace ShareShield.App.Services;

/// <summary>Starts the app with Windows through the user's Run key. Nothing else is registered.</summary>
public static class Autostart
{
    private const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public static void Apply(bool on)
    {
        using var run = Registry.CurrentUser.CreateSubKey(Key);
        if (on) run.SetValue(AppInfo.Name, $"\"{AppInfo.ExePath}\" --background");
        else run.DeleteValue(AppInfo.Name, throwOnMissingValue: false);
    }
}
