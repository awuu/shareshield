using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using ShareShield.Capture;
using ShareShield.Core;

namespace StageLab;

/// <summary>Checks how the real program behaves: shortcuts, interruptions, background work, scaling, crashes.</summary>
internal static unsafe class Checks
{
    private static string s_exe = "", s_shots = "";
    private static LanguagePack s_text = null!;

    public static int Run(Options o)
    {
        s_exe = o.Get("exe", "");
        s_shots = Directory.CreateDirectory(o.Get("out", "shots")).FullName;
        s_text = new LanguagePack("en", File.ReadAllText(Path.Combine(o.Get("locales", "src/ShareShield.App/Locales"), "en.json")));
        string only = o.Get("only", "");
        using var demo = new DemoDesktop();
        var checks = new (string Name, Action<DemoDesktop> Run)[]
        {
            ("curtain shortcut", CurtainShortcut), ("interruptions", Interruptions), ("menus", Menus), ("window states", WindowStates),
            ("keyboard", KeyboardUse), ("taken shortcuts", TakenShortcuts), ("background work", Background), ("single copy", SingleCopy), ("quit", Quit),
            ("start time", StartTime), ("crash", Crash), ("scaling", Scaling), ("live language", LiveLanguage),
        };
        int failed = 0;
        foreach (var (name, run) in checks)
        {
            if (only.Length > 0 && !only.Split(',').Contains(name)) continue;
            demo.Reset();
            try
            {
                run(demo);
                Console.WriteLine("ok      " + name);
            }
            catch (Exception e)
            {
                failed++;
                Console.WriteLine($"FAILED  {name}: {e.Message}\n        {e.StackTrace?.Split('\n').FirstOrDefault(l => l.Contains("Checks."))?.Trim()}");
            }
        }
        return failed == 0 ? 0 : 1;
    }

    private static AppDriver Start(bool background = false, string arguments = "", ThemeChoice theme = ThemeChoice.Light) =>
        new(s_exe, new AppSettings { Language = "en", RunInBackground = background, SeenIntroduction = true, Theme = theme }.ToJson(), arguments);

    private static nint OpenStage(AppDriver app, params string[] windows)
    {
        foreach (string window in windows) app.Switch(window);
        app.Click(s_text["panel.open"]);
        nint stage = app.Window("ShareShield Stage");
        UiTour.Wait(800);
        return stage;
    }

    private static void CurtainShortcut(DemoDesktop demo)
    {
        using var app = Start();
        nint stage = OpenStage(app, "Quarterly plan");
        using var viewer = new Viewer(stage);
        var delays = new List<double>();
        for (int i = 0; i < 6; i++)
        {
            UiTour.Expect(WaitForColor(viewer, 0x2E7D6B, true, 2000) is not null, "the chosen window is on the stage");
            long pressed = Stopwatch.GetTimestamp();
            Input.Press(Input.Win, Input.Alt, (byte)'C');
            var gone = WaitForColor(viewer, 0x2E7D6B, false, 2000);
            UiTour.Expect(gone is not null, "the shortcut hides the window");
            delays.Add((gone!.Value - Stopwatch.GetElapsedTime(0, pressed)).TotalMilliseconds);
            UiTour.Wait(400);
            Input.Press(Input.Win, Input.Alt, (byte)'C');
        }
        Console.WriteLine($"        key press to empty stage: {string.Join(", ", delays.Select(d => d.ToString("0")))} ms (computer busy)");
        UiTour.Expect(delays.Order().ElementAt(3) < 100, "the curtain hides everything in less than 100 ms");
        Input.Press(Input.Win, Input.Alt, (byte)'S');
        UiTour.Wait(500);
        UiTour.Expect(Input.GetForegroundWindow() == app.PanelHandle, "the panel shortcut brings the panel to the front");
    }

    private static void Interruptions(DemoDesktop demo)
    {
        foreach (var (message, value, notice) in new (uint, nuint, string)[] { (0x2B1, 7, "notice.locked"), (0x218, 4, "notice.suspended"), (0x218, 18, "notice.suspended") })
        {
            using var app = Start();
            nint stage = OpenStage(app, "Quarterly plan");
            using var viewer = new Viewer(stage);
            nint control = Input.HiddenWindow(app.Process.Id, "ShareShield.Control");
            UiTour.Expect(control != 0, "the hidden control window exists");
            Input.PostMessage(control, message, value, 0);
            app.Find(s_text[notice]);
            UiTour.Expect(WaitForColor(viewer, 0x2E7D6B, false, 1000) is not null, "the window is gone");
            app.Shot(Path.Combine(s_shots, $"state-{notice[7..]}.png"));
            UiTour.Wait(1500);
            UiTour.Expect(app.Has(s_text["panel.lift"]), "the curtain stays down by itself");
            app.Click(s_text["panel.lift"]);
            UiTour.Expect(WaitForColor(viewer, 0x2E7D6B, true, 2000) is not null, "lifting the curtain shows the window again");
        }
    }

    private static void Menus(DemoDesktop demo)
    {
        using var app = Start();
        nint stage = OpenStage(app, "Quarterly plan");
        using var viewer = new Viewer(stage);
        ContextMenu? menu = null;
        demo.Do("Quarterly plan", w =>
        {
            w.Activate();
            menu = new ContextMenu { PlacementTarget = w, Placement = System.Windows.Controls.Primitives.PlacementMode.Center, HasDropShadow = false, Template = Plain(0x7A3FC0) };
            menu.IsOpen = true;
        });
        Input.SetForegroundWindow(demo.Handle("Quarterly plan"));
        nint menuWindow = 0;
        demo.Do("Quarterly plan", _ => menuWindow = ((System.Windows.Interop.HwndSource)PresentationSource.FromVisual(menu!)).Handle);
        if (!CanCapture(menuWindow)) Console.WriteLine("        this Windows version cannot capture menus, so they stay off the stage");
        else UiTour.Expect(WaitForColor(viewer, 0x7A3FC0, true, 3000) is not null, "a menu of the chosen window is on the stage");
        AppDriver.Shot(stage, Path.Combine(s_shots, "stage-menu.png"));
        demo.Do("Quarterly plan", _ => menu!.IsOpen = false);
        UiTour.Expect(WaitForColor(viewer, 0x7A3FC0, false, 1000) is not null, "a closed menu leaves the stage");

        // The same menu over a window that is not on the stage must not appear.
        demo.Do("Mail", w =>
        {
            w.Activate();
            menu = new ContextMenu { PlacementTarget = w, Placement = System.Windows.Controls.Primitives.PlacementMode.Center, HasDropShadow = false, Template = Plain(0x7A3FC0) };
            menu.IsOpen = true;
        });
        Input.SetForegroundWindow(demo.Handle("Mail"));
        UiTour.Wait(700);
        UiTour.Expect(WaitForColor(viewer, 0x7A3FC0, true, 300) is null, "a menu of another window stays off the stage");
        demo.Do("Mail", _ => menu!.IsOpen = false);
    }

    private static bool CanCapture(nint hwnd)
    {
        try { using var viewer = new Viewer(hwnd); return true; }
        catch (Exception e) when (e is ArgumentException or System.Runtime.InteropServices.COMException) { return false; }
    }

    private static ControlTemplate Plain(uint rgb)
    {
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.BackgroundProperty, new SolidColorBrush(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb)));
        border.SetValue(FrameworkElement.WidthProperty, 180.0);
        border.SetValue(FrameworkElement.HeightProperty, 160.0);
        return new ControlTemplate(typeof(ContextMenu)) { VisualTree = border };
    }

    private static void WindowStates(DemoDesktop demo)
    {
        using var app = Start();
        nint stage = OpenStage(app, "Quarterly plan", "Travel guide");
        demo.Do("Mail", _ => Input.SetWindowDisplayAffinity(new System.Windows.Interop.WindowInteropHelper(_).Handle, 0x11));
        app.Switch("Mail");
        UiTour.Wait(1200);
        bool refused = app.Has(s_text["row.failed"]);
        UiTour.Expect(refused || app.Has(s_text["row.protected"]), "a protected window is explained");
        app.Shot(Path.Combine(s_shots, "state-protected.png"));
        demo.Do("Mail", _ => Input.SetWindowDisplayAffinity(new System.Windows.Interop.WindowInteropHelper(_).Handle, 0));
        if (refused)
        {
            // Some Windows versions refuse to capture it at all. Then the curtain must be down.
            UiTour.Expect(app.Has(s_text["panel.lift"]), "the curtain covers a stage with a window that failed");
            app.Switch("Mail");
            app.Click(s_text["panel.lift"]);
        }

        using var viewer = new Viewer(stage);
        UiTour.Expect(WaitForColor(viewer, 0x3B7C93, true, 2000) is not null, "both windows are on the stage");
        long started = Stopwatch.GetTimestamp();
        demo.Do("Travel guide", w => w.Hide());
        var gone = WaitForColor(viewer, 0x3B7C93, false, 2000);
        UiTour.Expect(gone is not null, "a hidden window leaves the stage");
        Console.WriteLine($"        hidden window left the stage after {(gone!.Value - Stopwatch.GetElapsedTime(0, started)).TotalMilliseconds:0} ms");
        demo.Do("Travel guide", w => w.Show());

        // Meeting apps may try to raise, move or minimise the window they share.
        Native.SetWindowPos(stage, 0, 50, 50, 300, 300, 0);
        Input.PostMessage(stage, 0x112, 0xF020, 0);
        UiTour.Wait(400);
        Native.GetWindowRect(stage, out var r);
        UiTour.Expect(r is { Left: 0, Top: 0 } && r.Right > 1000 && !Native.IsIconic(stage), $"the stage keeps its place and size: {r.Left},{r.Top},{r.Right},{r.Bottom} minimised {Native.IsIconic(stage)}");
        Native.ShowWindowAsync(stage, 6);
        UiTour.Wait(700);
        Native.GetWindowRect(stage, out r);
        UiTour.Expect(r is { Left: 0, Top: 0 } && r.Right > 1000 && !Native.IsIconic(stage), $"the stage comes back after being minimised: {r.Left},{r.Top},{r.Right},{r.Bottom} minimised {Native.IsIconic(stage)}");
        UiTour.Expect(WaitForColor(viewer, 0x2E7D6B, true, 2000) is not null, "the picture still arrives");
    }

    private static void KeyboardUse(DemoDesktop demo)
    {
        using var app = Start();
        app.Find("Mail");
        nint panel = app.PanelHandle;
        Input.Press(Input.Win, Input.Alt, (byte)'S');
        var reached = new List<string>();
        for (int i = 0; i < 12; i++)
        {
            Input.PressIn(panel, Input.Tab);
            UiTour.Wait(90);
            reached.Add(AutomationElement.FocusedElement.Current.Name);
        }
        foreach (string name in new[] { s_text["panel.settings"], s_text["panel.close"], "Mail", "Team chat", s_text["panel.open"] })
            UiTour.Expect(reached.Contains(name), $"Tab reaches '{name}' (reached: {string.Join(", ", reached.Distinct())})");
        for (int i = 0; i < 14 && AutomationElement.FocusedElement.Current.Name != "Mail"; i++) { Input.PressIn(panel, Input.Tab); UiTour.Wait(90); }
        app.Shot(Path.Combine(s_shots, "state-focus.png"));
        Input.PressIn(panel, Input.Space);
        for (int i = 0; i < 30 && !(app.IsOn("Mail") && AutomationElement.FocusedElement.Current.Name == "Mail"); i++) UiTour.Wait(100);
        UiTour.Expect(app.IsOn("Mail"), "Space puts the window on the stage");
        UiTour.Expect(AutomationElement.FocusedElement.Current.Name == "Mail", "focus follows the row, now on " + AutomationElement.FocusedElement.Current.Name);
        app.Click(s_text["panel.settings"]);
        UiTour.Wait(300);
        Input.PressIn(panel, Input.Escape);
        app.Find(s_text["panel.open"]);
    }

    private static void TakenShortcuts(DemoDesktop demo)
    {
        UiTour.Expect(Input.RegisterHotKey(0, 77, 9, 'S') != 0, "the test can take Win+Alt+S first");
        try
        {
            using var app = Start();
            app.Click(s_text["panel.settings"]);
            app.Find(s_text["settings.shortcut.fallback"].Replace("{wanted}", "Win + Alt + S").Replace("{used}", "Ctrl + Alt + Shift + S"));
            app.Shot(Path.Combine(s_shots, "state-shortcut-taken.png"));
            demo.Do("Mail", w => w.Activate());
            Input.Press(Input.Control, Input.Alt, Input.Shift, (byte)'S');
            UiTour.Wait(500);
            UiTour.Expect(Input.GetForegroundWindow() == app.PanelHandle, "the fallback shortcut works");

            // Record a new shortcut the way a person does.
            app.Click(s_text["settings.shortcut.panel"] + ": Ctrl + Alt + Shift + S");
            ((AutomationElement)app.Panel).FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, s_text["settings.shortcut.panel"] + ": " + s_text["settings.shortcut.press"])).SetFocus();
            Input.PressIn(app.PanelHandle, Input.Control, Input.Alt, (byte)'J');
            app.Find(s_text["settings.shortcut.panel"] + ": Ctrl + Alt + J");
            UiTour.Expect(app.Settings.Contains("\"key\": 74"), "the new shortcut is saved");
        }
        finally { Input.UnregisterHotKey(0, 77); }
    }

    private static object? RunValue => Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run", "ShareShield", null);

    private static void Background(DemoDesktop demo)
    {
        UiTour.Expect(RunValue is null, "autostart is off before the test");
        using (var app = Start(background: true, "--background"))
        {
            for (int i = 0; i < 150 && RunValue is null; i++) UiTour.Wait(100);
            UiTour.Wait(1500);
            UiTour.Expect(!Finder.WindowsOf(app.Process.Id).Any(w => w.Height > 200), "a background start shows no window");
            UiTour.Expect(RunValue is string run && run.EndsWith("\" --background") && run.Contains("ShareShield"), "autostart is registered");
            var before = app.Process.TotalProcessorTime;
            UiTour.Wait(3000);
            app.Process.Refresh();
            Console.WriteLine($"        idle in the background: {(app.Process.TotalProcessorTime - before).TotalMilliseconds / 30:0.00}% of one core");
            Input.Press(Input.Win, Input.Alt, (byte)'S');
            app.Find(s_text["panel.open"]);
            app.Click(s_text["panel.close"]);
            UiTour.Wait(500);
            UiTour.Expect(!app.Process.HasExited, "closing the panel keeps the program running");
            Input.Press(Input.Win, Input.Alt, (byte)'S');
            app.Click(s_text["panel.settings"]);
            app.Switch(s_text["settings.run"]);
            UiTour.Wait(400);
            UiTour.Expect(RunValue is null, "turning background work off removes autostart");
            UiTour.Expect(app.Close(), "now closing the panel ends the program");
        }
    }

    private static void SingleCopy(DemoDesktop demo)
    {
        using var app = Start();
        app.Find("Mail");
        demo.Do("Mail", w => w.Activate());
        using var second = app.Start();
        UiTour.Expect(second.WaitForExit(8000), "the second copy ends");
        for (int i = 0; i < 30 && Input.GetForegroundWindow() != app.PanelHandle; i++) UiTour.Wait(100);
        UiTour.Expect(Input.GetForegroundWindow() == app.PanelHandle, $"the first copy comes to the front, not window class '{Finder.ClassOf(Input.GetForegroundWindow())}'");
    }

    private static void Quit(DemoDesktop demo)
    {
        using var app = Start(background: true);
        app.Find("Mail");
        using var second = app.Start("--quit");
        UiTour.Expect(second.WaitForExit(10_000), "the quitting copy ends");
        // Only a copy called ShareShield.exe, as the installer leaves it, is waited for. The portable file closes a moment later.
        if (!Path.GetFileName(s_exe).Equals("ShareShield.exe", StringComparison.OrdinalIgnoreCase)) app.Process.WaitForExit(6000);
        UiTour.Expect(app.Process.HasExited && app.Process.ExitCode == 0, "the running copy closed normally");
        UiTour.Wait(200);
        UiTour.Expect(RunValue is not null, "closing keeps background work turned on");
        Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true)!.DeleteValue("ShareShield", false);
    }

    private static void StartTime(DemoDesktop demo)
    {
        for (int i = 0; i < 6; i++)
        {
            long started = Stopwatch.GetTimestamp();
            using var app = Start();
            nint panel = app.PanelHandle;
            double shown = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            app.Find(s_text["panel.open"], ControlType.Button, 20_000);
            double ready = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            app.Find("Quarterly plan", ControlType.CheckBox, 20_000);
            Console.WriteLine($"        window after {shown:0} ms, buttons after {ready:0} ms, list after {Stopwatch.GetElapsedTime(started).TotalMilliseconds:0} ms");
        }
    }

    private static void Crash(DemoDesktop demo)
    {
        using var app = Start();
        nint stage = OpenStage(app, "Quarterly plan");
        app.Process.Kill();
        app.Process.WaitForExit();
        UiTour.Wait(200);
        UiTour.Expect(Input.IsWindow(stage) == 0, "the stage closes when the program dies");
        using var again = app.Start();
        nint window = 0;
        for (int i = 0; i < 150 && window == 0 && !again.HasExited; i++)
        {
            UiTour.Wait(100);
            window = Finder.WindowsOf(again.Id).FirstOrDefault(w => w.Height > 200).Handle;
        }
        UiTour.Expect(window != 0, "the program starts again after a crash" + (again.HasExited ? $", exit code {again.ExitCode}" : ""));
        UiTour.Wait(800);
        try
        {
            var panel = AutomationElement.FromHandle(window);
            var row = panel.FindFirst(TreeScope.Descendants, new AndCondition(new PropertyCondition(AutomationElement.NameProperty, "Quarterly plan"),
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.CheckBox)));
            UiTour.Expect(((TogglePattern)row.GetCurrentPattern(TogglePattern.Pattern)).Current.ToggleState == ToggleState.Off, "nothing is chosen after a restart");
        }
        finally { if (!again.HasExited) again.Kill(); again.WaitForExit(); }
    }

    private static void Scaling(DemoDesktop demo)
    {
        using var app = Start();
        app.Find("Mail");
        app.Switch("Quarterly plan");
        UiTour.Wait(1000);
        int now = Input.GetDpiForWindow(app.PanelHandle);
        foreach (int dpi in new[] { 96, 120, 144 })
        {
            if (dpi != now) Input.ChangeDpi(app.PanelHandle, now, dpi);
            UiTour.Wait(900);
            app.Shot(Path.Combine(s_shots, $"scale-{dpi * 100 / 96}.png"));
            now = dpi;
        }
    }

    private static void LiveLanguage(DemoDesktop demo)
    {
        using var app = Start();
        app.Click(s_text["panel.settings"]);
        app.Choose("Русский");
        app.Find("Настройки");
        app.Choose("简体中文");
        app.Find("设置");
        app.Choose("English");
        app.Find(s_text["settings.title"]);
    }

    /// <summary>Waits until a colour appears or disappears and returns the time of that stage picture.</summary>
    private static TimeSpan? WaitForColor(Viewer viewer, uint rgb, bool present, int timeoutMs)
    {
        long end = Environment.TickCount64 + timeoutMs;
        bool? last = null;
        TimeSpan time = default;
        while (Environment.TickCount64 < end)
        {
            viewer.TryRead((p, stride, w, h) =>
            {
                int count = 0;
                for (int y = 0; y < h; y += 3) for (int x = 0; x < w; x += 3) if (Near(p[y * stride + x], rgb)) count++;
                last = count > 40;
                time = viewer.PictureTime;
            });
            if (last == present) return time;
            Thread.Sleep(2);
        }
        return null;
    }

    private static bool Near(uint a, uint b) =>
        Math.Abs((int)(a >> 16 & 255) - (int)(b >> 16 & 255)) < 6 && Math.Abs((int)(a >> 8 & 255) - (int)(b >> 8 & 255)) < 6 && Math.Abs((int)(a & 255) - (int)(b & 255)) < 6;
}
