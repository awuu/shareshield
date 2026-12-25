using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ShareShield.App.Services;

namespace ShareShield.App.Views;

/// <summary>Every change applies at once. There is no save button.</summary>
public partial class SettingsView : UserControl
{
    private sealed record Swatch(string Name, Brush Brush);

    private readonly Shell _shell;
    private Button? _recording;
    private bool _filling, _wrongKeys;

    public SettingsView(Shell shell, Action back)
    {
        _shell = shell;
        InitializeComponent();
        LanguageChoice.ItemsSource = LanguagePack.All;
        BackButton.Click += (_, _) => back();
        CloseButton.Click += (_, _) => Window.GetWindow(this)!.Close();

        LayoutChoice.SelectionChanged += (_, _) => Set(LayoutChoice, i => s => s with { Layout = (LayoutMode)i });
        BackgroundChoice.SelectionChanged += (_, _) => Set(BackgroundChoice, i => s => s with { Background = i });
        ThemeChoice.SelectionChanged += (_, _) => Set(ThemeChoice, i => s => s with { Theme = (Core.ThemeChoice)i });
        LanguageChoice.SelectionChanged += (_, _) => Set(LanguageChoice, i => s => s with { Language = LanguagePack.All[i].Code });
        // Checked and Unchecked also cover screen readers, which switch without a click.
        OnSwitch(RunChoice, on => s => s with { RunInBackground = on });
        OnSwitch(RememberChoice, on => s => s with { RememberPrograms = on, RememberedPrograms = [] });
        ForgetButton.Click += (_, _) => _shell.Settings.Update(s => s with { RememberedPrograms = [] });
        GitHubButton.Click += (_, _) => Process.Start(new ProcessStartInfo(AppInfo.GitHubUrl) { UseShellExecute = true });
        GitHubButton.Visibility = AppInfo.GitHubUrl.Length == 0 ? Visibility.Collapsed : Visibility.Visible;

        foreach (var button in new[] { PanelKey, CurtainKey })
        {
            button.Click += (_, _) => StartRecording(button);
            button.LostKeyboardFocus += (_, _) => { if (_recording == button) StopRecording(null); };
        }
        PreviewKeyDown += OnRecordKey;

        Loaded += (_, _) => { _shell.Changed += Fill; BackButton.Focus(); };
        Unloaded += (_, _) => { _shell.Changed -= Fill; if (_recording is not null) StopRecording(null); };
        Fill();
    }

    private void Set(ListBox list, Func<int, Func<AppSettings, AppSettings>> change)
    {
        if (!_filling && list.SelectedIndex >= 0) _shell.Settings.Update(change(list.SelectedIndex));
    }

    private void OnSwitch(CheckBox box, Func<bool, Func<AppSettings, AppSettings>> change)
    {
        box.Checked += (_, _) => { if (!_filling) _shell.Settings.Update(change(true)); };
        box.Unchecked += (_, _) => { if (!_filling) _shell.Settings.Update(change(false)); };
    }

    private void Fill()
    {
        _filling = true;
        var t = Texts.Current;
        var s = _shell.Settings.Current;
        FillList(LayoutChoice, [t["settings.layout.screen"], t["settings.layout.active"]], (int)s.Layout);
        FillList(ThemeChoice, [t["settings.theme.system"], t["settings.theme.light"], t["settings.theme.dark"]], (int)s.Theme);
        FillList(BackgroundChoice, [.. CurtainCard.Backgrounds.Select(b => new Swatch(t[b.TextKey],
            new SolidColorBrush(Color.FromRgb((byte)(b.Rgb >> 16), (byte)(b.Rgb >> 8), (byte)b.Rgb))))], s.Background);
        LanguageChoice.SelectedIndex = LanguagePack.All.ToList().FindIndex(l => l.Code == t.Code);
        RunChoice.IsChecked = s.RunInBackground == true;
        RunNote.Text = t[s.RunInBackground == true ? "settings.run.on" : "settings.run.off"];
        RememberChoice.IsChecked = s.RememberPrograms;
        ForgetButton.Visibility = s.RememberedPrograms.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        VersionText.Text = $"{AppInfo.Name} {AppInfo.Version}";
        AuthorText.Text = t.Format("settings.author", "name", AppInfo.Author);

        ShowKey(PanelKey, _shell.PanelHotkey);
        ShowKey(CurtainKey, _shell.CurtainHotkey);
        var notes = new[] { _shell.PanelHotkey, _shell.CurtainHotkey }.Where(h => h.Used is null || h.IsFallback).Select(KeyProblem);
        KeyNote.Text = _recording is not null || _wrongKeys ? t["settings.shortcut.rule"] : string.Join('\n', notes);
        KeyNote.Visibility = KeyNote.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        _filling = false;
    }

    /// <summary>Replaces items only when the texts changed, so the choice animation is not cut short.</summary>
    private static void FillList(ListBox list, object[] items, int selected)
    {
        bool same = list.Items.Count == items.Length && list.Items.Cast<object>().Zip(items).All(p => Name(p.First) == Name(p.Second));
        if (!same) list.ItemsSource = items;
        list.SelectedIndex = Math.Clamp(selected, 0, items.Length - 1);

        static string Name(object o) => o is Swatch s ? s.Name : (string)o;
    }

    private static string KeyProblem(HotkeyResult h)
    {
        var t = Texts.Current;
        string wanted = Hotkeys.Describe(h.Wanted);
        return h.Used is { } used
            ? t.Format("settings.shortcut.fallback", "wanted", wanted).Replace("{used}", Hotkeys.Describe(used))
            : t.Format("settings.shortcut.none", "wanted", wanted);
    }

    private void ShowKey(Button button, HotkeyResult hotkey)
    {
        string text = _recording == button ? Texts.Current["settings.shortcut.press"] : Hotkeys.Describe(hotkey.Used ?? hotkey.Wanted);
        button.Content = text;
        string label = Texts.Current[button == PanelKey ? "settings.shortcut.panel" : "settings.shortcut.curtain"];
        System.Windows.Automation.AutomationProperties.SetName(button, label + ": " + text);
    }

    // Recording a shortcut

    private void StartRecording(Button button)
    {
        if (_recording == button) return;
        _shell.PauseHotkeys();
        _recording = button;
        _wrongKeys = false;
        Fill();
    }

    private void OnRecordKey(object sender, KeyEventArgs e)
    {
        if (_recording is null) return;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is Key.Tab) return;
        e.Handled = true;
        if (key is Key.Escape) StopRecording(null);
        else if (key is not (Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin))
        {
            var modifiers = Keyboard.Modifiers;
            // WPF does not report the Windows key as a modifier.
            if (Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin)) modifiers |= ModifierKeys.Windows;
            if (Hotkeys.FromKeys(modifiers, key) is { } shortcut) StopRecording(shortcut);
            else _wrongKeys = true;
        }
    }

    private void StopRecording(Shortcut? shortcut)
    {
        bool forPanel = _recording == PanelKey;
        _recording = null;
        _wrongKeys = false;
        var s = _shell.Settings.Current;
        // The same keys cannot do two things.
        bool taken = shortcut == (forPanel ? s.CurtainShortcut : s.PanelShortcut);
        if (shortcut is { } keys && !taken && keys != (forPanel ? s.PanelShortcut : s.CurtainShortcut))
            _shell.Settings.Update(x => forPanel ? x with { PanelShortcut = keys } : x with { CurtainShortcut = keys });
        else
            _shell.RegisterHotkeys();
        Fill();
    }
}
