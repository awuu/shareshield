using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using Microsoft.Win32;
using ShareShield.App.Views;
using ShareShield.Capture;

namespace ShareShield.App.Services;

/// <summary>Connects the parts of the app: settings, stage engine, windows, tray and shortcuts.</summary>
public sealed class Shell : IDisposable
{
    private const int PanelKey = 1, CurtainKey = 2;
    private readonly Dispatcher _ui = Application.Current.Dispatcher;
    private readonly Hotkeys _hotkeys;
    private PanelWindow? _panel;
    private Pill? _pill;
    private TrayIcon? _tray;
    private bool _quitting;

    public Shell(SettingsStore settings)
    {
        Settings = settings;
        Engine = new StageEngine();
        Engine.StatusChanged += s => _ui.BeginInvoke(() => OnStatus(s));
        Engine.StageLost += () => _ui.BeginInvoke(() => { GraphicsGaveUp = true; Changed?.Invoke(); ShowPanel(); });
        _hotkeys = new Hotkeys(OnHotkey);
        PanelHotkey = CurtainHotkey = new HotkeyResult(default, null);
        Settings.Changed += OnSettings;
        SystemEvents.UserPreferenceChanged += OnWindowsPreference;
        ApplyEngineSettings();
        RegisterHotkeys();
        if (Settings.Current.RunInBackground is not null) SyncBackground();
    }

    public SettingsStore Settings { get; }
    public StageEngine Engine { get; }
    public EngineStatus Status { get; private set; } = EngineStatus.Empty;
    public DateTime StageOpenedAt { get; private set; }
    public bool GraphicsGaveUp { get; private set; }
    public HotkeyResult PanelHotkey { get; private set; }
    public HotkeyResult CurtainHotkey { get; private set; }

    /// <summary>The stage, a shortcut or the language changed. Raised on the interface thread.</summary>
    public event Action? Changed;

    public static bool UsesMotion => SystemParameters.ClientAreaAnimation;

    public void ShowPanel()
    {
        if (_quitting) return;
        _panel ??= new PanelWindow(this);
        _panel.Reveal();
    }

    public void SetOnStage(WindowInfo window, bool on)
    {
        if (!on)
        {
            Engine.Deselect(window.Key);
            return;
        }
        Engine.Select(window.Key);
        Settings.Update(s => s.Remember(window.ProgramName));
    }

    public void OpenStage()
    {
        GraphicsGaveUp = false;
        Engine.OpenStage();
    }

    public void CloseStage() => Engine.CloseStage();

    public void ToggleCurtain()
    {
        if (Engine.Status.IsStageOpen) Engine.ToggleCurtain();
    }

    /// <summary>In the background the panel only hides. Otherwise closing it ends everything, the stage included.</summary>
    public void PanelClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (_quitting) return;
        e.Cancel = true;
        if (Settings.Current.RunInBackground == true) _panel?.Hide();
        else _ui.BeginInvoke(Quit); // A window cannot be closed from inside its own closing event.
    }

    public void PauseHotkeys() => _hotkeys.Release(PanelKey, CurtainKey);

    public void RegisterHotkeys()
    {
        PanelHotkey = _hotkeys.Register(PanelKey, Settings.Current.PanelShortcut, Shortcut.PanelFallback);
        CurtainHotkey = _hotkeys.Register(CurtainKey, Settings.Current.CurtainShortcut, Shortcut.CurtainFallback);
        Changed?.Invoke();
    }

    public void Quit()
    {
        if (_quitting) return;
        _quitting = true;
        _pill?.Close();
        _panel?.Close();
        Application.Current.Shutdown();
    }

    public void Dispose()
    {
        SystemEvents.UserPreferenceChanged -= OnWindowsPreference;
        _hotkeys.Dispose();
        _tray?.Dispose();
        Engine.Dispose();
    }

    private void OnHotkey(int id)
    {
        if (id == CurtainKey) ToggleCurtain(); // Straight to the engine, without waiting for the interface.
        else _ui.BeginInvoke(ShowPanel);
    }

    private void OnStatus(EngineStatus status)
    {
        if (status.IsStageOpen && !Status.IsStageOpen) StageOpenedAt = DateTime.Now;
        Status = status;
        if (status.IsStageOpen)
        {
            _pill ??= new Pill(this);
            _pill.Refresh();
            _pill.Show();
        }
        else
        {
            _pill?.Hide();
        }
        UpdateTray();
        Changed?.Invoke();
    }

    private void OnSettings(AppSettings old, AppSettings now)
    {
        if (old.Language != now.Language && now.Language is not null) Texts.Current.Use(now.Language);
        if (old.Theme != now.Theme) Themes.Apply(now.Theme);
        ApplyEngineSettings();
        if (old.PanelShortcut != now.PanelShortcut || old.CurtainShortcut != now.CurtainShortcut) RegisterHotkeys();
        if (old.RunInBackground != now.RunInBackground) SyncBackground();
        _pill?.Refresh();
        UpdateTray();
        Changed?.Invoke();
    }

    private void OnWindowsPreference(object? sender, UserPreferenceChangedEventArgs e) => _ui.BeginInvoke(() =>
    {
        Themes.Apply(Settings.Current.Theme);
        Engine.SetAnimation(UsesMotion);
    });

    private void ApplyEngineSettings()
    {
        Engine.SetLayout(Settings.Current.Layout);
        Engine.SetLook(CurtainCard.Look(Settings.Current.Background));
        Engine.SetAnimation(UsesMotion);
    }

    private void SyncBackground()
    {
        bool on = Settings.Current.RunInBackground == true;
        Autostart.Apply(on);
        if (on && _tray is null)
        {
            _tray = new TrayIcon();
            _tray.Clicked += ShowPanel;
            _tray.MenuRequested += ShowTrayMenu;
            UpdateTray();
        }
        else if (!on)
        {
            _tray?.Dispose();
            _tray = null;
        }
    }

    private void UpdateTray() => _tray?.SetTip(
        !Status.IsStageOpen ? AppInfo.Name : AppInfo.Name + ": " + Texts.Current[Status.Curtain == CurtainReason.None ? "pill.live" : "pill.curtain"]);

    private void ShowTrayMenu()
    {
        var t = Texts.Current;
        var menu = new ContextMenu { Placement = PlacementMode.MousePoint };
        Add(t["tray.open"], ShowPanel, PanelHotkey);
        if (Status.IsStageOpen)
        {
            Add(t[Status.Curtain == CurtainReason.None ? "panel.curtain" : "panel.lift"], ToggleCurtain, CurtainHotkey);
            Add(t["panel.end"], CloseStage);
        }
        Add(t["tray.quit"], Quit);
        _tray!.TakeFocus();
        menu.IsOpen = true;

        void Add(string text, Action action, HotkeyResult? key = null)
        {
            var item = new MenuItem { Header = text, InputGestureText = key?.Used is { } used ? Hotkeys.Describe(used) : "" };
            item.Click += (_, _) => action();
            menu.Items.Add(item);
        }
    }
}
