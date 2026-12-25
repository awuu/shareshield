using System.Text.RegularExpressions;
using ShareShield.Core;

namespace ShareShield.Core.Tests;

public partial class LanguageTests
{
    private static readonly string[] Forms = [".one", ".few", ".many", ".other"];

    private static string Folder()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder.FullName, "global.json"))) folder = folder.Parent!;
        return Path.Combine(folder.FullName, "src", "ShareShield.App");
    }

    private static LanguagePack Load(string code) => new(code, File.ReadAllText(Path.Combine(Folder(), "Locales", code + ".json")));

    private static bool IsPlural(string key) => key.StartsWith("status.count.");

    public static TheoryData<string> Codes() => [.. LanguagePack.All.Select(l => l.Code)];

    [Theory, MemberData(nameof(Codes))]
    public void Every_language_has_the_same_keys(string code)
    {
        var expected = Load("en").Keys.Where(k => !IsPlural(k)).Order();
        Assert.Equal(expected, Load(code).Keys.Where(k => !IsPlural(k)).Order());
    }

    [Theory, MemberData(nameof(Codes))]
    public void Texts_are_filled_in_and_keep_their_placeholders(string code)
    {
        var english = Load("en");
        var pack = Load(code);
        foreach (string key in pack.Keys.Where(k => !IsPlural(k)))
        {
            Assert.False(string.IsNullOrWhiteSpace(pack[key]), key);
            Assert.Equal(Placeholder().Matches(english[key]).Select(m => m.Value).Order(), Placeholder().Matches(pack[key]).Select(m => m.Value).Order());
        }
    }

    [Theory, MemberData(nameof(Codes))]
    public void Every_needed_plural_form_exists(string code)
    {
        var pack = Load(code);
        foreach (int n in Enumerable.Range(0, 200)) Assert.Contains($"status.count.{PluralRules.Select(code, n)}", pack.Keys);
    }

    [Theory]
    [InlineData("pl", 1, "1 okno")]
    [InlineData("pl", 2, "2 okna")]
    [InlineData("pl", 5, "5 okien")]
    [InlineData("pl", 12, "12 okien")]
    [InlineData("pl", 22, "22 okna")]
    [InlineData("ru", 1, "1 окно")]
    [InlineData("ru", 3, "3 окна")]
    [InlineData("ru", 11, "11 окон")]
    [InlineData("ru", 21, "21 окно")]
    [InlineData("en", 1, "1 window")]
    [InlineData("en", 0, "0 windows")]
    [InlineData("zh-CN", 1, "1 个窗口")]
    public void Plurals_follow_the_language(string code, int n, string expected) => Assert.Equal(expected, Load(code).Count("status.count", n));

    [Theory]
    [InlineData("pl-PL", "pl")]
    [InlineData("zh-Hans-SG", "zh-CN")]
    [InlineData("ru", "ru")]
    [InlineData("de-DE", "en")]
    [InlineData(null, "en")]
    public void System_language_is_suggested(string? culture, string expected) => Assert.Equal(expected, LanguagePack.Match(culture));

    [Fact]
    public void Every_text_used_in_the_app_exists()
    {
        var english = Load("en");
        var sources = Directory.EnumerateFiles(Folder(), "*.*", SearchOption.AllDirectories)
            .Where(f => (f.EndsWith(".xaml") || f.EndsWith(".cs")) && !f.Contains("obj") && !f.Contains("bin"));
        var used = sources.SelectMany(f => KeyInUse().Matches(File.ReadAllText(f)).Select(m => m.Groups[1].Value)).ToHashSet();
        Assert.Equal([], used.Where(k => !english.Keys.Contains(k) && !Forms.Any(form => english.Keys.Contains(k + form))).ToArray());
    }

    [GeneratedRegex(@"\{\w+\}")]
    private static partial Regex Placeholder();

    [GeneratedRegex("""["' ]((?:panel|status|row|guide|notice|curtain|pill|tray|settings(?!\.json)|welcome|unsupported)\.[a-z][A-Za-z.]*[A-Za-z])["'}]""")]
    private static partial Regex KeyInUse();
}

public class SettingsTests
{
    [Fact]
    public void Settings_survive_a_round_trip()
    {
        var settings = new AppSettings
        {
            Language = "pl", RunInBackground = true, Theme = ThemeChoice.Dark, Layout = LayoutMode.ActiveOnly, Background = 3,
            PanelShortcut = new(Shortcut.Control | Shortcut.Alt, 'P'), RememberPrograms = true, RememberedPrograms = ["slides"],
        };
        var copy = AppSettings.FromJson(settings.ToJson());
        Assert.Equal(settings.ToJson(), copy.ToJson());
        Assert.Equal(['P'], [(char)copy.PanelShortcut.Key]);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("{\"theme\":\"Purple\"}")]
    [InlineData("{\"panelShortcut\":{\"modifiers\":0,\"key\":0}}")]
    public void Damaged_file_gives_defaults(string json) => Assert.Equal(new AppSettings().ToJson(), AppSettings.FromJson(json).ToJson());

    [Fact]
    public void Programs_are_remembered_only_with_consent()
    {
        Assert.Empty(new AppSettings().Remember("slides").RememberedPrograms);
        var settings = new AppSettings { RememberPrograms = true }.Remember("slides").Remember("notes").Remember("SLIDES");
        Assert.Equal(["SLIDES", "notes"], settings.RememberedPrograms);
        Assert.Empty(AppSettings.FromJson((settings with { RememberPrograms = false }).ToJson()).RememberedPrograms);
    }
}
