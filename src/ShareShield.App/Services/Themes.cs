using System.Windows;
using Microsoft.Win32;

namespace ShareShield.App.Services;

/// <summary>Switches between the light and dark colours, following Windows when asked to.</summary>
public static class Themes
{
    private static ResourceDictionary? s_colors;

    public static bool IsDark { get; private set; }
    public static event Action? Changed;

    public static void Apply(ThemeChoice choice)
    {
        bool dark = choice == ThemeChoice.Dark || (choice == ThemeChoice.System && WindowsUsesDark());
        if (s_colors is not null && dark == IsDark) return;
        IsDark = dark;
        var colors = new ResourceDictionary { Source = new Uri($"pack://application:,,,/Theme/{(dark ? "Dark" : "Light")}.xaml") };
        var all = Application.Current.Resources.MergedDictionaries;
        all.Add(colors);
        if (s_colors is not null) all.Remove(s_colors);
        s_colors = colors;
        Changed?.Invoke();
    }

    private static bool WindowsUsesDark() =>
        Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is 0;
}
