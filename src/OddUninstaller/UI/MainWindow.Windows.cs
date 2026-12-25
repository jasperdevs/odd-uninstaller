using OddSnap.UI;

namespace OddUninstaller.UI;

public partial class MainWindow
{
    partial void ApplyFrame()
    {
        nint window = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        if (window == 0)
            return;
        OddSnap.Native.Dwm.TrySetWindowCornerPreference(window, OddSnap.Native.Dwm.DWMWCP_ROUND);
        OddSnap.Native.Dwm.TrySetImmersiveDarkMode(window, Theme.IsDark);
        OddSnapWindowChrome.SetTitleBarHeight(this, OddSnapWindowChrome.TitleBarHeight * UiScale.Current);
    }
}
