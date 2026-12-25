using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using ShareShield.Core;

namespace StageLab;

/// <summary>Drives the finished program for the leak test and the long run: switches through its panel, curtain through its shortcut.</summary>
internal sealed partial class ExeHost : IStageHost
{
    private const int CurtainShortcut = 2;
    private readonly AppDriver _app;
    private readonly BlockingCollection<Action> _work = [];
    private readonly Thread _worker;

    public ExeHost(string exe, IReadOnlyCollection<LabWindow> chosen)
    {
        _app = new AppDriver(exe, new AppSettings { Language = "en", RunInBackground = false, SeenIntroduction = true }.ToJson());
        // The panel is used from another thread, so the test windows keep answering.
        _worker = new Thread(() =>
        {
            foreach (var work in _work.GetConsumingEnumerable())
                try { work(); }
                catch (Exception e) { Console.WriteLine("Panel: " + e.Message.Split('.')[0]); }
        }) { IsBackground = true };
        _worker.Start();
        foreach (var window in chosen) Select(window);
        _work.Add(() => _app.Click("Open stage"));
        for (int i = 0; i < 1600 && StageHandle == 0; i++) LabWindow.Pump(25);
        LabWindow.Pump(500);
    }

    public Process Process => _app.Process;
    public nint StageHandle => Finder.WindowsOf(_app.Process.Id).FirstOrDefault(w => w.Title == "ShareShield Stage").Handle;
    public bool CanSelect => _work.Count == 0;
    public void Select(LabWindow window) => Switch(window, true);
    public void Deselect(LabWindow window) => Switch(window, false);

    private void Switch(LabWindow window, bool on)
    {
        string title = Finder.TitleOf(window.Handle);
        _work.Add(() => { if (_app.IsOn(title) != on) _app.Switch(title); });
    }

    public void Curtain(bool down)
    {
        // The same message Windows sends for the shortcut. Real key presses would disturb whoever uses the computer.
        foreach (ProcessThread thread in _app.Process.Threads) PostThreadMessage(thread.Id, 0x312, CurtainShortcut, 0);
    }

    public void MinimisePanel() => _work.Add(() => _app.Click("Minimise"));
    public void SwitchLayout(LayoutMode layout) { }
    public void LoseGraphics() { }
    public void BreakCapture() { }
    public bool CanLoseGraphics => false;
    public bool CurtainIsToggle => true;
    public string Describe() => $"program running: {!_app.Process.HasExited}, stage window: {StageHandle}";

    public void Dispose()
    {
        _work.CompleteAdding();
        _app.Dispose();
    }

    [LibraryImport("user32", EntryPoint = "PostThreadMessageW")] private static partial int PostThreadMessage(int thread, uint msg, nint w, nint l);
}
