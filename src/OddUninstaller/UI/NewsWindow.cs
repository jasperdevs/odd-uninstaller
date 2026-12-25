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
/// What changed in this version, once after an update: a small window at the lower right, as in the other apps of the
/// family. It never takes the keyboard from what somebody is doing.
/// </summary>
internal sealed class NewsWindow : WhatsNewWindow
{
    private NewsWindow(string notes)
    {
        Title = LocalizationService.Format("What's new in {0}", "OddUninstaller v" + Updates.Version);
        Width = Sizes.DialogWidth;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        OddSnapWindowChrome.Apply(this);
        WindowStartupLocation = WindowStartupLocation.Manual;
        FontFamily = UiChrome.UiFontFamily;
        var content = Build(notes);
        Content = content;
        UiScale.ApplyToWindow(this, content, scaleWindowBounds: true);
        SizeChanged += (_, _) => PutInCorner();
        Loaded += (_, _) => PutInCorner();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape)
                return;
            e.Handled = true;
            Close();
        };
    }

    internal static NewsWindow Create(string notes) => new(notes);

    private void PutInCorner()
    {
        var area = SystemParameters.WorkArea;
        Left = area.Right - ActualWidth - 16;
        Top = area.Bottom - ActualHeight - 16;
    }

    private Border Build(string notes)
    {
        var logo = new System.Windows.Controls.Image { Source = Parts.Logo, Width = 32, Height = 32, Margin = new Thickness(0, 0, 12, 0) };
        var title = Parts.Text(Title, Sizes.Subtitle);
        title.FontWeight = FontWeights.SemiBold;
        title.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level1);
        DockPanel.SetDock(logo, Dock.Left);
        var head = new DockPanel { Margin = new Thickness(24, 20, 24, 16), Children = { logo, title } };

        var lines = new StackPanel { Margin = new Thickness(24, 0, 24, 0) };
        foreach (var line in notes.Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0))
        {
            bool heading = line.StartsWith('#'), point = line.StartsWith("- ", StringComparison.Ordinal);
            var text = Parts.Text(heading ? line.TrimStart('#', ' ') : point ? line[2..] : line);
            if (heading)
                text.FontWeight = FontWeights.SemiBold;
            if (!point)
            {
                text.Margin = new Thickness(0, heading && lines.Children.Count > 0 ? 8 : 0, 0, 8);
                lines.Children.Add(text);
                continue;
            }

            var dot = Parts.Text("•");
            dot.Width = 16;
            DockPanel.SetDock(dot, Dock.Left);
            lines.Children.Add(new DockPanel { Margin = new Thickness(0, 0, 0, 8), Children = { dot, text } });
        }

        LocalizationService.SetIsLeftToRight(lines, true); // the notes are in English
        var close = WindowParts.Answer("Close", Close, does: true, cancels: true);
        var all = new StackPanel { Children = { head, new ScrollViewer { MaxHeight = 260, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = lines }, WindowParts.Footer(null, close) } };
        var card = new Border { BorderThickness = Look.Outline, Child = all };
        card.SetResourceReference(Border.BackgroundProperty, "SolidBackgroundFillColorBaseBrush");
        card.SetResourceReference(Border.BorderBrushProperty, "SurfaceStrokeColorFlyoutBrush");
        return card;
    }
}
