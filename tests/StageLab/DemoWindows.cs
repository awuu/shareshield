using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace StageLab;

/// <summary>Sample programs for screenshots and interface tests. All names and texts are made up.</summary>
internal static class DemoWindows
{
    private static readonly FontFamily Font = new("Segoe UI");

    public static Window Slides() => Make("Quarterly plan", 820, 540, "#F7F4EE", Rows(
        Text("Quarterly plan", 44, "#22313F", bold: true), Text("Three things we will finish by March", 20, "#5A6B78"), Gap(26),
        Bars(("Website", 0.82, "#2E7D6B"), ("Mobile app", 0.55, "#D08A2E"), ("Help centre", 0.34, "#4A6FA5"))), new Thickness(56, 36, 56, 20));

    public static Window Browser() => Make("Travel guide", 620, 440, "#FFFFFF", Rows(
        new Border { Background = Brush("#EEF1F3"), CornerRadius = new(16), Height = 32, Padding = new(14, 6, 14, 0), Child = Text("example.com/lake-district", 13, "#54626D") }, Gap(20),
        Scenery(), Gap(18), Text("A weekend by the lake", 28, "#1F2D37", bold: true), Gap(6),
        Text("Quiet trails, small ferries and the best places for breakfast.", 16, "#5A6B78")), new Thickness(28, 20, 28, 20));

    public static Window Chat() => Make("Team chat", 330, 330, "#FBFBFD", Rows(
        Bubble("Alex", "Did you see the surprise party plan?", "#E9E7F5"), Bubble("Sam", "Yes! Do not tell Robin.", "#E9E7F5"),
        Bubble("You", "My lips are sealed.", "#D8EBDD"), Bubble("Alex", "Cake arrives at five.", "#E9E7F5")), new Thickness(18));

    public static Window Mail() => Make("Mail", 560, 460, "#FFFFFF", Rows(
        MailRow("Bank", "Your monthly statement is ready"), MailRow("Clinic", "Appointment on Thursday, 9:30"),
        MailRow("Landlord", "Rent for next year"), MailRow("Robin", "Private: my new address")), new Thickness(22, 14, 22, 14));

    private static Window Make(string title, double w, double h, string background, UIElement content, Thickness margin) => new()
    {
        Title = title, Width = w, Height = h, Background = Brush(background), FontFamily = Font, ShowActivated = false,
        Content = new Border { Padding = margin, Child = content }, WindowStartupLocation = WindowStartupLocation.Manual,
        ResizeMode = ResizeMode.CanMinimize,
    };

    private static Brush Brush(string color) => (Brush)new BrushConverter().ConvertFromString(color)!;
    private static UIElement Gap(double h) => new Border { Height = h };

    private static TextBlock Text(string text, double size, string color, bool bold = false) => new()
    { Text = text, FontSize = size, Foreground = Brush(color), FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, TextWrapping = TextWrapping.Wrap };

    private static StackPanel Rows(params UIElement[] items)
    {
        var panel = new StackPanel();
        foreach (var item in items) panel.Children.Add(item);
        return panel;
    }

    private static StackPanel Bars(params (string Name, double Part, string Color)[] bars)
    {
        var panel = new StackPanel();
        foreach (var (name, part, color) in bars)
        {
            panel.Children.Add(Text($"{name}  {part:P0}", 17, "#22313F"));
            var track = new Grid { Height = 26, Margin = new(0, 7, 0, 20) };
            track.Children.Add(new Border { Background = Brush("#E6E0D4"), CornerRadius = new(6) });
            track.Children.Add(new Border { Background = Brush(color), CornerRadius = new(6), HorizontalAlignment = HorizontalAlignment.Left, Width = 680 * part });
            panel.Children.Add(track);
        }
        return panel;
    }

    private static Border Scenery()
    {
        var canvas = new Canvas { Width = 790, Height = 250 };
        canvas.Children.Add(new Rectangle { Width = 790, Height = 250, Fill = Brush("#BFDDE6") });
        canvas.Children.Add(new Polygon { Fill = Brush("#7FA3A8"), Points = [new(0, 190), new(170, 60), new(300, 150), new(450, 40), new(640, 160), new(790, 90), new(790, 250), new(0, 250)] });
        canvas.Children.Add(new Polygon { Fill = Brush("#4E7F78"), Points = [new(0, 210), new(230, 140), new(430, 200), new(620, 150), new(790, 200), new(790, 250), new(0, 250)] });
        canvas.Children.Add(new Rectangle { Width = 790, Height = 45, Fill = Brush("#3B7C93"), RenderTransform = new TranslateTransform(0, 205) });
        return new Border { CornerRadius = new(10), ClipToBounds = true, Child = new Viewbox { Child = canvas, Stretch = Stretch.UniformToFill } };
    }

    private static Border Bubble(string who, string text, string color) => new()
    {
        Background = Brush(color), CornerRadius = new(12), Padding = new(14, 9, 14, 11), Margin = new(who == "You" ? 70 : 0, 0, who == "You" ? 0 : 50, 10),
        Child = Rows(Text(who, 12, "#6A6480", bold: true), Text(text, 15, "#262338")),
    };

    private static Border MailRow(string from, string subject) => new()
    {
        BorderBrush = Brush("#E8EAEC"), BorderThickness = new(0, 0, 0, 1), Padding = new(4, 13, 4, 14),
        Child = Rows(Text(from, 16, "#1F2D37", bold: true), Text(subject, 14, "#5A6B78")),
    };
}
