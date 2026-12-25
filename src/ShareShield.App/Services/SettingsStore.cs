using System.Text.Json;

namespace ShareShield.App.Services;

/// <summary>
/// Reads and writes settings.json. The installed app keeps it in the user's profile,
/// the portable one next to its own file, so nothing is left behind.
/// </summary>
public sealed class SettingsStore
{
    private const string MarkerName = "installed.json";
    private readonly string _path;

    public SettingsStore()
    {
        string home = Path.GetDirectoryName(AppInfo.ExePath)!;
        string marker = Path.Combine(home, MarkerName);
        IsInstalled = File.Exists(marker);
        string profile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), AppInfo.Name);
        _path = Environment.GetEnvironmentVariable("SHARESHIELD_DATA") is { Length: > 0 } test ? Path.Combine(test, "settings.json")
            : IsInstalled || !CanWrite(home) ? Path.Combine(profile, "settings.json")
            : Path.Combine(home, "ShareShield.settings.json");

        Current = AppSettings.FromJson(TryRead(_path));
        // The language chosen in the installer.
        if (Current.Language is null && IsInstalled && ReadMarkerLanguage(marker) is { } language) Current = Current with { Language = language };
        if (!LanguagePack.IsSupported(Current.Language)) Current = Current with { Language = null };
    }

    public bool IsInstalled { get; }
    public AppSettings Current { get; private set; }
    public event Action<AppSettings, AppSettings>? Changed;

    public void Update(Func<AppSettings, AppSettings> change)
    {
        var old = Current;
        Current = change(old);
        if (Current == old) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            string temporary = _path + ".new";
            File.WriteAllText(temporary, Current.ToJson());
            File.Move(temporary, _path, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The change still applies until the app closes.
        }
        Changed?.Invoke(old, Current);
    }

    private static string? ReadMarkerLanguage(string marker)
    {
        try
        {
            return JsonDocument.Parse(TryRead(marker) ?? "{}").RootElement.TryGetProperty("language", out var l) && l.GetString() is { } code &&
                LanguagePack.IsSupported(code) ? code : null;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { return null; }
    }

    private static string? TryRead(string path)
    {
        try { return File.Exists(path) ? File.ReadAllText(path) : null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    private static bool CanWrite(string folder)
    {
        try
        {
            using var probe = new FileStream(Path.Combine(folder, Path.GetRandomFileName()), FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }
}
