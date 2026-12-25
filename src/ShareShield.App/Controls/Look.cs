using System.Windows;

namespace ShareShield.App.Controls;

/// <summary>Small attached values used by control templates.</summary>
public static class Look
{
    public static readonly DependencyProperty CornersProperty =
        DependencyProperty.RegisterAttached("Corners", typeof(CornerRadius), typeof(Look), new PropertyMetadata(new CornerRadius(0)));

    public static CornerRadius GetCorners(DependencyObject o) => (CornerRadius)o.GetValue(CornersProperty);
    public static void SetCorners(DependencyObject o, CornerRadius value) => o.SetValue(CornersProperty, value);
}
