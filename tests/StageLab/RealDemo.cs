using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media.Imaging;
using ShareShield.Core;

namespace StageLab;

/// <summary>
/// Records the pictures for the README with real programs: a spreadsheet, a browser, Notepad and a Windows notification.
/// It photographs a whole desktop, so it only runs on GitHub's empty computer and refuses to start anywhere else.
/// </summary>
internal static unsafe partial class RealDemo
{
    public static int Run(Options o)
    {
        if (Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT") != "github-hosted")
            throw new InvalidOperationException("This recording photographs the whole desktop and only runs on GitHub's computer.");
        string exe = o.Get("exe", ""), locales = o.Get("locales", "src/ShareShield.App/Locales");
        string folder = Directory.CreateDirectory(o.Get("out", "real")).FullName;

        nint sheet = Wait("soffice.bin", "Quarterly plan"), page = Wait("msedge", o.Get("page", "Lake District")), note = Wait("notepad", "Private");
        TurnOffDoNotDisturb();
        foreach (var p in Process.GetProcesses())
            if (p.MainWindowHandle is var other and not 0 && other != sheet && other != page && other != note) ShowWindow(other, Hidden);
        // The console of GitHub's agent belongs to a hidden host process.
        foreach (string console in new[] { "ConsoleWindowClass", "CASCADIA_HOSTING_WINDOW_CLASS" })
            for (nint h = 0; (h = FindWindowEx(0, h, console, null)) != 0;) ShowWindow(h, Hidden);
        Place(sheet, 24, 20, 800, 480);
        Place(page, 540, 170, 716, 480);
        Place(note, 330, 110, 430, 300);
        ShowWindow(note, Minimised);
        Thread.Sleep(1500);
        SaveDesktop(Path.Combine(folder, "desktop-before.png"));
        Notify();
        Thread.Sleep(3500);
        SaveDesktop(Path.Combine(folder, "notification-check.png"));
        Thread.Sleep(7000);

        foreach (string look in o.Get("looks", "en-Light,en-Dark,pl-Light,zh-CN-Light,ru-Light").Split(','))
        {
            int cut = look.LastIndexOf('-');
            string language = look[..cut];
            var theme = Enum.Parse<ThemeChoice>(look[(cut + 1)..]);
            var text = new LanguagePack(language, File.ReadAllText(Path.Combine(locales, language + ".json")));
            string name = Path.Combine(folder, look.ToLowerInvariant() + "-");
            using var app = new AppDriver(exe, new AppSettings { Language = language, RunInBackground = false, SeenIntroduction = true, Theme = theme }.ToJson(), only: "");
            app.Find(Finder.TitleOf(sheet));
            app.Switch(Finder.TitleOf(sheet));
            app.Switch(Finder.TitleOf(page));
            Thread.Sleep(1500);
            app.Shot(name + "chosen.png");
            app.Click(text["panel.open"]);
            nint stage = app.Window("ShareShield Stage");
            Thread.Sleep(1500);
            app.Shot(name + "open.png");
            AppDriver.Shot(stage, name + "stage.png");
            app.Click(text["panel.curtain"]);
            Thread.Sleep(900);
            app.Shot(name + "curtain.png");
            AppDriver.Shot(stage, name + "stage-curtain.png");
            app.Click(text["panel.lift"]);
            if (look == "en-Light")
            {
                ShowWindow(page, Minimised);
                Thread.Sleep(1500);
                app.Shot(name + "minimised.png");
                ShowWindow(page, Restored);
                Thread.Sleep(1200);
                app.Click("Minimise");
                Thread.Sleep(800);
                Record(stage, sheet, note, folder);
            }
            Console.WriteLine(look + ": done");
        }
        return 0;
    }

    private static void Record(nint stage, nint sheet, nint note, string folder)
    {
        using var right = new Viewer(stage);
        uint[] picture = Recording.Base();
        var frames = new List<(uint[], double)>();
        var steps = new Queue<(double At, Action Do)>(
        [
            (1.0, Notify),
            (4.2, () =>
            {
                ShowWindow(note, WithoutFocus);
                SetWindowPos(note, -1, 0, 0, 0, 0, 0x13); // To the front, without staying there for ever.
                SetWindowPos(note, -2, 0, 0, 0, 0, 0x13);
            }),
            (6.6, () => Input.Press(Input.Win, Input.Alt, (byte)'C')),
            (8.4, () => Input.Press(Input.Win, Input.Alt, (byte)'C')),
        ]);
        right.WaitAndRead((p, s, w, h) => Recording.Shrink(p, s, w, h, picture, Recording.Right));
        using var screen = new Screen();
        var shots = new HashSet<int>();
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed.TotalSeconds < 9.8)
        {
            double now = clock.Elapsed.TotalSeconds;
            while (steps.TryPeek(out var step) && step.At <= now) steps.Dequeue().Do();
            if (now is > 5.2 and < 6.3) Move(sheet, 24 + (int)(60 * Math.Sin((now - 5.2) / 1.1 * Math.PI)), 20);
            screen.Read((p, s, w, h) => Recording.Shrink(p, s, w, h, picture, Recording.Left));
            right.TryRead((p, s, w, h) => Recording.Shrink(p, s, w, h, picture, Recording.Right));
            frames.Add(((uint[])picture.Clone(), now));
            if (shots.Add((int)now)) Recording.SavePng(picture, Path.Combine(folder, $"demo-{(int)now}.png"));
            if ((int)now is 3 or 5 && shots.Add(100 + (int)now)) screen.Save(Path.Combine(folder, $"desktop-{(int)now}.png"));
            int rest = (int)(frames.Count * 100 - clock.ElapsedMilliseconds);
            if (rest > 0) Thread.Sleep(rest);
        }
        string file = Path.Combine(folder, "demo.gif");
        Gif.Save(file, frames, Recording.Width, Recording.Height);
        Console.WriteLine($"{frames.Count} pictures, {new FileInfo(file).Length / 1024} KB");
    }

    /// <summary>A real Windows notification. The sender name is registered by tests/real-demo.ps1.</summary>
    private static void Notify() => Process.Start(new ProcessStartInfo("powershell.exe",
        "-NoProfile -ExecutionPolicy Bypass -File tests\\notify.ps1") { UseShellExecute = false, CreateNoWindow = true });

    private static nint Wait(string process, string title)
    {
        for (int i = 0; i < 240; i++, Thread.Sleep(250))
            foreach (var p in Process.GetProcessesByName(process))
                foreach (var (hwnd, text, height) in Finder.WindowsOf(p.Id))
                    if (height > 100 && text.Contains(title)) { Console.WriteLine($"{process}: {text}"); return hwnd; }
        var there = Process.GetProcesses().Where(p => p.MainWindowHandle != 0).Select(p => $"{p.ProcessName}: {p.MainWindowTitle}");
        throw new TimeoutException($"No window '{title}' of {process}. There is: {string.Join(" | ", there)}");
    }

    /// <summary>A fresh Windows Server keeps notifications quiet. The switch is in Windows settings.</summary>
    private static void TurnOffDoNotDisturb()
    {
        Process.Start(new ProcessStartInfo("ms-settings:notifications") { UseShellExecute = true });
        var toggles = new PropertyCondition(AutomationElement.IsTogglePatternAvailableProperty, true);
        var seen = new SortedSet<string>();
        for (int i = 0; i < 20 && seen.Count == 0; i++)
        {
            Thread.Sleep(1000);
            foreach (AutomationElement top in AutomationElement.RootElement.FindAll(TreeScope.Children, new PropertyCondition(AutomationElement.NameProperty, "Settings")))
            foreach (AutomationElement button in top.FindAll(TreeScope.Descendants, toggles))
            {
                var toggle = (TogglePattern)button.GetCurrentPattern(TogglePattern.Pattern);
                seen.Add(button.Current.Name + "=" + toggle.Current.ToggleState);
                bool quiet = button.Current.Name.StartsWith("Do not disturb", StringComparison.OrdinalIgnoreCase);
                bool allowed = button.Current.Name.StartsWith("Notifications", StringComparison.OrdinalIgnoreCase);
                if (quiet && toggle.Current.ToggleState == ToggleState.On || allowed && toggle.Current.ToggleState == ToggleState.Off) toggle.Toggle();
            }
        }
        Console.WriteLine("Notification settings: " + string.Join(" | ", seen));
        Thread.Sleep(1000);
        foreach (var p in Process.GetProcessesByName("SystemSettings")) p.Kill();
    }

    private const int Hidden = 0, Minimised = 6, Restored = 9, WithoutFocus = 4;

    private static void Place(nint hwnd, int x, int y, int width, int height)
    {
        ShowWindow(hwnd, Restored);
        SetWindowPos(hwnd, 0, x, y, width, height, 0x40);
        SetForegroundWindow(hwnd);
        Thread.Sleep(400);
    }

    private static void Move(nint hwnd, int x, int y) => SetWindowPos(hwnd, 0, x, y, 0, 0, 0x15);

    private static void SaveDesktop(string file)
    {
        using var screen = new Screen();
        screen.Save(file);
    }

    private sealed class Screen : IDisposable
    {
        private readonly int _width = GetSystemMetrics(0), _height = GetSystemMetrics(1);
        private readonly nint _desktop = GetDC(0), _memory, _bitmap;
        private readonly uint* _pixels;

        public Screen()
        {
            _memory = CreateCompatibleDC(_desktop);
            int* header = stackalloc int[10];
            (header[0], header[1], header[2], header[3]) = (40, _width, -_height, 1 | 32 << 16);
            void* bits;
            _bitmap = CreateDIBSection(_desktop, header, 0, &bits, 0, 0);
            _pixels = (uint*)bits;
            SelectObject(_memory, _bitmap);
        }

        public void Read(Viewer.PixelReader read)
        {
            BitBlt(_memory, 0, 0, _width, _height, _desktop, 0, 0, 0x00CC0020 | 0x40000000);
            read(_pixels, _width, _width, _height);
        }

        public void Save(string file) => Read((p, stride, w, h) =>
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(w, h, 96, 96, System.Windows.Media.PixelFormats.Bgr32, null, (nint)p, stride * 4 * h, stride * 4)));
            using var stream = File.Create(file);
            encoder.Save(stream);
        });

        public void Dispose()
        {
            DeleteDC(_memory);
            DeleteObject(_bitmap);
            ReleaseDC(0, _desktop);
        }
    }

    [LibraryImport("user32")] private static partial int ShowWindow(nint hwnd, int command);
    [LibraryImport("user32", EntryPoint = "FindWindowExW", StringMarshalling = StringMarshalling.Utf16)] private static partial nint FindWindowEx(nint parent, nint after, string cls, string? title);
    [LibraryImport("user32")] private static partial int SetForegroundWindow(nint hwnd);
    [LibraryImport("user32")] private static partial int SetWindowPos(nint hwnd, nint after, int x, int y, int width, int height, uint flags);
    [LibraryImport("user32")] private static partial int GetSystemMetrics(int index);
    [LibraryImport("user32")] private static partial nint GetDC(nint hwnd);
    [LibraryImport("user32")] private static partial int ReleaseDC(nint hwnd, nint dc);
    [LibraryImport("gdi32")] private static partial nint CreateCompatibleDC(nint dc);
    [LibraryImport("gdi32")] private static partial nint CreateDIBSection(nint dc, int* header, uint usage, void** bits, nint section, uint offset);
    [LibraryImport("gdi32")] private static partial nint SelectObject(nint dc, nint obj);
    [LibraryImport("gdi32")] private static partial int BitBlt(nint to, int x, int y, int width, int height, nint from, int fx, int fy, uint operation);
    [LibraryImport("gdi32")] private static partial int DeleteDC(nint dc);
    [LibraryImport("gdi32")] private static partial int DeleteObject(nint obj);
}
