using System.Globalization;
using System.Windows;
using ShareShield.App.Services;
using ShareShield.App.Views;

namespace ShareShield.App;

public partial class App : Application
{
    private Mutex? _single;
    private EventWaitHandle? _show;
    private Shell? _shell;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // One copy per user session. A second start only shows the first one.
        string scope = Environment.GetEnvironmentVariable("SHARESHIELD_DATA") is { Length: > 0 } ? ".Test" : "";
        _show = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\ShareShield.Show" + scope);
        _single = new Mutex(true, @"Local\ShareShield.Single" + scope, out bool first);
        if (!first)
        {
            Win32.AllowSetForegroundWindow(-1); // Windows lets only the newest program come to the front.
            _show.Set();
            Shutdown();
            return;
        }

        var settings = new SettingsStore();
        Texts.Current.Use(settings.Current.Language ?? LanguagePack.Match(CultureInfo.InstalledUICulture.Name));
        Themes.Apply(settings.Current.Theme);

        if (!Environment.OSVersion.Version.IsAtLeast(10, 0, 19041) || !global::Windows.Graphics.Capture.GraphicsCaptureSession.IsSupported())
        {
            new UnsupportedWindow().ShowDialog();
            Shutdown();
            return;
        }

        _shell = new Shell(settings);
        ThreadPool.RegisterWaitForSingleObject(_show, (_, _) => Dispatcher.BeginInvoke(_shell.ShowPanel), null, Timeout.Infinite, false);
        if (!e.Args.Contains("--background") || settings.Current.RunInBackground != true) _shell.ShowPanel();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _shell?.Dispose();
        _single?.Dispose();
        _show?.Dispose();
        base.OnExit(e);
    }
}

internal static class VersionExtensions
{
    public static bool IsAtLeast(this Version v, int major, int minor, int build) => v >= new Version(major, minor, build);
}
