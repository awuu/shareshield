using System.Text.Json;
using System.Text.Json.Serialization;

namespace ShareShield.Core;

public enum ThemeChoice { System, Light, Dark }

/// <summary>A keyboard shortcut: Win32 modifier flags and a virtual key code.</summary>
public readonly record struct Shortcut(uint Modifiers, uint Key)
{
    public const uint Alt = 1, Control = 2, Shift = 4, Win = 8;
    public bool IsEmpty => Key == 0;

    public static readonly Shortcut Panel = new(Win | Alt, 'S'), Curtain = new(Win | Alt, 'C');
    public static readonly Shortcut PanelFallback = new(Control | Alt | Shift, 'S'), CurtainFallback = new(Control | Alt | Shift, 'C');
}

/// <summary>User settings. Windows on the stage are deliberately not part of them.</summary>
public sealed record AppSettings
{
    public string? Language { get; init; }
    public bool? RunInBackground { get; init; }
    public bool SeenIntroduction { get; init; }
    public ThemeChoice Theme { get; init; }
    public LayoutMode Layout { get; init; }
    public int Background { get; init; }
    public Shortcut PanelShortcut { get; init; } = Shortcut.Panel;
    public Shortcut CurtainShortcut { get; init; } = Shortcut.Curtain;

    /// <summary>Off until the user agrees. Only program names are stored, never window titles.</summary>
    public bool RememberPrograms { get; init; }
    public IReadOnlyList<string> RememberedPrograms { get; init; } = [];

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
    };

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    /// <summary>A damaged file means default settings, not a crash.</summary>
    public static AppSettings FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new AppSettings();
        try
        {
            var s = JsonSerializer.Deserialize<AppSettings>(json, Json) ?? new AppSettings();
            return s with
            {
                RememberedPrograms = s.RememberPrograms ? s.RememberedPrograms ?? [] : [],
                Theme = Enum.IsDefined(s.Theme) ? s.Theme : ThemeChoice.System,
                Layout = Enum.IsDefined(s.Layout) ? s.Layout : LayoutMode.AsOnScreen,
                PanelShortcut = s.PanelShortcut.IsEmpty ? Shortcut.Panel : s.PanelShortcut,
                CurtainShortcut = s.CurtainShortcut.IsEmpty ? Shortcut.Curtain : s.CurtainShortcut,
            };
        }
        catch (Exception e) when (e is JsonException or NotSupportedException)
        {
            return new AppSettings();
        }
    }

    public AppSettings Remember(string program)
    {
        if (!RememberPrograms || program.Length == 0) return this;
        var rest = RememberedPrograms.Where(p => !p.Equals(program, StringComparison.OrdinalIgnoreCase));
        return this with { RememberedPrograms = [program, .. rest.Take(11)] };
    }
}
