using System.Windows;
using System.Windows.Controls;
using ShareShield.App.Services;

namespace ShareShield.App.Views;

/// <summary>First start: language, background work, one picture that explains the idea.</summary>
public partial class WelcomeView : UserControl
{
    private readonly Shell _shell;

    public WelcomeView(Shell shell, Action done)
    {
        _shell = shell;
        InitializeComponent();
        CloseButton.Click += (_, _) => _shell.Quit();
        Languages.ItemsSource = LanguagePack.All;
        // The system language is already chosen, so most people only confirm it.
        Languages.SelectedIndex = LanguagePack.All.ToList().FindIndex(l => l.Code == Texts.Current.Code);
        Languages.SelectionChanged += (_, _) => Texts.Current.Use(((Language)Languages.SelectedItem).Code);
        LanguageNext.Click += (_, _) =>
        {
            _shell.Settings.Update(s => s with { Language = Texts.Current.Code });
            ShowNextStep();
        };
        YesButton.Click += (_, _) => Answer(true);
        NoButton.Click += (_, _) => Answer(false);
        StartButton.Click += (_, _) =>
        {
            _shell.Settings.Update(s => s with { SeenIntroduction = true });
            done();
        };
        Loaded += (_, _) => ShowNextStep();
    }

    private void Answer(bool background)
    {
        _shell.Settings.Update(s => s with { RunInBackground = background });
        ShowNextStep();
    }

    /// <summary>The installer may have answered the first question already.</summary>
    private void ShowNextStep()
    {
        var s = _shell.Settings.Current;
        FrameworkElement step = s.Language is null ? LanguageStep : s.RunInBackground is null ? BackgroundStep : IdeaStep;
        foreach (var each in new FrameworkElement[] { LanguageStep, BackgroundStep, IdeaStep }) each.Visibility = each == step ? Visibility.Visible : Visibility.Collapsed;
        YesText.Text = Texts.Current.Format("welcome.background.yes.text", "shortcut", Hotkeys.Describe(_shell.PanelHotkey.Used ?? _shell.PanelHotkey.Wanted));
        UpdateLayout();
        (step == LanguageStep ? LanguageNext : step == BackgroundStep ? YesButton : StartButton).Focus();
    }
}
