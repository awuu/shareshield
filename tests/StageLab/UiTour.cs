using System.Windows;
using System.Windows.Threading;
using ShareShield.Capture;
using ShareShield.Core;

namespace StageLab;

/// <summary>Opens the real program next to sample windows, walks through it and saves a picture of every view.</summary>
internal static class UiTour
{
    public static int Run(Options o)
    {
        string exe = o.Get("exe", ""), folder = Directory.CreateDirectory(o.Get("out", "shots")).FullName;
        string[] languages = o.Get("languages", "pl").Split(',');
        var themes = o.Get("themes", "Light").Split(',').Select(Enum.Parse<ThemeChoice>).ToArray();
        int failures = 0;

        using var demo = new DemoDesktop();
        foreach (string language in languages)
        foreach (var theme in themes)
        {
            var text = new LanguagePack(language, File.ReadAllText(Path.Combine(o.Get("locales", "src/ShareShield.App/Locales"), language + ".json")));
            string name = Path.Combine(folder, $"{language}-{theme.ToString().ToLowerInvariant()}-");
            try
            {
                if (o.Get("part", "all") is "all" or "welcome") Welcome(exe, name, theme, text);
                if (o.Get("part", "all") is "all" or "panel") Panel(exe, name, theme, text, demo);
                Console.WriteLine($"{language} {theme}: done");
            }
            catch (Exception e)
            {
                failures++;
                Console.WriteLine($"{language} {theme}: {e.GetType().Name}: {e.Message}\n{e.StackTrace}");
            }
        }
        return failures == 0 ? 0 : 1;
    }

    private static void Welcome(string exe, string name, ThemeChoice theme, LanguagePack text)
    {
        using var app = new AppDriver(exe, new AppSettings { Theme = theme }.ToJson());
        app.Choose(LanguagePack.All.First(l => l.Code == text.Code).NativeName);
        app.Find(text["welcome.language"]);
        app.Shot(name + "1-language.png");
        app.Click(text["welcome.continue"]);
        app.Find(text["welcome.background.yes"]);
        app.Shot(name + "2-background.png");
        app.Click(text["welcome.background.no"]);
        app.Find(text["welcome.start"]);
        app.Shot(name + "3-idea.png");
        app.Click(text["welcome.start"]);
        app.Find(text["panel.open"]);
        Expect(app.Settings.Contains("\"runInBackground\": false"), "the answer about background work is saved");
        Expect(app.Close(), "the program ends when its window is closed");
    }

    private static void Panel(string exe, string name, ThemeChoice theme, LanguagePack text, DemoDesktop demo)
    {
        demo.Reset();
        using var app = new AppDriver(exe, new AppSettings { Language = text.Code, RunInBackground = false, SeenIntroduction = true, Theme = theme }.ToJson());
        app.Find("Mail");
        Expect(!app.IsOn("Mail") && !app.IsOn("Quarterly plan"), "nothing is on the stage at first");
        app.Shot(name + "4-empty.png");
        app.Switch("Quarterly plan");
        app.Switch("Travel guide");
        Wait(1200);
        app.Shot(name + "5-chosen.png");
        app.Click(text["panel.open"]);
        nint stage = app.Window("ShareShield Stage");
        Wait(900);
        app.Shot(name + "6-open.png");
        AppDriver.Shot(stage, name + "7-stage.png");
        AppDriver.Shot(app.PillHandle, name + "8-pill.png");
        app.Click(text["panel.curtain"]);
        Wait(700);
        app.Shot(name + "9-curtain.png");
        AppDriver.Shot(stage, name + "10-stage-curtain.png");
        AppDriver.Shot(app.PillHandle, name + "11-pill-curtain.png");
        app.Click(text["panel.lift"]);
        demo.Minimise("Travel guide");
        Wait(1200);
        app.Shot(name + "12-minimised.png");
        demo.Restore("Travel guide");
        app.Click(text["panel.settings"]);
        Wait(700);
        app.Shot(name + "13-settings.png");
        Scroll(app, 50);
        app.Shot(name + "14-settings-middle.png");
        Scroll(app, 100);
        app.Shot(name + "15-settings-end.png");
        app.Click(text["settings.back"]);
        app.Click(text["panel.end"]);
        Wait(500);
        Expect(app.Close(), "the program ends when its window is closed");
    }

    private static void Scroll(AppDriver app, double percent)
    {
        var viewer = app.Panel.FindFirst(System.Windows.Automation.TreeScope.Descendants,
            new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.IsScrollPatternAvailableProperty, true));
        ((System.Windows.Automation.ScrollPattern)viewer.GetCurrentPattern(System.Windows.Automation.ScrollPattern.Pattern))
            .SetScrollPercent(System.Windows.Automation.ScrollPattern.NoScroll, percent);
        Wait(300);
    }

    public static void Wait(int ms) => Thread.Sleep(ms);

    public static void Expect(bool condition, string what)
    {
        if (!condition) throw new InvalidOperationException("Expected: " + what);
    }
}

/// <summary>The sample windows on their own interface thread.</summary>
internal sealed class DemoDesktop : IDisposable
{
    private readonly Thread _thread;
    private readonly Dictionary<string, Window> _windows = [];
    private Dispatcher _dispatcher = null!;

    public DemoDesktop()
    {
        using var ready = new ManualResetEventSlim();
        _thread = new Thread(() =>
        {
            _dispatcher = Dispatcher.CurrentDispatcher;
            var area = SystemParameters.WorkArea;
            Add(DemoWindows.Mail(), area.Width - 620, 60);
            Add(DemoWindows.Slides(), 70, 70);
            Add(DemoWindows.Browser(), 560, 330);
            Add(DemoWindows.Chat(), area.Width - 470, area.Height - 560);
            ready.Set();
            Dispatcher.Run();
        });
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        ready.Wait();
    }

    public void Minimise(string title) => Do(title, w => w.WindowState = WindowState.Minimized);
    public void Restore(string title) => Do(title, w => w.WindowState = WindowState.Normal);
    public void Reset() { foreach (string title in _windows.Keys) Restore(title); }
    public nint Handle(string title) => _dispatcher.Invoke(() => new System.Windows.Interop.WindowInteropHelper(_windows[title]).Handle);
    public void Do(string title, Action<Window> action) => _dispatcher.Invoke(() => action(_windows[title]));

    public void Dispose()
    {
        _dispatcher.InvokeShutdown();
        _thread.Join(3000);
    }

    private void Add(Window window, double x, double y)
    {
        (window.Left, window.Top) = (x, y);
        window.Show();
        _windows[window.Title] = window;
    }
}
