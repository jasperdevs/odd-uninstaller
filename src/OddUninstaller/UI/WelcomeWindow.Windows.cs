using System.Windows;
using System.Windows.Controls;
using OddSnap.UI;

namespace OddUninstaller.UI;

internal sealed partial class WelcomeWindow
{
    private const double AboveLogo = 28;

    /// <summary>Only a button to close at the top, and no name.</summary>
    private void PutInFrame(Grid all)
    {
        OddSnapWindowChrome.Apply(this);
        var close = new System.Windows.Controls.Button { Style = (Style)FindResource("OwnTitleBarButton"), Content = "\uE8BB", Tag = "Close", HorizontalAlignment = System.Windows.HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Height = 32, IsTabStop = false };
        System.Windows.Automation.AutomationProperties.SetName(close, Parts.T("Close"));
        close.Click += (_, _) => Close();
        all.Children.Add(close);
        MouseLeftButtonDown += (_, e) =>
        {
            if (e.ButtonState == System.Windows.Input.MouseButtonState.Pressed)
                DragMove();
        };
    }
}
