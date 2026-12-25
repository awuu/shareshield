using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using ShareShield.App.Services;

namespace ShareShield.App.Views;

/// <summary>The only regular window. It shows the first-run steps, the panel or the settings.</summary>
public partial class PanelWindow : Window
{
    private readonly Shell _shell;

    public PanelWindow(Shell shell)
    {
        _shell = shell;
        InitializeComponent();
        Height = Math.Min(Height, SystemParameters.WorkArea.Height - 24);
        var s = shell.Settings.Current;
        if (s.Language is null || s.RunInBackground is null || !s.SeenIntroduction) Open(new WelcomeView(shell, ShowStage));
        else ShowStage();
        SourceInitialized += (_, _) => Decorate();
        Themes.Changed += Decorate;
    }

    public void Reveal()
    {
        if (WindowState == System.Windows.WindowState.Minimized) WindowState = System.Windows.WindowState.Normal;
        Show();
        Activate();
        // A shortcut comes from another thread, so Windows may leave the panel behind other windows.
        Topmost = true;
        Topmost = false;
        Win32.SetForegroundWindow(new WindowInteropHelper(this).Handle);
    }

    public void ShowStage() => Open(new StageView(_shell, ShowSettings));

    private void ShowSettings() => Open(new SettingsView(_shell, ShowStage));

    /// <summary>Fades to the next view with a short move. The old one leaves at once, so clicks never hit it.</summary>
    private void Open(UIElement view)
    {
        bool first = Host.Children.Count == 0;
        Host.Children.Clear();
        Host.Children.Add(view);
        if (first || !Shell.UsesMotion) return;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var move = new TranslateTransform(view is StageView ? -14 : 14, 0);
        view.RenderTransform = move;
        view.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200)));
        move.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(260)) { EasingFunction = ease });
    }

    protected override void OnClosing(CancelEventArgs e) => _shell.PanelClosing(e);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.Key != Key.Escape || Host.Children[0] is not SettingsView) return;
        ShowStage();
        e.Handled = true;
    }

    private void Decorate()
    {
        nint hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == 0) return;
        Win32.DwmSetWindowAttribute(hwnd, 33, 2, 4); // Rounded corners on Windows 11.
        Win32.DwmSetWindowAttribute(hwnd, 20, Themes.IsDark ? 1 : 0, 4);
        // Windows paints one line of the title bar above the content. Give it the same colour.
        var ground = ((SolidColorBrush)FindResource("Ground")).Color;
        Win32.DwmSetWindowAttribute(hwnd, 35, ground.B << 16 | ground.G << 8 | ground.R, 4);
    }
}
