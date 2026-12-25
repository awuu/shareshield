using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace ShareShield.App.Controls;

/// <summary>
/// A small live picture of a window, drawn by Windows itself (like taskbar previews).
/// ShareShield never receives these pixels, so listing windows does not capture them.
/// </summary>
public sealed partial class WindowThumbnail : FrameworkElement
{
    public static readonly DependencyProperty SourceProperty = DependencyProperty.Register(
        nameof(Source), typeof(nint), typeof(WindowThumbnail), new PropertyMetadata((nint)0, (d, _) => ((WindowThumbnail)d).Restart()));

    private nint _thumbnail;
    private Properties _last;

    public WindowThumbnail()
    {
        Loaded += (_, _) => { Restart(); LayoutUpdated += OnLayout; };
        Unloaded += (_, _) => { LayoutUpdated -= OnLayout; Stop(); };
        IsVisibleChanged += (_, _) => Update();
    }

    public nint Source { get => (nint)GetValue(SourceProperty); set => SetValue(SourceProperty, value); }

    private void OnLayout(object? sender, EventArgs e) => Update();

    private void Restart()
    {
        Stop();
        if (Source == 0 || PresentationSource.FromVisual(this) is not HwndSource host) return;
        if (DwmRegisterThumbnail(host.Handle, Source, out _thumbnail) != 0) _thumbnail = 0;
        Update();
    }

    private void Stop()
    {
        if (_thumbnail != 0) DwmUnregisterThumbnail(_thumbnail);
        _thumbnail = 0;
        _last = default;
    }

    private void Update()
    {
        if (_thumbnail == 0) return;
        var p = new Properties { Flags = 1 | 2 | 8 | 16, Visible = 0, ClientAreaOnly = 0 };
        if (IsVisible && ActualWidth > 0 && PresentationSource.FromVisual(this) is HwndSource { RootVisual: { } root } host &&
            DwmQueryThumbnailSourceSize(_thumbnail, out var size) == 0 && size.Width > 0 && size.Height > 0)
        {
            // Fit the picture into this element, then cut it to the visible part of the scrolled list.
            double scale = Math.Min(ActualWidth / size.Width, ActualHeight / size.Height);
            double w = size.Width * scale, h = size.Height * scale;
            var inner = new Rect((ActualWidth - w) / 2, (ActualHeight - h) / 2, w, h);
            var full = TransformToAncestor(root).TransformBounds(inner);
            var shown = full;
            for (DependencyObject? o = VisualTreeHelper.GetParent(this); o is not null; o = VisualTreeHelper.GetParent(o))
                if (o is System.Windows.Controls.ScrollContentPresenter viewport)
                    shown.Intersect(viewport.TransformToAncestor(root).TransformBounds(new Rect(viewport.RenderSize)));
            if (!shown.IsEmpty && shown.Height > 1)
            {
                double dpi = host.CompositionTarget.TransformToDevice.M11;
                double sx = size.Width / full.Width, sy = size.Height / full.Height;
                p.Visible = 1;
                p.Destination = ToRect(shown, dpi, dpi, 0, 0);
                p.Source = ToRect(shown, sx, sy, full.X, full.Y);
            }
        }
        if (p.Equals(_last)) return;
        _last = p;
        DwmUpdateThumbnailProperties(_thumbnail, p);
    }

    private static Box ToRect(Rect r, double kx, double ky, double ox, double oy) => new(
        (int)Math.Round((r.Left - ox) * kx), (int)Math.Round((r.Top - oy) * ky), (int)Math.Round((r.Right - ox) * kx), (int)Math.Round((r.Bottom - oy) * ky));

    private readonly record struct Box(int Left, int Top, int Right, int Bottom);
    private readonly record struct Extent(int Width, int Height);

    // The native structure is packed: the opacity byte is followed directly by two BOOLs.
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private record struct Properties
    {
        public int Flags;
        public Box Destination, Source;
        public byte Opacity;
        public int Visible, ClientAreaOnly;
    }

    [LibraryImport("dwmapi")] private static partial int DwmRegisterThumbnail(nint destination, nint source, out nint thumbnail);
    [LibraryImport("dwmapi")] private static partial int DwmUnregisterThumbnail(nint thumbnail);
    [LibraryImport("dwmapi")] private static partial int DwmUpdateThumbnailProperties(nint thumbnail, in Properties properties);
    [LibraryImport("dwmapi")] private static partial int DwmQueryThumbnailSourceSize(nint thumbnail, out Extent size);
}
