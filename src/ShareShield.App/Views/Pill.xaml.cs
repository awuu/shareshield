using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using ShareShield.App.Services;

namespace ShareShield.App.Views;

/// <summary>
/// A small sign at the top edge of the screen while the stage is open. A click opens the panel,
/// dragging moves it along the edge. It is an ordinary window, so it can never be on the stage.
/// </summary>
public partial class Pill : Window
{
    private readonly Shell _shell;
    private double? _center;
    private Point _pressedAt;
    private bool _pressed, _dragged;

    public Pill(Shell shell)
    {
        _shell = shell;
        InitializeComponent();
        SourceInitialized += (_, _) =>
        {
            // Never takes focus and stays out of Alt+Tab.
            nint hwnd = new WindowInteropHelper(this).Handle;
            Win32.SetWindowLong(hwnd, -20, Win32.GetWindowLong(hwnd, -20) | 0x08000000 | 0x80);
        };
        SizeChanged += (_, _) => Place();
        Body.Click += (_, _) => { if (!_dragged) _shell.ShowPanel(); };
        Body.PreviewMouseLeftButtonDown += (_, e) => (_pressedAt, _pressed, _dragged) = (e.GetPosition(this), true, false);
        Body.PreviewMouseLeftButtonUp += (_, _) => _pressed = false;
        Body.PreviewMouseMove += OnDrag;
    }

    public void Refresh()
    {
        bool down = _shell.Status.Curtain != CurtainReason.None;
        Label.Text = Texts.Current[down ? "pill.curtain" : "pill.live"];
        Mark.Data = (Geometry)FindResource(down ? "IconCurtain" : "IconStage");
        Body.SetResourceReference(BackgroundProperty, down ? "Curtain" : "Surface");
        Body.SetResourceReference(ForegroundProperty, down ? "OnCurtain" : "Ink");
        Label.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, down ? "OnCurtain" : "Ink");
        System.Windows.Automation.AutomationProperties.SetName(Body, Label.Text + ". " + Texts.Current["pill.hint"]);
        Body.ToolTip = Texts.Current["pill.hint"];
    }

    private void OnDrag(object sender, MouseEventArgs e)
    {
        if (!_pressed || e.LeftButton != MouseButtonState.Pressed) return;
        double moved = e.GetPosition(this).X - _pressedAt.X;
        if (!_dragged && Math.Abs(moved) < 6) return;
        _dragged = true;
        _center = Left + ActualWidth / 2 + moved;
        Place();
    }

    private void Place()
    {
        var area = SystemParameters.WorkArea;
        double center = _center ?? area.Left + area.Width / 2;
        Left = Math.Clamp(center - ActualWidth / 2, area.Left, Math.Max(area.Left, area.Right - ActualWidth));
        Top = area.Top;
    }
}
