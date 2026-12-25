using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using OddSnap.Helpers;
using OddSnap.Services;
using OddUninstaller.Engine;
using Button = Wpf.Ui.Controls.Button;
using HorizontalAlignment = System.Windows.HorizontalAlignment;

namespace OddUninstaller.UI;

/// <summary>Small things that all pages are put together from.</summary>
internal static partial class Parts
{
    public const string IconFont = "Segoe Fluent Icons, Segoe MDL2 Assets";

    /// <summary>The logo without its tile: light on dark, and dark on light.</summary>
    public static ImageSource Logo => Theme.IsDark ? OnDark.Value : OnLight.Value;
    private static readonly Lazy<ImageSource> OnDark = new(() => Load("odduninstaller_on_dark.png")), OnLight = new(() => Load("odduninstaller_on_light.png"));
    /// <summary>On its tile, for the first start.</summary>
    public static ImageSource Tile => OnTile.Value;
    private static readonly Lazy<ImageSource> OnTile = new(() => Load("odduninstaller_tile.png"));
    public static BitmapFrame WindowIcon { get; } = Load("odduninstaller.ico");

    private static BitmapFrame Load(string name) => BitmapFrame.Create(new Uri("pack://application:,,,/Assets/" + name), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);

    public static string T(string text) => LocalizationService.Translate(text);

    public static TextBlock Text(string text, double size = Sizes.Text, bool quiet = false, bool wrap = true)
    {
        var line = new TextBlock { Text = text, FontSize = size, FontFamily = UiChrome.UiFontFamily, TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap };
        if (!wrap)
            line.TextTrimming = TextTrimming.CharacterEllipsis;
        line.SetResourceReference(TextBlock.ForegroundProperty, quiet ? "ThemeTextSecondaryBrush" : "ThemeTextPrimaryBrush");
        return line;
    }

    public static TextBlock Glyph(string glyph, double size = 16)
    {
        var icon = new TextBlock { Text = glyph, FontSize = size, FontFamily = new System.Windows.Media.FontFamily(IconFont), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        icon.SetResourceReference(TextBlock.ForegroundProperty, "ThemeTextPrimaryBrush");
        return icon;
    }

    /// <summary>A button that is only an icon, with its name for the tip and for screen readers.</summary>
    public static Button IconButton(string glyph, string name, Action clicked)
    {
        var button = new Button
        {
            Content = glyph, FontFamily = new System.Windows.Media.FontFamily(IconFont), FontSize = 14, Width = 32, Height = 32, Padding = new Thickness(0),
            Appearance = Wpf.Ui.Controls.ControlAppearance.Transparent, BorderThickness = new Thickness(0), ToolTip = T(name),
        };
        AutomationProperties.SetName(button, T(name));
        button.Click += (_, _) => clicked();
        return button;
    }

    /// <summary>What a page says when there is nothing on it: what is so, and what will be here.</summary>
    public static void FillEmpty(StackPanel panel, string title, string? about, UIElement? answer = null)
    {
        panel.Children.Clear();
        var first = Text(T(title), Sizes.Subtitle);
        first.FontWeight = FontWeights.SemiBold;
        panel.Children.Add(first);
        if (about is not null)
        {
            var sentence = Text(about, quiet: true);
            sentence.Margin = new Thickness(0, 4, 0, 0);
            panel.Children.Add(sentence);
        }

        foreach (var line in panel.Children.OfType<TextBlock>())
            line.TextAlignment = TextAlignment.Center;
        if (answer is FrameworkElement button)
        {
            button.Margin = new Thickness(0, 16, 0, 0);
            button.HorizontalAlignment = HorizontalAlignment.Center;
            panel.Children.Add(button);
        }

        panel.Visibility = Visibility.Visible;
    }

    /// <summary>A setting as Windows' Settings shows one: an icon, a title with a line about it, and the control.</summary>
    /// <param name="below">Puts the control under the words, where they have no room beside each other.</param>
    public static Border Card(FrameworkElement window, string? glyph, string title, string? about, UIElement? control, TextBlock? aboutLine = null, bool below = false)
    {
        var row = new Grid { Style = (Style)window.FindResource("SettingRow") };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        if (glyph is not null)
            row.Children.Add(new Border { Style = (Style)window.FindResource("SettingIconFrame"), Child = new TextBlock { Text = glyph, Style = (Style)window.FindResource("SettingIconGlyph") } });
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
        words.Children.Add(new TextBlock { Text = title, Style = (Style)window.FindResource("SettingTitle") });
        if (aboutLine is not null || about is not null)
        {
            aboutLine ??= new TextBlock();
            aboutLine.Text = about ?? aboutLine.Text;
            aboutLine.Style = (Style)window.FindResource("SettingDescription");
            words.Children.Add(aboutLine);
        }

        Grid.SetColumn(words, 1);
        row.Children.Add(words);
        if (control is not null)
        {
            if (control is FrameworkElement element)
            {
                element.VerticalAlignment = VerticalAlignment.Center;
                if (AutomationProperties.GetName(element) is not { Length: > 0 } && element is not Button { Content: string } and not System.Windows.Controls.Panel)
                    AutomationProperties.SetName(element, title);
            }

            if (below)
            {
                row.RowDefinitions.Add(new RowDefinition());
                row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                Grid.SetRow(control, 1);
                Grid.SetColumn(control, 1);
                Grid.SetColumnSpan(control, 2);
                if (control is FrameworkElement wide)
                {
                    wide.HorizontalAlignment = HorizontalAlignment.Left;
                    wide.Margin = new Thickness(0, 4, 0, 8);
                }
            }
            else
                Grid.SetColumn(control, 2);
            row.Children.Add(control);
        }

        return new Border { Style = (Style)window.FindResource("SettingCard"), Child = row };
    }

    /// <summary>With the units that Windows, macOS and Linux show for the same files: a thousand on a Mac, 1024 in Windows.</summary>
    public static string Size(long? bytes)
    {
        if (bytes is not { } known)
            return "";
        double step = SeparateRows ? 1024 : 1000;
        return known < step * step ? Math.Max(known > 0 ? 1 : 0, Math.Round(known / step)).ToString("0", CultureInfo.CurrentCulture) + " KB"
            : known < step * step * step ? (known / step / step).ToString(known < step * step * 100 ? "0.#" : "0", CultureInfo.CurrentCulture) + " MB"
            : (known / step / step / step).ToString("0.##", CultureInfo.CurrentCulture) + " GB";
    }

    /// <summary>A day as people say it: today, yesterday, or the date.</summary>
    public static string Day(DateTime? when, DateTime now)
    {
        if (when is not { } day)
            return "";
        int ago = (now.Date - day.Date).Days;
        return ago switch
        {
            0 => T("Today"),
            1 => T("Yesterday"),
            > 1 and < 7 => LocalizationService.Format("{0} days ago", ago),
            _ => day.ToString("d", CultureInfo.CurrentCulture),
        };
    }

    /// <summary>When an app was last used, so that it can stand alone in a row.</summary>
    public static string Used(DateTime? when, DateTime now)
    {
        if (when is not { } day)
            return "";
        int ago = (now.Date - day.Date).Days;
        return ago switch
        {
            0 => T("Used today"),
            1 => T("Used yesterday"),
            > 1 and < 7 => LocalizationService.Format("Used {0} days ago", ago),
            _ => LocalizationService.Format("Used {0}", day.ToString("d", CultureInfo.CurrentCulture)),
        };
    }

    public static string Name(AppSource source) => source switch
    {
        AppSource.Program => T("Programs"),
        AppSource.Store => T("Store apps"),
        AppSource.Portable => T("Portable apps"),
        AppSource.MacApp => T("Applications"),
        AppSource.BrewCask or AppSource.BrewFormula => "Homebrew",
        AppSource.Package => T("Packages"),
        AppSource.Scoop => "Scoop",
        AppSource.Gone => T("Leftovers"),
        _ => source.ToString(),
    };

    /// <summary>What one of them is.</summary>
    public static string One(AppSource source) => source switch
    {
        AppSource.Program => T("Program"),
        AppSource.Store => T("Store app"),
        AppSource.Portable => T("Portable app"),
        AppSource.MacApp => T("Application"),
        AppSource.BrewCask => T("Application from Homebrew"),
        AppSource.Package => T("Package"),
        _ => Name(source),
    };

    public static string TrashName => T(Trash);
    /// <summary>In the middle of a sentence, which every language words differently, so they are whole sentences.</summary>
    public static string PutBackHint => T(SeparateRows ? "What you remove goes to the Recycle Bin or a backup. It can be put back from there." : "What you remove goes to the Trash or a backup. It can be put back from there.");
}
