using System.Collections.Concurrent;
using System.Diagnostics;
using ShareShield.Core;
using SharpGen.Runtime;

namespace ShareShield.Capture;

/// <summary>What the panel needs to show. A new copy is published after every change.</summary>
public sealed record EngineStatus(
    bool IsStageOpen,
    CurtainReason Curtain,
    IReadOnlyList<WindowKey> Selected,
    IReadOnlyCollection<WindowKey> Failed)
{
    public static readonly EngineStatus Empty = new(false, CurtainReason.None, [], []);
}

/// <summary>
/// Runs the stage on its own thread: reads the desktop, captures selected windows, applies the rules and draws.
/// Captures nothing unless the stage is open or somebody looks at the preview.
/// </summary>
public sealed unsafe class StageEngine : IDisposable
{
    private const double CurtainMs = 280;
    private const int MaxRecoveries = 5, MaxCaptureTroubles = 5, CaptureRetryMs = 100;

    private readonly Thread _thread;
    private readonly ConcurrentQueue<Action> _commands = new();
    private readonly AutoResetEvent _wake = new(false);
    private readonly Timer _watchdog;
    private readonly StageModel _model = new();
    private readonly FramePacer _pacer = new();
    private readonly Dictionary<WindowKey, WindowCapture> _captures = [];
    private readonly HashSet<WindowKey> _failed = [];
    private readonly HashSet<WindowKey> _missingMenus = [];
    private readonly Dictionary<WindowKey, (int Count, long Last)> _troubles = [];

    private volatile StageWindow _window = null!;
    private StageRenderer? _renderer;
    private StageLook _look = new(0xF4F9F9, 0xCB3F33, null);
    private EngineStatus _status = EngineStatus.Empty;
    private (int Width, int Height)? _previewSize;
    private bool _stageOpen, _previewSent, _dirty = true, _quit, _breakCapture;
    private bool _animate = true;
    private float _closed;
    private float _closedFrom;
    private long _curtainMoved;
    private int _recoveries;
    private long _lastTrouble;
    private long _heartbeat;
    private string _lastFrame = "";

    public StageEngine()
    {
        _thread = new Thread(Run) { Name = "Stage", IsBackground = true, Priority = ThreadPriority.AboveNormal };
        _thread.SetApartmentState(ApartmentState.MTA);
        _heartbeat = UnbiasedMs();
        _thread.Start();
        _watchdog = new Timer(_ => CheckHeartbeat(), null, 1000, 1000);
    }

    /// <summary>Raised on the stage thread.</summary>
    public event Action<EngineStatus>? StatusChanged;

    /// <summary>A small copy of the real stage. Raised on the stage thread.</summary>
    public event Action<Bitmap32>? PreviewReady;

    /// <summary>The graphics card could not be restarted, so the stage was closed. Raised on the stage thread.</summary>
    public event Action? StageLost;

    public EngineStatus Status => Volatile.Read(ref _status);
    public long FramesDrawn { get; private set; }
    public double LastRenderMs { get; private set; }

    public void Select(WindowKey key) => Post(() =>
    {
        _failed.Remove(key);
        _model.Select(key);
    });

    public void Deselect(WindowKey key) => Post(() =>
    {
        _model.Deselect(key);
        _failed.Remove(key);
    });

    public void OpenStage() => Post(() => _stageOpen = true);
    public void CloseStage() => Post(CloseStageNow);
    public void LowerCurtain() => Post(() => Lower(CurtainReason.Manual));
    public void LiftCurtain() => Post(Lift);
    public void ToggleCurtain() => Post(() => { if (_model.IsCurtainDown) Lift(); else Lower(CurtainReason.Manual); });
    public void SetLayout(LayoutMode layout) => Post(() => _model.Layout = layout);
    public void SetLook(StageLook look) => Post(() => _look = look);
    public void SetAnimation(bool on) => Post(() => _animate = on);

    /// <summary>Asks for preview pictures of this size, or stops them with null.</summary>
    public void SetPreview(int width, int height) => Post(() => { _previewSize = (width, height); _previewSent = false; });
    public void StopPreview() => Post(() => _previewSize = null);

    /// <summary>Waits until every earlier call has been handled and drawn.</summary>
    public Task Flush()
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Post(done.SetResult);
        return done.Task;
    }

    /// <summary>The last graphics or capture error, for tests and bug reports.</summary>
    public Exception? LastProblem { get; private set; }

    internal nint StageHandle => _window?.Handle ?? 0;
    internal double? TestIntervalMs { get; set; }
    internal void SimulateGraphicsLoss() => Post(() => RecoverGraphics());
    internal void SimulateCaptureTrouble() => Post(() => _breakCapture = true);

    public void Dispose()
    {
        _watchdog.Dispose();
        Post(() => _quit = true);
        _thread.Join(3000);
    }

    private bool IsActive => _stageOpen || _previewSize is not null;

    private void Post(Action command)
    {
        _commands.Enqueue(command);
        _wake.Set();
    }

    private void Run()
    {
        try
        {
            _window = new StageWindow();
            _window.Interrupted += OnInterrupted;
            _window.CloseRequested += CloseStageNow;
            _window.DisplayChanged += () => _dirty = true;
            Loop();
            CloseStageNow();
            StopCapturing();
            _window.Dispose();
        }
        catch (Exception e)
        {
            // Without this thread nobody guards the stage. Ending the process closes it.
            Environment.FailFast("ShareShield stage thread failed.", e);
        }
    }

    private void Loop()
    {
        nint timer = Native.CreateWaitableTimerEx(0, 0, 2, 0x1F0003);
        nint* handles = stackalloc nint[2] { _wake.SafeWaitHandle.DangerousGetHandle(), timer };
        long next = 0;
        while (!_quit)
        {
            Volatile.Write(ref _heartbeat, UnbiasedMs());
            while (Native.PeekMessage(out var msg, 0, 0, 0, 1)) Native.DispatchMessage(msg);

            bool commanded = false;
            while (_commands.TryDequeue(out var command))
            {
                command();
                commanded = _dirty = true;
            }

            if (!IsActive)
            {
                StopCapturing();
                PublishStatus();
                Native.MsgWaitForMultipleObjectsEx(1, handles, 1000, 0x4FF, 4);
                continue;
            }

            long now = Stopwatch.GetTimestamp();
            if (commanded || now >= next)
            {
                Tick();
                double interval = IsCurtainMoving ? 1000.0 / 60 : TestIntervalMs ?? _pacer.IntervalMs;
                next = Math.Max(next + (long)(interval * Stopwatch.Frequency / 1000), Stopwatch.GetTimestamp());
                PublishStatus();
            }

            long due = -Math.Max(1, (next - Stopwatch.GetTimestamp()) * 10_000_000 / Stopwatch.Frequency);
            Native.SetWaitableTimer(timer, due, 0, 0, 0, false);
            Native.MsgWaitForMultipleObjectsEx(2, handles, 1000, 0x4FF, 4);
        }
        Native.CloseHandle(timer);
    }

    private void Tick()
    {
        try
        {
            if (_renderer is null)
            {
                _renderer = CreateRenderer();
                _dirty = true;
            }
            if (_renderer.IsLost || _renderer.HasNewAdapter)
            {
                // The factory also goes stale after a monitor change. Both cases restart behind the curtain.
                RecoverGraphics();
                return;
            }
            Draw(_renderer);
            if (_recoveries > 0 && Environment.TickCount64 - _lastTrouble > 10_000) _recoveries = 0;
        }
        catch (Exception e) when (e is SharpGenException or System.Runtime.InteropServices.COMException or InvalidOperationException)
        {
            LastProblem = e;
            RecoverGraphics();
        }
    }

    private void Draw(StageRenderer renderer)
    {
        long start = Stopwatch.GetTimestamp();
        var desktop = DesktopReader.Read(_model.Selected);
        foreach (var key in _model.DropClosed(desktop))
        {
            _failed.Remove(key);
            _dirty = true;
        }

        var frame = _model.Compose(desktop);
        SyncCaptures(renderer, desktop, frame);
        if (_model.IsCurtainDown != frame.IsCurtainDown) frame = _model.Compose(desktop);

        bool changed = _dirty | IsCurtainMoving;
        _dirty = false;
        foreach (var (key, capture) in _captures.ToList())
        {
            var state = desktop.Windows.FirstOrDefault(w => w.Key == key);
            bool updated;
            try
            {
                if (_breakCapture) { _breakCapture = false; throw new System.Runtime.InteropServices.COMException("Test"); }
                updated = capture.Update();
            }
            catch (Exception e) when (!renderer.IsLost)
            {
                // Trouble with one window must not cost the whole stage. The window is missing until its new capture works.
                LastProblem = e;
                _captures.Remove(key);
                capture.Dispose();
                ReportTrouble(key);
                changed = true;
                continue;
            }
            if (state is null || !state.CanBeDrawn) capture.DropPicture();
            else changed |= updated;
        }

        if (_model.IsCurtainDown != frame.IsCurtainDown) frame = _model.Compose(desktop);

        renderer.SetSize(frame.HomeMonitor.Width, frame.HomeMonitor.Height);
        changed |= SyncStageWindow(renderer, frame);
        string signature = Describe(frame);
        changed |= signature != _lastFrame;
        _lastFrame = signature;

        AdvanceCurtain();
        if (changed)
        {
            float text = _model.IsCurtainDown ? Math.Clamp((_closed - 0.8f) / 0.2f, 0, 1) : 0;
            renderer.Draw(frame, _captures, _look, _closed, text);
            renderer.Present();
            if (_window.Handle != 0) _window.Show();
            FramesDrawn++;
            LastRenderMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            _pacer.Report(LastRenderMs);
        }

        if (_previewSize is { } size)
        {
            if (changed || !_previewSent)
            {
                // The preview keeps the proportions of the stage inside the requested box.
                double scale = Math.Min((double)size.Width / renderer.Width, (double)size.Height / renderer.Height);
                renderer.QueuePreview(Math.Max(1, (int)Math.Round(renderer.Width * scale)), Math.Max(1, (int)Math.Round(renderer.Height * scale)));
                _previewSent = true;
            }
            if (renderer.ReadPreview() is { } picture) PreviewReady?.Invoke(picture);
        }
    }

    private bool SyncStageWindow(StageRenderer renderer, StageFrame frame)
    {
        if (!_stageOpen) return false;
        if (_window.Handle == 0)
        {
            _window.Create(frame.HomeMonitor);
            renderer.AttachWindow(_window.Handle);
            return true;
        }
        if (_window.Bounds == frame.HomeMonitor) return false;
        _window.Move(frame.HomeMonitor);
        return true;
    }

    /// <summary>Starts captures for windows in this frame and stops those nobody needs.</summary>
    private void SyncCaptures(StageRenderer renderer, DesktopSnapshot desktop, StageFrame frame)
    {
        var wanted = new HashSet<WindowKey>(_model.Selected.Where(k => !_failed.Contains(k)));
        foreach (var placement in frame.BottomToTop)
            if (placement.IsPopup && !_missingMenus.Contains(placement.Key)) wanted.Add(placement.Key);
        _missingMenus.RemoveWhere(k => desktop.Windows.All(w => w.Key != k));

        foreach (var key in _captures.Keys.Where(k => !wanted.Contains(k)).ToList())
        {
            _captures.Remove(key, out var old);
            old!.Dispose();
        }

        foreach (var key in wanted)
        {
            if (_captures.TryGetValue(key, out var running))
            {
                if (!running.HasEnded) continue;
                _captures.Remove(key);
                running.Dispose();
                ReportTrouble(key);
                continue;
            }

            // A minimised window gives no picture. Its capture starts when it comes back.
            var state = desktop.Windows.FirstOrDefault(w => w.Key == key);
            if (state is null || !state.CanBeDrawn) continue;
            if (_troubles.TryGetValue(key, out var trouble) && Environment.TickCount64 - trouble.Last < CaptureRetryMs) continue;
            try
            {
                _captures[key] = new WindowCapture(key, renderer.Device, renderer.WinrtDevice);
            }
            catch (Exception e) when (!renderer.IsLost)
            {
                LastProblem = e;
                ReportTrouble(key);
            }
        }
    }

    /// <summary>Windows sometimes refuses a window for a moment, mostly while it opens or closes. Only repeated trouble counts.</summary>
    private void ReportTrouble(WindowKey key)
    {
        long now = Environment.TickCount64;
        foreach (var old in _troubles.Where(t => now - t.Value.Last > 2000).Select(t => t.Key).ToList()) _troubles.Remove(old);
        int count = _troubles.GetValueOrDefault(key).Count + 1;
        _troubles[key] = (count, now);
        if (!DesktopReader.Exists(key) || (count < MaxCaptureTroubles && _model.Selected.Contains(key))) return;
        _troubles.Remove(key);
        ReportFailure(key);
    }

    private void ReportFailure(WindowKey key)
    {
        // A menu that cannot be captured is simply missing. A chosen window is worth stopping for.
        if (!_model.Selected.Contains(key))
        {
            _missingMenus.Add(key);
            return;
        }
        _failed.Add(key);
        Lower(CurtainReason.CaptureFailed);
    }

    private void OnInterrupted(CurtainReason reason)
    {
        if (!IsActive) return;
        Lower(reason);
        Tick(); // The computer may stop before the next regular frame.
    }

    private bool IsCurtainMoving => _closed != (_model.IsCurtainDown ? 1 : 0);

    private void Lower(CurtainReason reason)
    {
        bool wasDown = _model.IsCurtainDown;
        _model.LowerCurtain(reason);
        _dirty = true;
        if (wasDown && reason == CurtainReason.Manual) return;
        // Window pictures are gone from the very next frame. Only the cloth itself takes time to close.
        if (reason != CurtainReason.Manual || !_animate) _closed = 1;
        MoveCurtain();
    }

    private void Lift()
    {
        _model.LiftCurtain();
        _dirty = true;
        if (!_animate) _closed = 0;
        MoveCurtain();
    }

    private void MoveCurtain()
    {
        _closedFrom = _closed;
        _curtainMoved = Stopwatch.GetTimestamp();
    }

    private void AdvanceCurtain()
    {
        float target = _model.IsCurtainDown ? 1 : 0;
        if (_closed == target) return;
        double t = Math.Min(1, Stopwatch.GetElapsedTime(_curtainMoved).TotalMilliseconds / CurtainMs);
        float eased = 1 - MathF.Pow(1 - (float)t, 3);
        _closed = t >= 1 ? target : _closedFrom + (target - _closedFrom) * eased;
        _dirty = true;
    }

    private void CloseStageNow()
    {
        _stageOpen = false;
        _dirty = true;
        _renderer?.DetachWindow();
        _window.Destroy();
        _model.LiftCurtain();
        _closed = 0;
    }

    private void StopCapturing()
    {
        foreach (var capture in _captures.Values) capture.Dispose();
        _captures.Clear();
        _renderer?.Dispose();
        _renderer = null;
        _lastFrame = "";
    }

    private StageRenderer CreateRenderer()
    {
        // After repeated trouble the processor draws the stage instead of the graphics card.
        if (_recoveries < 3)
        {
            try { return new StageRenderer(software: false); }
            catch (SharpGenException) { }
        }
        return new StageRenderer(software: true);
    }

    private void RecoverGraphics()
    {
        _lastTrouble = Environment.TickCount64;
        if (_stageOpen) Lower(CurtainReason.GraphicsLost);
        bool reopen = _window.Handle != 0;

        CoverOldPicture();
        try { StopCapturing(); }
        catch (SharpGenException) { _captures.Clear(); _renderer = null; }

        if (++_recoveries > MaxRecoveries)
        {
            _recoveries = 0;
            _previewSize = null;
            CloseStageNow();
            StageLost?.Invoke();
            return;
        }

        try
        {
            _renderer = CreateRenderer();
            if (reopen)
            {
                _renderer.SetSize(_window.Bounds.Width, _window.Bounds.Height);
                _renderer.AttachWindow(_window.Handle);
            }
            _dirty = true;
            Draw(_renderer);
        }
        catch (Exception e) when (e is SharpGenException or System.Runtime.InteropServices.COMException)
        {
            LastProblem = e;
            // The next tick tries again and counts this attempt.
            Thread.Sleep(50);
        }
    }

    /// <summary>The window keeps its last picture until a new one arrives. If the old device still works, cover it now.</summary>
    private void CoverOldPicture()
    {
        if (_renderer is not { IsLost: false } renderer || _window.Handle == 0) return;
        try
        {
            var bounds = _window.Bounds;
            renderer.Draw(new StageFrame(CurtainReason.GraphicsLost, bounds, 1, bounds, []), _captures, _look, 1, 0);
            renderer.Present();
        }
        catch (Exception e) when (e is SharpGenException or System.Runtime.InteropServices.COMException) { }
    }

    private static string Describe(StageFrame frame) =>
        frame.Curtain + "|" + frame.Canvas + "|" + string.Join('|', frame.BottomToTop.Select(p => $"{p.Key.Handle}:{p.Bounds}"));

    private void PublishStatus()
    {
        var old = _status;
        if (old.IsStageOpen == _stageOpen && old.Curtain == _model.Curtain && old.Selected.SequenceEqual(_model.Selected) &&
            old.Failed.Count == _failed.Count && _failed.All(old.Failed.Contains)) return;
        var status = new EngineStatus(_stageOpen, _model.Curtain, [.. _model.Selected], [.. _failed]);
        Volatile.Write(ref _status, status);
        StatusChanged?.Invoke(status);
    }

    private void CheckHeartbeat()
    {
        // A frozen stage would keep showing an old picture. Sleep time does not count.
        if (!Debugger.IsAttached && UnbiasedMs() - Volatile.Read(ref _heartbeat) > 8000)
            Environment.FailFast("ShareShield stage thread stopped responding.");
    }

    private static long UnbiasedMs()
    {
        Native.QueryUnbiasedInterruptTime(out ulong time);
        return (long)(time / 10_000);
    }
}
