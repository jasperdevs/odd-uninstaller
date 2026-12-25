using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using OddUninstaller.Engine;
using OddUninstaller.UI;
using Xunit;
using ButtonBase = System.Windows.Controls.Primitives.ButtonBase;
using ComboBox = System.Windows.Controls.ComboBox;
using Control = System.Windows.Controls.Control;
using RadioButton = System.Windows.Controls.RadioButton;
using TextBox = System.Windows.Controls.TextBox;

namespace OddUninstaller.Tests;

/// <summary>Whoever uses no mouse gets everywhere with Tab, and a screen reader has a word for all of it.</summary>
[Collection("App")]
public class KeyboardTests
{
    [Fact]
    public void TabReachesEverythingAndEverythingHasAName() => AppThread.Run(() =>
    {
        using var system = Demo.Create(SystemKind.Windows);
        AppThread.UseLook(SystemKind.Windows, true);
        var window = DemoWindow.Make(system, null, 940, 680, null);
        window.Show();
        try
        {
            WindowTests.Until(() => window.Apps.Count > 0 && window.Apps.All(app => app.SizeBytes is not null));
            var welcome = new WelcomeWindow(window, new OddUninstaller.Services.Settings()) { ShowInTaskbar = false };
            welcome.Show();
            Check(welcome, "First start", atLeast: 2);
            welcome.Close();
            Check(window, "Apps");
            window.List.FocusFirst();
            Press(window, Key.Down);
            Press(window, Key.Space);
            Assert.True(Shows(window, "1 app selected"), "Space ticks the row");
            Press(window, Key.Space);
            Assert.False(Shows(window, "1 app selected"), "Space again takes it back");
            window.List.Tick(window.Apps[2].Id, true);
            Check(window, "Apps, one selected");
            _ = window.ShowDetailsAsync(window.Apps.Single(app => app.Name == "Inkwell"));
            WindowTests.Until(() => Shows(window, "Looking changes nothing."));
            Check(window, "Details");
            WindowTests.Click(window, "Back to apps");
            window.LeftoversTab.IsChecked = true;
            AppThread.Settle();
            Check(window, "Leftovers");
            _ = window.LookForGoneAsync(null);
            WindowTests.Until(() => Shows(window, "selected"));
            Check(window, "What is left of others");
            WindowTests.Click(window, "Cancel");
            window.HistoryTab.IsChecked = true;
            AppThread.Settle();
            Check(window, "History");
            window.SettingsTab.IsChecked = true;
            AppThread.Settle();
            Check(window, "Settings");
            window.AboutTab.IsChecked = true;
            AppThread.Settle();
            Check(window, "About");
        }
        finally { window.Close(); }
    });

    private static bool Shows(Window window, string text) => All(window).OfType<TextBlock>().Any(one => one.IsVisible && one.Text.Contains(text, StringComparison.Ordinal));

    private static void Check(Window window, string page, int atLeast = 4)
    {
        AppThread.Settle();
        var reached = new HashSet<object>();
        window.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
        for (int i = 0; i < 400 && Keyboard.FocusedElement is UIElement focused && reached.Add(focused); i++)
        {
            focused.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
            AppThread.Settle();
        }

        Assert.True(reached.Count >= atLeast, $"{page}: Tab reaches {reached.Count}");
        var problems = new List<string>();
        foreach (var one in All(window).OfType<Control>().Where(one => one is (ButtonBase or ComboBox or TextBox) && one.IsVisible && one.IsEnabled && one.TemplatedParent is null && one.Tag as string != "Close"))
        {
            string name = UIElementAutomationPeer.CreatePeerForElement(one)?.GetName() ?? "";
            string what = $"{one.GetType().Name} \"{name}\" {one.Name}";
            // Icons are letters of a font, which nobody can read out.
            if (string.IsNullOrWhiteSpace(name) || name.Any(letter => letter is >= '\uE000' and <= '\uF8FF'))
                problems.Add("no name: " + what);
            // The arrows go through the entries of the menu, and Space on the row of an app ticks its box.
            if (one is not RadioButton && !reached.Contains(one) && !(one is CheckBox { IsTabStop: false } && Around(one).Any(reached.Contains)))
                problems.Add("Tab doesn't reach: " + what);
        }

        Assert.True(problems.Count == 0, page + "\n" + string.Join('\n', problems.Distinct().Take(20)) + "\nreached: " + string.Join(", ", reached.OfType<Control>().Take(30).Select(one => one.GetType().Name)));
    }

    private static IEnumerable<DependencyObject> Around(DependencyObject inner)
    {
        for (var one = VisualTreeHelper.GetParent(inner); one is not null; one = VisualTreeHelper.GetParent(one))
            yield return one;
    }

    private static void Press(Window window, Key key)
    {
        var source = PresentationSource.FromVisual(window)!;
        foreach (var kind in new[] { Keyboard.PreviewKeyDownEvent, Keyboard.KeyDownEvent })
        {
            var e = new System.Windows.Input.KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key) { RoutedEvent = kind };
            (Keyboard.FocusedElement as UIElement)!.RaiseEvent(e);
            if (e.Handled)
                break;
        }

        AppThread.Settle();
    }

    private static IEnumerable<DependencyObject> All(DependencyObject root)
    {
        yield return root;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            foreach (var inner in All(VisualTreeHelper.GetChild(root, i)))
                yield return inner;
    }
}
