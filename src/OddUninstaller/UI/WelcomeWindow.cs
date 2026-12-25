using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using OddSnap.Helpers;
using OddSnap.Services;
using OddSnap.UI;
using OddUninstaller.Services;

namespace OddUninstaller.UI;

/// <summary>
/// The first start, the same window in every app of the family: what it does, the one question it can't answer by itself, and
/// "Start". Closing it does the same. The window of the app comes after it, never behind it.
/// </summary>
internal sealed partial class WelcomeWindow : Window
{
    private readonly Settings _settings;

    /// <summary>Somebody already came with an app to remove. Then this waits for the next time.</summary>
    private bool _isLater;

    /// <param name="main">Its rows look like those in the settings of this one.</param>
    public WelcomeWindow(MainWindow main, Settings settings)
    {
        _settings = settings;
        (Title, Icon) = ("OddUninstaller", Parts.WindowIcon);
        (Width, Height) = (520, 560);
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FontFamily = UiChrome.UiFontFamily;

        var title = Parts.Text(Parts.T("Welcome to OddUninstaller"), Sizes.Title);
        title.FontWeight = FontWeights.SemiBold;
        title.SetResourceReference(TextBlock.FontFamilyProperty, "UiDisplayFontFamily");
        AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level1);
        var about = Parts.Text(Parts.T("Remove an app, see what it left behind, and put it back if you like."), quiet: true);
        about.Margin = new Thickness(0, 4, 0, 20);
        var tile = new System.Windows.Controls.Image { Source = Parts.Tile, Width = 56, Height = 56, HorizontalAlignment = System.Windows.HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 12) };
        System.Windows.Media.RenderOptions.SetBitmapScalingMode(tile, System.Windows.Media.BitmapScalingMode.HighQuality);
        var quiet = Parts.Card(main, null, Parts.T("Quiet uninstallers"), Parts.T("Uninstallers that can work without questions are told to."), main.Switch(settings.QuietUninstallers, on => settings.QuietUninstallers = on));

        var start = WindowParts.Answer("Start", Close, does: true);
        start.IsDefault = true;
        start.HorizontalAlignment = System.Windows.HorizontalAlignment.Right;
        var words = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false,
            Margin = new Thickness(0, AboveLogo, 0, 0), Padding = new Thickness(32, 0, 32, 0), Content = new StackPanel { Children = { tile, title, about, quiet } },
        };
        var answers = new Border { Padding = new Thickness(32, 16, 32, 24), Child = start };
        Grid.SetRow(answers, 1);
        var all = new Grid { RowDefinitions = { new RowDefinition(), new RowDefinition { Height = GridLength.Auto } }, Children = { words, answers } };
        PutInFrame(all);
        Content = all;
        UiScale.ApplyToWindow(this, all, scaleWindowBounds: true);
        LocalizationService.ApplyTo(this);
        Loaded += (_, _) => start.Focus();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape)
                return;
            e.Handled = true;
            Close();
        };
        Closed += (_, _) =>
        {
            if (_isLater)
                return;
            _settings.Welcomed = true;
            _settings.Save();
        };
    }

    public void NotNow()
    {
        _isLater = true;
        Close();
    }
}
