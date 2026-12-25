using System.Diagnostics;
using System.Windows.Automation;
using ShareShield.Capture;

namespace StageLab;

/// <summary>Starts the real program and uses it like a person with a screen reader: by names of controls.</summary>
internal sealed class AppDriver : IDisposable
{
    public const string PanelTitle = "ShareShield";
    private readonly string _exe;
    private readonly Dictionary<string, string> _environment;

    public AppDriver(string exe, string? settings, string arguments = "", string only = "StageLab")
    {
        _exe = Path.GetFullPath(exe);
        DataFolder = Path.Combine(Path.GetTempPath(), "StageLab-data-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(DataFolder);
        if (settings is not null) File.WriteAllText(Path.Combine(DataFolder, "settings.json"), settings);
        // Its own settings folder, and a window list limited to one program, normally this one.
        _environment = new() { ["SHARESHIELD_DATA"] = DataFolder, ["SHARESHIELD_ONLY"] = only };
        if (only.Length == 0) _environment.Remove("SHARESHIELD_ONLY");
        Process = Start(arguments);
    }

    public string DataFolder { get; }
    public Process Process { get; }
    public string Settings => File.ReadAllText(Path.Combine(DataFolder, "settings.json"));

    public Process Start(string arguments = "")
    {
        var start = new ProcessStartInfo(_exe, arguments) { UseShellExecute = false };
        foreach (var (name, value) in _environment) start.Environment[name] = value;
        return Process.Start(start)!;
    }

    public nint Window(string title, int timeoutMs = 10_000)
    {
        long end = Environment.TickCount64 + timeoutMs;
        while (Environment.TickCount64 < end)
        {
            if (Finder.WindowsOf(Process.Id).FirstOrDefault(w => w.Title == title).Handle is var hwnd and not 0) return hwnd;
            Thread.Sleep(30);
        }
        throw new TimeoutException($"No window '{title}'.");
    }
    public AutomationElement Panel => AutomationElement.FromHandle(PanelHandle);

    /// <summary>The pill has the same title, so the larger window is the panel.</summary>
    public nint PanelHandle
    {
        get
        {
            long end = Environment.TickCount64 + 15_000;
            while (Environment.TickCount64 < end)
            {
                foreach (var (hwnd, title, height) in Finder.WindowsOf(Process.Id))
                    if (title == PanelTitle && height > 200) return hwnd;
                Thread.Sleep(100);
            }
            throw new TimeoutException("The panel did not open.");
        }
    }

    public nint PillHandle => Finder.WindowsOf(Process.Id).FirstOrDefault(w => w.Title == PanelTitle && w.Height < 100).Handle;

    public AutomationElement Find(string name, ControlType? type = null, int timeoutMs = 15_000)
    {
        long end = Environment.TickCount64 + timeoutMs;
        Condition condition = new PropertyCondition(AutomationElement.NameProperty, name);
        if (type is not null) condition = new AndCondition(condition, new PropertyCondition(AutomationElement.ControlTypeProperty, type));
        do
        {
            if (Panel.FindFirst(TreeScope.Descendants, condition) is { } found) return found;
            Thread.Sleep(80);
        } while (Environment.TickCount64 < end);
        var there = Panel.FindAll(TreeScope.Descendants, Condition.TrueCondition).Cast<AutomationElement>().Select(e => e.Current.Name).Where(n => n.Length > 0).Distinct();
        throw new TimeoutException($"'{name}' is not in the panel. There is: {string.Join(" | ", there)}");
    }

    public bool Has(string name) => Panel.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, name)) is not null;
    public void Click(string name) => ((InvokePattern)Find(name, ControlType.Button).GetCurrentPattern(InvokePattern.Pattern)).Invoke();
    public void Switch(string name) => ((TogglePattern)Find(name, ControlType.CheckBox).GetCurrentPattern(TogglePattern.Pattern)).Toggle();
    public void Choose(string name) => ((SelectionItemPattern)Find(name, ControlType.ListItem).GetCurrentPattern(SelectionItemPattern.Pattern)).Select();
    public bool IsOn(string name) => ((TogglePattern)Find(name, ControlType.CheckBox).GetCurrentPattern(TogglePattern.Pattern)).Current.ToggleState == ToggleState.On;

    public void Shot(string file) => Shot(PanelHandle, file);

    public static void Shot(nint hwnd, string file)
    {
        using var viewer = new Viewer(hwnd);
        viewer.SavePng(file);
    }

    /// <summary>Closes the program the normal way and reports whether it really ended.</summary>
    public bool Close()
    {
        try { ((WindowPattern)Panel.GetCurrentPattern(WindowPattern.Pattern)).Close(); }
        catch (Exception e) when (e is TimeoutException or ElementNotAvailableException) { }
        return Process.WaitForExit(6000) && Process.ExitCode == 0;
    }

    public void Dispose()
    {
        if (!Process.HasExited) Process.Kill();
        Process.WaitForExit(3000);
        try { Directory.Delete(DataFolder, true); } catch (IOException) { }
    }
}
