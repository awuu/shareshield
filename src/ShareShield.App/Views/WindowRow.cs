using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using ShareShield.App.Services;
using ShareShield.Capture;

namespace ShareShield.App.Views;

/// <summary>One line in the window list.</summary>
public sealed class WindowRow(WindowInfo info) : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    public WindowInfo Info { get; private set; } = info;
    public string Title => Info.Title;
    public string Program { get; init; } = "";
    public ImageSource? Icon { get; init; }
    public bool IsOnStage { get; private set; }
    public string Note { get; private set; } = "";
    public CornerRadius Corners { get; private set; }
    public Visibility LineVisibility { get; private set; } = Visibility.Collapsed;
    public Visibility IconVisibility => Icon is null || Info.IsMinimized || Info.IsProtected ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>Zero leaves the plain icon: a minimised window has no picture and a protected one is black.</summary>
    public nint ThumbnailSource => Info.IsMinimized || Info.IsProtected ? 0 : Info.Key.Handle;
    public double Dim => IsOnStage ? 1 : 0.75;

    public void Update(WindowInfo info, bool onStage, bool failed, bool suggested, int index, int count)
    {
        string note = Texts.Current switch
        {
            var t when failed => t["row.failed"],
            var t when info.IsProtected => t["row.protected"],
            var t when info.IsMinimized && onStage => t["row.minimised"],
            var t when info.IsElevated && onStage => t["row.elevated"],
            var t when suggested => t["row.suggested"],
            _ => Program,
        };
        double top = index == 0 ? 14 : 0, bottom = index == count - 1 ? 14 : 0;
        var corners = new CornerRadius(top, top, bottom, bottom);
        var line = index == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (info == Info && onStage == IsOnStage && note == Note && corners == Corners && line == LineVisibility) return;
        (Info, IsOnStage, Note, Corners, LineVisibility) = (info, onStage, note, corners, line);
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
    }
}
