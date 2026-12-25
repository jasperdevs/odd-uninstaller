using System.Windows;
using System.Windows.Controls;
using OddSnap.Toolkit;
using OddSnap.UI;

namespace OddUninstaller.UI;

/// <summary>The menu as the system has it: drawn by macOS itself, or a panel over the whole height. After OddSnap's Settings.</summary>
public partial class MainWindow : IWindowMenuOwner
{
    private readonly List<int> _visited = [];
    private int _visit = -1;
    private bool? _isRightToLeft;
    private static byte[]? _menuLogo;
    private static bool _menuLogoIsDark;

    /// <summary>What the system was last told to draw.</summary>
    internal WindowMenu? SystemMenu { get; private set; }

    private List<System.Windows.Controls.RadioButton> MenuPages => [.. NavItems.Children.OfType<System.Windows.Controls.RadioButton>()];

    private bool _hasMenus;

    partial void FocusSystemSearch(ref bool found) => found = Look.SystemMenuWidth > 0 && !HostApp.PopupsStayInside && Host is not null
        && OddUninstaller.Services.OwnApp.FocusSearch(new System.Windows.Interop.WindowInteropHelper(this).Handle);

    partial void MenuChanged()
    {
        if (!_hasMenus && IsLoaded && OperatingSystem.IsMacOS() && !HostApp.PopupsStayInside && Host is { } host)
        {
            _hasMenus = true;
            OddUninstaller.Services.OwnApp.AddMenus(this, host, host.Surface.View);
        }

        if (Look.SystemMenuWidth == 0 || !IsLoaded)
            return;
        var pages = MenuPages;
        int open = pages.FindIndex(page => page.IsChecked == true);
        if (_visit < 0 || _visited[_visit] != open)
        {
            _visited.RemoveRange(_visit + 1, _visited.Count - _visit - 1);
            _visited.Add(open);
            _visit++;
        }

        var items = new List<WindowMenuItem>();
        bool newGroup = false;
        foreach (UIElement child in NavItems.Children)
        {
            if (child is System.Windows.Controls.RadioButton page)
                items.Add(new WindowMenuItem((string)page.Tag, page.Content as string ?? "", newGroup));
            newGroup = child is not System.Windows.Controls.RadioButton;
        }

        SystemMenu = new WindowMenu(this, items)
        {
            Chosen = open,
            Title = PageTitleText.Text,
            AppName = "OddUninstaller",
            AppVersion = SidebarVersionText.Text,
            AppPicture = MenuLogo(),
            Search = SearchBox.Text,
            SearchHint = SearchBox.PlaceholderText,
            CanGoBack = _visit > 0,
            CanGoForward = _visit < _visited.Count - 1,
            IsDark = Theme.IsDark
        };
        if (new System.Windows.Interop.WindowInteropHelper(this).Handle is not 0 and var window)
            Desktop.Current.SetMenu(window, SystemMenu);
    }

    private static byte[] MenuLogo()
    {
        if (_menuLogo is null || _menuLogoIsDark != Theme.IsDark)
        {
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create((System.Windows.Media.Imaging.BitmapSource)Parts.Logo));
            using var png = new System.IO.MemoryStream();
            encoder.Save(png);
            (_menuLogo, _menuLogoIsDark) = (png.ToArray(), Theme.IsDark);
        }

        return _menuLogo;
    }

    void IWindowMenuOwner.Open(int item) => Open(MenuPages[item]);

    void IWindowMenuOwner.Go(bool back)
    {
        int visit = _visit + (back ? -1 : 1);
        if (visit < 0 || visit >= _visited.Count)
            return;
        _visit = visit;
        Open(MenuPages[_visited[visit]]);
    }

    void IWindowMenuOwner.Search(string text) => SearchBox.Text = text;

    bool IWindowMenuOwner.SearchKey(MenuKey key)
    {
        if (key == MenuKey.Escape)
            return false; // the box empties itself
        _list.FocusFirst();
        return true;
    }

    /// <summary>The room for the menu of the system.</summary>
    private void MakeRoomForSystemMenu()
    {
        double scale = UiScale.Current;
        MinWidth = Look.SystemMenuWidth + 484 * scale;
        SidebarPane.Width = Look.SystemMenuWidth / scale;
        Grid.SetRow(SidebarPane, 0);
        Grid.SetRowSpan(SidebarPane, 2);
        // The toolbar has the same height at every scale. The page begins 8 below it, and 48 of that is its own.
        ((Grid)TitleStrip.Parent!).RowDefinitions[0].Height = new GridLength(Math.Max(0, 60 / scale - 48));
        TitleText.Visibility = PageTitleText.Visibility = Visibility.Collapsed;
    }

    partial void PutSidebarOnGlass(bool narrow)
    {
        if (Desktop.Current.IsRightToLeft is { } rightToLeft && rightToLeft != _isRightToLeft)
            OddSnap.Services.LocalizationService.KeepSides((Grid)SidebarPane.Parent!, (_isRightToLeft = rightToLeft).Value);
        if (Look.SystemMenuWidth > 0)
        {
            MakeRoomForSystemMenu();
            return;
        }

        var glass = Desktop.Current.Glass;
        if (SystemLook.IsMac && glass == GlassKind.None)
            return;
        bool panel = glass == GlassKind.Liquid && !OperatingSystem.IsMacOSVersionAtLeast(27);
        SidebarPane.SetResourceReference(Border.BackgroundProperty, "SidebarBackgroundBrush");
        SidebarPane.CornerRadius = new CornerRadius(panel ? 18 : 0);
        SidebarPane.Margin = new Thickness(panel ? 8 : 0);
        Grid.SetRow(SidebarPane, narrow ? 1 : 0);
        Grid.SetRowSpan(SidebarPane, narrow ? 1 : 2);
        SidebarPane.Padding = new Thickness(10, narrow || !SystemLook.IsMac ? 10 : panel ? 46 : glass == GlassKind.Liquid ? 52 : 40, 10, 0);
        // The page beside the menu starts next to the window buttons, a narrow one below them.
        ((Grid)TitleStrip.Parent!).RowDefinitions[0].Height = new GridLength(narrow ? OddSnapWindowChrome.TitleBarHeight : 14);
        System.Windows.Controls.Panel.SetZIndex(TitleStrip, 22);
        TitleText.Visibility = narrow ? Visibility.Visible : Visibility.Collapsed;
    }
}
