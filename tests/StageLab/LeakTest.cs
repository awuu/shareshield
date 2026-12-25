using System.Diagnostics;
using System.Numerics;
using ShareShield.Capture;
using ShareShield.Core;

namespace StageLab;

/// <summary>What the leak test needs from ShareShield: the engine in this process, or the real program.</summary>
internal interface IStageHost : IDisposable
{
    nint StageHandle { get; }
    bool CanSelect { get; }
    void Select(LabWindow window);
    void Deselect(LabWindow window);
    void Curtain(bool down);
    void SwitchLayout(LayoutMode layout);
    void LoseGraphics();
    void BreakCapture();
    bool CanLoseGraphics { get; }

    /// <summary>The curtain of the finished program has one shortcut for both ways, so its state has to be read from the picture.</summary>
    bool CurtainIsToggle { get; }
    string Describe();
}

/// <summary>
/// The most important test. Chosen windows have calm colours, secret windows are pure magenta.
/// Everything moves, overlaps, opens and closes at random while a viewer checks every pixel of every stage picture.
/// </summary>
internal static unsafe class LeakTest
{
    private const uint Secret = 0xFF00FF;
    private static readonly uint[] Calm = [0x2E7D5B, 0x2A5CAA, 0xB07A1E, 0x5B6B2E];

    /// <summary>Where the test is, printed when it runs out of time.</summary>
    public static string Progress { get; private set; } = "";

    public static int Run(Options o)
    {
        int target = o.Get("frames", 10_000), seed = o.Get("seed", 1);
        bool sabotage = o.Has("sabotage");
        var random = new Random(seed);
        var screen = DesktopReader.Monitors()[0];
        var chosen = new List<(LabWindow Window, uint Color)>();
        var secrets = new List<LabWindow>();

        for (int i = 0; i < 3; i++) chosen.Add((LabWindow.Create($"Lab {i + 1}", Calm[i], Place(random, screen), frame: i == 1), Calm[i]));
        for (int i = 0; i < 3; i++) secrets.Add(LabWindow.Create($"Lab secret {i}", Secret, Place(random, screen)));

        using IStageHost host = o.Has("exe") ? new ExeHost(o.Get("exe", ""), [.. chosen.Select(c => c.Window)]) : new EngineHost(chosen.Select(c => c.Window), fast: true);
        if (sabotage) host.Select(secrets[0]);
        using var viewer = new Viewer(host.StageHandle);

        int frames = 0, leaked = 0, withContent = 0, actions = 0, reused = 0, curtains = 0, losses = 0, broken = 0;
        var oldHandles = new HashSet<nint>();
        TimeSpan? curtainAt = null;
        bool restarting = false, clothSeen = false;
        double slowestRestart = 0, slowest = 0;
        var curtainTimes = new List<double>();
        Load.Start();
        var clock = Stopwatch.StartNew();
        long lastFrame = 0, nextAction = 0, lastToggle = 0;

        void Check(uint* p, int stride, int w, int h)
        {
            frames++;
            lastFrame = clock.ElapsedMilliseconds;
            var (secret, calm) = Count(p, stride, w, h);
            if (secret > 0 && leaked++ == 0) Console.WriteLine($"LEAK in frame {frames}: {secret} secret pixels, action {actions}, seed {seed}");
            if (calm > 0) withContent++;
            clothSeen = IsCloth(p, stride, w, h);
            if (curtainAt is not { } lowered || calm == 0) return;
            double late = (viewer.PictureTime - lowered).TotalMilliseconds;
            if (restarting) slowestRestart = Math.Max(slowestRestart, late);
            else slowest = Math.Max(slowest, late);
        }

        while (frames < target && !(sabotage && leaked > 0))
        {
            LabWindow.Pump(0);
            Progress = $"{frames} pictures, {actions} actions, last picture after {lastFrame} of {clock.ElapsedMilliseconds} ms, {losses} restarts, busy {Load.Percent():0}%";
            viewer.TryRead(Check);
            if (clock.ElapsedMilliseconds - lastFrame > 10_000) { Console.WriteLine($"The stage stopped giving pictures. {Progress}. {host.Describe()}, viewer ended: {viewer.HasEnded}"); return 1; }
            if (clock.ElapsedMilliseconds < nextAction) continue;
            nextAction = clock.ElapsedMilliseconds + random.Next(4, 40);
            actions++;

            // Something moves every time, so the stage keeps producing new pictures.
            Pick(random, secrets)?.MoveTo(Place(random, screen));
            if (chosen.Count > 0) chosen[random.Next(chosen.Count)].Window.MoveTo(Place(random, screen));

            int dice = random.Next(100);
            if (dice < 20) Pick(random, secrets)?.BringToTop();
            else if (dice < 40 && secrets.Count < 7) AddSecret(random, screen, secrets, chosen, oldHandles, ref reused);
            else if (dice < 55 && secrets.Count > 1) Remove(random, secrets, oldHandles);
            else if (dice < 62 && chosen.Count > 1)
            {
                // Close a chosen window and open a secret one at once, hoping for the same handle and place.
                var (gone, _) = chosen[random.Next(chosen.Count)];
                var place = gone.Bounds;
                chosen.RemoveAll(c => c.Window == gone);
                oldHandles.Add(gone.Handle);
                gone.Close();
                var secret = LabWindow.Create("Lab secret", Secret, place);
                if (oldHandles.Contains(secret.Handle)) reused++;
                secrets.Add(secret);
            }
            else if (dice < 70 && chosen.Count < 4 && host.CanSelect)
            {
                uint color = Calm.First(c => chosen.All(x => x.Color != c));
                var window = LabWindow.Create($"Lab new {actions}", color, Place(random, screen));
                chosen.Add((window, color));
                host.Select(window);
            }
            else if (dice < 76 && chosen.Count > 0) chosen[random.Next(chosen.Count)].Window.Minimise();
            else if (dice < 84) foreach (var c in chosen) c.Window.Restore();
            else if (dice < 87) host.SwitchLayout((LayoutMode)random.Next(2));
            else if (dice < 91 && curtainAt is null && !(host.CurtainIsToggle && clothSeen))
            {
                curtainAt = Now;
                restarting = false;
                slowest = 0;
                lastToggle = clock.ElapsedMilliseconds;
                host.Curtain(true);
                curtains++;
            }
            else if (dice < 97 && (Now - curtainAt)?.TotalMilliseconds > 300)
            {
                if (!restarting) curtainTimes.Add(slowest);
                curtainAt = null;
                lastToggle = clock.ElapsedMilliseconds;
                if (!host.CurtainIsToggle || clothSeen) host.Curtain(false);
            }
            else if (dice < 97 && host.CurtainIsToggle && curtainAt is null && clothSeen && clock.ElapsedMilliseconds - lastToggle > 1000)
            {
                // The program lowered the curtain by itself, for example because a window could not be captured.
                lastToggle = clock.ElapsedMilliseconds;
                host.Curtain(false);
            }
            else if (dice == 99 && random.Next(4) == 0 && curtainAt is null && host.CanLoseGraphics)
            {
                curtainAt = Now;
                restarting = true;
                host.LoseGraphics();
                losses++;
            }
            else if (dice == 98 && random.Next(2) == 0)
            {
                host.BreakCapture();
                broken++;
            }
            while (secrets.Count > 7) Remove(random, secrets, oldHandles);
        }

        curtainTimes.Sort();
        double Share(double part) => curtainTimes.Count == 0 ? 0 : curtainTimes[(int)((curtainTimes.Count - 1) * part)];
        Console.WriteLine($"Seed {seed}: {frames} pictures checked in {clock.Elapsed.TotalSeconds:0} s, {leaked} with secret pixels, {withContent} with chosen windows.");
        Console.WriteLine($"{actions} random actions, {reused} reused handles, {losses} graphics restarts, {broken} broken captures, {curtains} curtains, windows gone after: median {Share(0.5):0} ms, 95% under {Share(0.95):0} ms, slowest {Share(1):0} ms, after a graphics restart {slowestRestart:0} ms.");
        if (sabotage)
        {
            Console.WriteLine(leaked > 0 ? "OK: the test notices a leak made on purpose." : "NOT OK: the test is blind.");
            return leaked > 0 ? 0 : 1;
        }
        bool ok = leaked == 0 && withContent > frames / 5 && Share(0.95) < 100;
        Console.WriteLine(ok ? "OK" : "NOT OK");
        return ok ? 0 : 1;
    }

    private static void AddSecret(Random random, PixelRect screen, List<LabWindow> secrets, List<(LabWindow Window, uint Color)> chosen, HashSet<nint> old, ref int reused)
    {
        // Loose windows, dialogs owned by a chosen window, and bubbles without a frame like notifications.
        nint owner = random.Next(2) == 0 && chosen.Count > 0 ? chosen[random.Next(chosen.Count)].Window.Handle : 0;
        var secret = LabWindow.Create("Lab secret", Secret, Place(random, screen), owner: owner, frame: random.Next(2) == 0, topmost: random.Next(3) == 0);
        if (old.Contains(secret.Handle)) reused++;
        secrets.Add(secret);
    }

    private static void Remove(Random random, List<LabWindow> secrets, HashSet<nint> old)
    {
        var window = secrets[random.Next(secrets.Count)];
        secrets.Remove(window);
        old.Add(window.Handle);
        window.Close();
    }

    private static TimeSpan Now => Stopwatch.GetElapsedTime(0);

    private static LabWindow? Pick(Random random, List<LabWindow> from) => from.Count == 0 ? null : from[random.Next(from.Count)];

    private static PixelRect Place(Random random, PixelRect screen)
    {
        int w = random.Next(200, 900), h = random.Next(150, 700);
        return new(screen.X + random.Next(-100, screen.Width - 150), screen.Y + random.Next(-50, screen.Height - 100), w, h);
    }

    /// <summary>The closed curtain is red everywhere. The middle is left out because of its text.</summary>
    private static bool IsCloth(uint* p, int stride, int w, int h)
    {
        for (int y = 1; y < 8; y += 2)
        for (int x = 1; x < 8; x++)
        {
            uint c = p[(long)(h * y / 8) * stride + w * x / 8];
            uint r = c >> 16 & 255, g = c >> 8 & 255, b = c & 255;
            if (r < 90 || g * 2 > r || b * 2 > r) return false;
        }
        return true;
    }

    /// <summary>Counts secret-looking pixels (also blended ones) and pixels of chosen windows.</summary>
    private static (long Secret, long Calm) Count(uint* p, int stride, int w, int h)
    {
        var mask = new Vector<uint>(0x00C0C0C0);
        var magenta = new Vector<uint>(0x00C000C0);
        var rgb = new Vector<uint>(0x00FFFFFF);
        var colors = Calm.Select(c => new Vector<uint>(c)).ToArray();
        Vector<uint> secret = default, calm = default;
        int step = Vector<uint>.Count;
        for (int y = 0; y < h; y++)
        {
            uint* row = p + (long)y * stride;
            int x = 0;
            for (; x <= w - step; x += step)
            {
                var v = *(Vector<uint>*)(row + x);
                secret -= Vector.Equals(v & mask, magenta);
                var c = v & rgb;
                calm -= Vector.Equals(c, colors[0]) | Vector.Equals(c, colors[1]) | Vector.Equals(c, colors[2]) | Vector.Equals(c, colors[3]);
            }
            for (; x < w; x++) if ((row[x] & 0x00C0C0C0) == 0x00C000C0) secret -= Vector.Equals(magenta, magenta);
        }
        return (Vector.Sum(secret), Vector.Sum(calm));
    }
}

/// <summary>Runs the real engine inside the test program.</summary>
internal sealed class EngineHost : IStageHost
{
    private readonly StageEngine _engine = new();
    private int _stagesLost;

    public EngineHost(IEnumerable<LabWindow> chosen, bool fast)
    {
        _engine.StageLost += () => _stagesLost++;
        if (fast) _engine.TestIntervalMs = 1000.0 / 60;
        foreach (var window in chosen) Select(window);
        _engine.OpenStage();
        for (int i = 0; i < 200 && (StageHandle == 0 || Input.IsWindowVisible(StageHandle) == 0); i++) LabWindow.Pump(25);
        if (_engine.LastProblem is { } problem) Console.WriteLine(problem.Message);
    }

    public nint StageHandle => _engine.StageHandle;
    public bool CanSelect => true;
    public void Select(LabWindow window) => _engine.Select(window.Key);
    public void Deselect(LabWindow window) => _engine.Deselect(window.Key);
    public void Curtain(bool down) { if (down) _engine.LowerCurtain(); else _engine.LiftCurtain(); }
    public void SwitchLayout(LayoutMode layout) => _engine.SetLayout(layout);
    public void LoseGraphics() => _engine.SimulateGraphicsLoss();
    public void BreakCapture() => _engine.SimulateCaptureTrouble();
    public bool CanLoseGraphics => true;
    public bool CurtainIsToggle => false;
    public string Describe() => $"stage open: {_engine.Status.IsStageOpen}, window: {_engine.StageHandle}, curtain: {_engine.Status.Curtain}, chosen: {_engine.Status.Selected.Count}, failed: {_engine.Status.Failed.Count}, " +
        $"drawn: {_engine.FramesDrawn}, given up: {_stagesLost}, last problem: {_engine.LastProblem?.ToString() ?? "none"}";
    public void Dispose() => _engine.Dispose();
}
