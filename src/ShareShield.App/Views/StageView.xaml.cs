using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ShareShield.App.Services;
using ShareShield.Capture;

namespace ShareShield.App.Views;

/// <summary>The main view: a live preview of the stage and the windows that can go on it.</summary>
public partial class StageView : UserControl
{
    private readonly Shell _shell;
    private readonly ObservableCollection<WindowRow> _on = [], _off = [];
    private readonly DispatcherTimer _refresh;
    private WriteableBitmap? _picture;
    private Bitmap32? _nextPicture;
    private Window? _window;
    private bool _guideHidden, _reading, _readAgain, _previewing;
    private WindowKey? _focusAfterMove;
    private string _shownNotice = "";

    public StageView(Shell shell, Action openSettings)
    {
        _shell = shell;
        InitializeComponent();
        OnStage.ItemsSource = _on;
        OffStage.ItemsSource = _off;
        SettingsButton.Click += (_, _) => openSettings();
        MinimiseButton.Click += (_, _) => _window!.WindowState = WindowState.Minimized;
        CloseButton.Click += (_, _) => _window!.Close();
        CurtainButton.Click += (_, _) => _shell.ToggleCurtain();
        NoticeClose.Click += (_, _) => { _guideHidden = true; ShowState(); };
        StageButton.Click += (_, _) => { if (_shell.Status.IsStageOpen) _shell.CloseStage(); else _shell.OpenStage(); };
        _refresh = new DispatcherTimer(TimeSpan.FromMilliseconds(700), DispatcherPriority.Background, (_, _) => RefreshList(), Dispatcher) { IsEnabled = false };
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _window = Window.GetWindow(this)!;
        _window.IsVisibleChanged += OnWindowVisible;
        _window.StateChanged += OnWindowState;
        _window.DpiChanged += OnDpi;
        _shell.Changed += OnShellChanged;
        _shell.Engine.PreviewReady += OnPreview;
        SyncActivity();
        ShowState();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _window!.IsVisibleChanged -= OnWindowVisible;
        _window.StateChanged -= OnWindowState;
        _window.DpiChanged -= OnDpi;
        _shell.Changed -= OnShellChanged;
        _shell.Engine.PreviewReady -= OnPreview;
        _refresh.Stop();
        _shell.Engine.StopPreview();
        _previewing = false;
    }

    private void OnWindowVisible(object sender, DependencyPropertyChangedEventArgs e) => SyncActivity();
    private void OnWindowState(object? sender, EventArgs e) => SyncActivity();
    private void OnDpi(object sender, DpiChangedEventArgs e) { _previewing = false; SyncActivity(); }

    private void OnShellChanged()
    {
        ShowState();
        RefreshList();
    }

    /// <summary>Reads windows and asks for pictures only while somebody can see this view.</summary>
    private void SyncActivity()
    {
        bool active = _window is { IsVisible: true } && _window.WindowState != WindowState.Minimized;
        _refresh.IsEnabled = active;
        if (active) RefreshList();
        if (active == _previewing) return;
        _previewing = active;
        double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        if (active) _shell.Engine.SetPreview((int)Math.Round(390 * dpi), (int)Math.Round(244 * dpi));
        else _shell.Engine.StopPreview();
    }

    // Preview

    private void OnPreview(Bitmap32 picture)
    {
        // Only the newest picture matters. Older ones are dropped when the interface is busy.
        if (Interlocked.Exchange(ref _nextPicture, picture) is null) Dispatcher.BeginInvoke(DispatcherPriority.Render, ShowPreview);
    }

    private void ShowPreview()
    {
        if (Interlocked.Exchange(ref _nextPicture, null) is not { } p) return;
        if (_picture is null || _picture.PixelWidth != p.Width || _picture.PixelHeight != p.Height)
        {
            _picture = new WriteableBitmap(p.Width, p.Height, 96, 96, PixelFormats.Bgr32, null);
            Preview.Background = new ImageBrush(_picture) { Stretch = Stretch.Fill };
            Preview.Height = Math.Round(390.0 * p.Height / p.Width) + 2;
        }
        _picture.WritePixels(new Int32Rect(0, 0, p.Width, p.Height), p.Pixels, p.Width * 4, 0);
    }

    // Status, notices and buttons

    private void ShowState()
    {
        var t = Texts.Current;
        var status = _shell.Status;
        bool down = status.Curtain != CurtainReason.None;

        StatusText.Text = !status.IsStageOpen ? t["status.closed"]
            : down ? t["status.curtain"]
            : t.Format("status.open", "time", _shell.StageOpenedAt.ToString("t", t.Culture));
        StatusDot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, down ? "Curtain" : status.IsStageOpen ? "Accent" : "Track");
        CountText.Text = status.Selected.Count == 0 ? "" : t.Count("status.count", status.Selected.Count);

        StageButton.Content = t[status.IsStageOpen ? "panel.end" : "panel.open"];
        StageButton.SetResourceReference(StyleProperty, status.IsStageOpen ? "QuietButton" : "PrimaryButton");
        CurtainLabel.Text = t[down ? "panel.lift" : "panel.curtain"];
        CurtainButton.IsEnabled = status.IsStageOpen;
        CurtainButton.SetResourceReference(StyleProperty, status.IsStageOpen ? "CurtainButton" : "QuietButton");
        CurtainButton.ToolTip = _shell.CurtainHotkey.Used is { } used ? Hotkeys.Describe(used) : null;
        System.Windows.Automation.AutomationProperties.SetName(CurtainButton, CurtainLabel.Text);

        string? trouble = _shell.GraphicsGaveUp ? "notice.lost" : status.Curtain switch
        {
            CurtainReason.SessionLocked => "notice.locked",
            CurtainReason.Suspended => "notice.suspended",
            CurtainReason.GraphicsLost => "notice.graphics",
            CurtainReason.CaptureFailed => "notice.capture",
            _ => null,
        };
        if (!status.IsStageOpen) _guideHidden = false;
        string shown = trouble ?? (status.IsStageOpen ? "guide.title" : "");
        if (shown != _shownNotice && shown.Length > 0) Scroller.ScrollToTop(); // A new message must be seen.
        _shownNotice = shown;
        Notice.Visibility = trouble is not null || (status.IsStageOpen && !_guideHidden) ? Visibility.Visible : Visibility.Collapsed;
        NoticeClose.Visibility = trouble is null ? Visibility.Visible : Visibility.Collapsed;
        NoticeTitle.Text = t[trouble ?? "guide.title"];
        NoticeText.Text = trouble is null ? t["guide.text"] : "";
        NoticeText.Visibility = trouble is null ? Visibility.Visible : Visibility.Collapsed;
        NoticeIcon.Data = (Geometry)FindResource(trouble is null ? "IconStage" : "IconCurtain");
        NoticeIcon.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, trouble is null ? "Accent" : "Curtain");
    }

    // Window list

    private async void RefreshList()
    {
        if (_reading)
        {
            _readAgain = true;
            return;
        }
        _reading = true;
        try
        {
            var known = _on.Concat(_off).ToDictionary(r => r.Info.Key);
            var windows = await Task.Run(() => DesktopReader.ListWindows(AppInfo.OnlyProgram)
                .Select(w => (Info: w, Icon: known.ContainsKey(w.Key) ? null : WindowIcons.Icon(w), Name: WindowIcons.Name(w))).ToList());
            if (!IsLoaded) return;

            var status = _shell.Engine.Status;
            var remembered = _shell.Settings.Current.RememberPrograms ? _shell.Settings.Current.RememberedPrograms : [];
            var (on, off) = StageList.Arrange(windows, w => w.Info.ProgramName, w => status.Selected.Contains(w.Info.Key), remembered);
            // Order by age, not by focus, so rows do not jump while the user reaches for a switch.
            Fill(_on, on, onStage: true);
            Fill(_off, off, onStage: false);
            EmptyStage.Visibility = _on.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            EmptyList.Visibility = _off.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            RestoreFocus();

            void Fill(ObservableCollection<WindowRow> rows, IReadOnlyList<ListEntry<(WindowInfo Info, ImageSource? Icon, string Name)>> entries, bool onStage)
            {
                for (int i = rows.Count - 1; i >= 0; i--)
                    if (!entries.Any(e => e.Item.Info.Key == rows[i].Info.Key)) rows.RemoveAt(i);
                foreach (var entry in entries)
                {
                    if (rows.Any(r => r.Info.Key == entry.Item.Info.Key)) continue;
                    known.TryGetValue(entry.Item.Info.Key, out var old);
                    var row = new WindowRow(entry.Item.Info) { Icon = old?.Icon ?? entry.Item.Icon, Program = entry.Item.Name };
                    if (entry.IsSuggested) rows.Insert(rows.TakeWhile(r => remembered.Contains(r.Info.ProgramName, StringComparer.OrdinalIgnoreCase)).Count(), row);
                    else rows.Add(row);
                }
                for (int i = 0; i < rows.Count; i++)
                {
                    var entry = entries.First(e => e.Item.Info.Key == rows[i].Info.Key);
                    rows[i].Update(entry.Item.Info, onStage, status.Failed.Contains(entry.Item.Info.Key), entry.IsSuggested, i, rows.Count);
                }
            }
        }
        finally { _reading = false; }
        if (!_readAgain) return;
        _readAgain = false;
        RefreshList();
    }

    private void OnToggle(object sender, RoutedEventArgs e)
    {
        var box = (CheckBox)sender;
        // The switch also changes when the list is refreshed. Only a real choice goes further.
        if (box.DataContext is not WindowRow row || box.IsChecked == row.IsOnStage) return;
        if (box.IsKeyboardFocused) _focusAfterMove = row.Info.Key;
        _shell.SetOnStage(row.Info, box.IsChecked == true);
    }

    /// <summary>A row changes groups when switched. Keyboard focus goes with it.</summary>
    private void RestoreFocus()
    {
        if (_focusAfterMove is not { } key) return;
        foreach (var list in new[] { OnStage, OffStage })
        {
            var row = list.Items.Cast<WindowRow>().FirstOrDefault(r => r.Info.Key == key);
            if (row is null || row.IsOnStage != _shell.Engine.Status.Selected.Contains(key)) continue;
            list.UpdateLayout();
            if (list.ItemContainerGenerator.ContainerFromItem(row) is not ContentPresenter container || VisualTreeHelper.GetChildrenCount(container) == 0) continue;
            _focusAfterMove = null;
            ((UIElement)VisualTreeHelper.GetChild(container, 0)).MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
            return;
        }
    }
}
