using System.ComponentModel;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Markup;

namespace ShareShield.App.Services;

/// <summary>The current language. Changing it refreshes every bound text without a restart.</summary>
public sealed class Texts : INotifyPropertyChanged
{
    public static Texts Current { get; } = new();

    private LanguagePack _pack = Load("en");

    public event PropertyChangedEventHandler? PropertyChanged;

    public string this[string key] => _pack[key];
    public string Code => _pack.Code;
    public CultureInfo Culture => CultureInfo.GetCultureInfo(_pack.Code);

    public string Count(string key, int n) => _pack.Count(key, n);
    public string Format(string key, string name, string value) => _pack.Format(key, name, value);

    public void Use(string code)
    {
        if (code == _pack.Code) return;
        _pack = Load(LanguagePack.IsSupported(code) ? code : "en");
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(Binding.IndexerName));
    }

    private static LanguagePack Load(string code)
    {
        using var stream = typeof(Texts).Assembly.GetManifestResourceStream(code + ".json")!;
        return new LanguagePack(code, new StreamReader(stream).ReadToEnd());
    }
}

/// <summary>Use in XAML: <c>{s:T panel.title}</c>.</summary>
[MarkupExtensionReturnType(typeof(object))]
public sealed class T(string key) : MarkupExtension
{
    public override object ProvideValue(IServiceProvider services) =>
        new Binding($"[{key}]") { Source = Texts.Current, Mode = BindingMode.OneWay }.ProvideValue(services);
}
