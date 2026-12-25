using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ShareShield.Core;

public sealed record Language(string Code, string NativeName)
{
    /// <summary>Screen readers announce list items with this text.</summary>
    public override string ToString() => NativeName;
}

/// <summary>Texts of one language.</summary>
public sealed partial class LanguagePack
{
    public static readonly IReadOnlyList<Language> All =
        [new("en", "English"), new("pl", "Polski"), new("zh-CN", "简体中文"), new("ru", "Русский")];

    private readonly Dictionary<string, string> _texts;

    public LanguagePack(string code, string json)
    {
        Code = code;
        _texts = JsonSerializer.Deserialize<Dictionary<string, string>>(json) ?? [];
        // Polish and Russian do not leave a one-letter word at the end of a line.
        if (code is "pl" or "ru")
            foreach (string key in _texts.Keys.ToList()) _texts[key] = ShortWord().Replace(_texts[key], "$1\u00A0");
    }

    public string Code { get; }
    public IReadOnlyCollection<string> Keys => _texts.Keys;

    public string this[string key] => _texts.TryGetValue(key, out var text) ? text : key;

    /// <summary>Picks the right plural form, for example "1 okno", "2 okna", "5 okien".</summary>
    public string Count(string key, int n)
    {
        string form = $"{key}.{PluralRules.Select(Code, n)}";
        return (_texts.TryGetValue(form, out var text) ? text : this[key + ".other"]).Replace("{n}", n.ToString());
    }

    public string Format(string key, string name, string value) => this[key].Replace("{" + name + "}", value);

    /// <summary>The closest supported language for a system culture such as "zh-Hans-SG" or "pl-PL".</summary>
    public static string Match(string? culture)
    {
        string prefix = (culture ?? "").Split('-', '_')[0].ToLowerInvariant();
        return All.FirstOrDefault(l => l.Code.Split('-')[0] == prefix)?.Code ?? "en";
    }

    [GeneratedRegex(@"(?<!\p{L})(\p{L}) ")]
    private static partial Regex ShortWord();

    public static bool IsSupported(string? code) => All.Any(l => l.Code == code);
}

/// <summary>Plural categories from the Unicode CLDR data that ships with Windows (icu.dll).</summary>
public static partial class PluralRules
{
    private static readonly ConcurrentDictionary<string, nint> s_rules = new();

    /// <summary>Returns "one", "few", "many" or "other".</summary>
    public static unsafe string Select(string language, int n)
    {
        nint rules = s_rules.GetOrAdd(language, static l =>
        {
            int status = 0;
            nint opened = Open(l.Replace('-', '_'), ref status);
            return status > 0 ? 0 : opened;
        });
        if (rules == 0) return n == 1 ? "one" : "other";
        int error = 0;
        char* buffer = stackalloc char[16];
        int length = SelectForm(rules, n, buffer, 16, ref error);
        return error > 0 ? "other" : new string(buffer, 0, length);
    }

    [LibraryImport("icu", EntryPoint = "uplrules_open", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint Open(string locale, ref int status);

    [LibraryImport("icu", EntryPoint = "uplrules_select")]
    private static unsafe partial int SelectForm(nint rules, double number, char* keyword, int capacity, ref int status);
}
