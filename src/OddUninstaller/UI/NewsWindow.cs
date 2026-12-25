using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using OddSnap.Helpers;
using OddSnap.Services;
using OddSnap.UI;
using OddUninstaller.Services;

namespace OddUninstaller.UI;

/// <summary>What changed in this version, shown once after an update.</summary>
internal sealed class NewsWindow : WhatsNewWindow
{
    private NewsWindow(string notes)
    {
        Title = LocalizationService.Format("New in {0}", Updates.Version);
        Width = 480;
        MaxHeight = 560;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        OddSnapWindowChrome.Apply(this);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        FontFamily = UiChrome.UiFontFamily;
        var content = Build(notes);
        Content = content;
        UiScale.ApplyToWindow(this, content, scaleWindowBounds: true);
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape)
                return;
            e.Handled = true;
            Close();
        };
    }

    public static void Show(Window owner, string notes) => new NewsWindow(notes) { Owner = owner }.Show();

    internal static NewsWindow Create(string notes) => new(notes);

    private Border Build(string notes)
    {
        var lines = new StackPanel { Margin = WindowParts.Edge };
        var title = Parts.Text(Title, Sizes.Subtitle);
        title.FontWeight = FontWeights.SemiBold;
        title.Margin = new Thickness(0, 0, 0, 12);
        lines.Children.Add(title);
        foreach (var line in notes.Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0))
        {
            bool heading = line.StartsWith('#'), point = line.StartsWith("- ", StringComparison.Ordinal);
            var text = Parts.Text(heading ? line.TrimStart('#', ' ') : point ? "•  " + line[2..] : line);
            if (heading)
                text.FontWeight = FontWeights.SemiBold;
            text.Margin = new Thickness(0, heading ? 8 : 0, 0, 6);
            lines.Children.Add(text);
        }

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition());
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = lines });
        var close = WindowParts.Answer("OK", Close, does: true, cancels: true);
        close.IsDefault = true;
        var footer = WindowParts.Footer(null, close);
        Grid.SetRow(footer, 1);
        root.Children.Add(footer);
        var card = new Border { BorderThickness = Look.Outline, Child = root };
        card.SetResourceReference(Border.BackgroundProperty, "SolidBackgroundFillColorBaseBrush");
        card.SetResourceReference(Border.BorderBrushProperty, "SurfaceStrokeColorFlyoutBrush");
        return card;
    }
}
