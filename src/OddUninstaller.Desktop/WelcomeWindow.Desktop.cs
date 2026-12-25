using System.Windows;
using System.Windows.Controls;
using OddSnap.Toolkit;
using OddSnap.UI;

namespace OddUninstaller.UI;

internal sealed partial class WelcomeWindow
{
    private static readonly double Bar = OperatingSystem.IsMacOS() ? 32 : OddSnapWindowChrome.TitleBarHeight;
    private static double AboveLogo => Bar + 12;

    /// <summary>The buttons of the system over the window, which goes on under them, so that there is no name.</summary>
    private void PutInFrame(Grid all)
    {
        WindowReveal.ShowWhenDrawn(this);
        SetResourceReference(BackgroundProperty, "SolidBackgroundFillColorBaseBrush");
        ExtendsIntoTitleBar = true;
        TitleBarHeight = Bar;
        System.Windows.Shell.WindowChrome.SetWindowChrome(this, new System.Windows.Shell.WindowChrome { CaptionHeight = Bar });
        Loaded += (_, _) =>
        {
            if (OperatingSystem.IsMacOS() && !HostApp.PopupsStayInside)
                OddUninstaller.Services.OwnApp.AddMenus(this);
        };
    }
}
