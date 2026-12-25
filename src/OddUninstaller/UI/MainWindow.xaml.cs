using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using OddSnap.Services;
using OddSnap.UI;
using OddSnap.UI.Controls;
using OddUninstaller.Engine;
using OddUninstaller.Services;
using DragEventArgs = System.Windows.DragEventArgs;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using RadioButton = System.Windows.Controls.RadioButton;

namespace OddUninstaller.UI;

/// <summary>The one window of the app: a menu on the left as in OddSnap's Settings, and the page beside it.</summary>
public partial class MainWindow : Window
{
    private const double NarrowBelowWidth = 760, MaxPageWidth = 1000;

    private readonly UninstallEngine _engine;
    private readonly Settings _settings;
    private readonly AppIcons _icons;
    private readonly CancellationTokenSource _closing = new();
    private bool? _narrow;
    private bool _menuOpen;
    private RadioButton _currentTab;
    private int _filling;

    internal MainWindow(UninstallEngine engine, Settings settings, IReadOnlyList<string> dropped, AppIcons? icons = null)
    {
        (_engine, _settings) = (engine, settings);
        _icons = icons ?? new AppIcons(Dispatcher);
        InitializeComponent();
        Icon = Parts.WindowIcon;
        _currentTab = AppsTab;
        SetResourceReference(ForegroundProperty, "ThemeTextPrimaryBrush");
        UiScale.ApplyToWindow(this, OuterBorder, true);
        WindowReveal.ShowWhenDrawn(this);
        OddSnapWindowChrome.ExtendIntoTitleBar(this);
        SourceInitialized += (_, _) => ApplyFrame();
        ApplyColors();
        Theme.Changed += ApplyColors;
        _ = new SlidingIndicator(NavIndicator, NavItems, System.Windows.Controls.Orientation.Vertical);
        SidebarVersionText.Text = "v" + Updates.Version;
        SetUpApps();
        SetUpRemoval();
        LocalizationService.ApplyTo(this);
        AutomationProperties.SetName(SearchBox, Parts.T("Find an app"));
        ApplySidebarMode(narrow: false);
        SizeChanged += (_, _) => UpdateResponsiveLayout();
        PageHost.SizeChanged += (_, _) => FitPagesToWidth();
        Loaded += (_, _) =>
        {
            MenuChanged();
            _ = LoadAppsAsync(dropped);
            _ = LookForNewsAsync();
        };
        PreviewKeyDown += HandleKeys;
        Closing += (_, e) =>
        {
            // In the middle of it the files would be gone and the history not written. It closes when that is done.
            if (IsCleaning || _undoing.Count > 0)
            {
                e.Cancel = _closeWhenDone = true;
                return;
            }

            if (_removal is not { } removal || _closeWhenDone)
                return;
            if (removal.Items.FirstOrDefault(item => item.State is RemovalState.Closing or RemovalState.Removing) is { } running)
                e.Cancel = !Ask(LocalizationService.Format("{0} is still being removed", running.App.Name), "Its uninstaller goes on without this window. You won't see what it leaves behind.", "Close anyway");
            else if (_choosing && removal.Items.Any(item => item.Begun is not null))
                e.Cancel = !Ask("Close without cleaning up?", "What is left behind stays, and OddUninstaller can't find it again later.", "Close anyway");
        };
        Closed += (_, _) =>
        {
            _closing.Cancel();
            _removal?.Stop.Cancel();
            Theme.Changed -= ApplyColors;
        };
    }

    private bool _closeWhenDone;

    /// <summary>Whether closing has something to ask or to wait for.</summary>
    internal bool IsBusy => _removal is not null || IsCleaning || _undoing.Count > 0;

    private void CloseIfAsked()
    {
        if (_closeWhenDone && !IsCleaning && _undoing.Count == 0)
            Dispatcher.BeginInvoke(Close);
    }

    // The menu

    private void TabChanged(object sender, RoutedEventArgs e)
    {
        if (!IsInitialized || PageHost is null || RemovalPage is null)
            return;
        var opened = (RadioButton)sender;
        var pages = NavItems.Children.OfType<RadioButton>().ToList();
        bool forward = pages.IndexOf(opened) >= pages.IndexOf(_currentTab);
        _currentTab = opened;
        ShowPage(forward);
        SetMenuOpen(false);
    }

    /// <summary>A removal takes the place of the list until it is done with; the other pages can be opened meanwhile.</summary>
    private void ShowPage(bool forward)
    {
        FrameworkElement page = _currentTab == _removalTab && (_removal is not null || _looking || _details is not null) ? RemovalPage
            : _currentTab == AppsTab ? AppsPage : _currentTab == LeftoversTab ? LeftoversPage : _currentTab == HistoryTab ? HistoryPage : _currentTab == SettingsTab ? SettingsPage : AboutPage;
        if (page == LeftoversPage)
            FillLeftovers();
        else if (page == HistoryPage)
            FillHistory();
        else if (page == SettingsPage)
            FillSettings();
        else if (page == AboutPage)
            FillAbout();
        foreach (var other in new FrameworkElement[] { AppsPage, RemovalPage, LeftoversPage, HistoryPage, SettingsPage, AboutPage })
            other.Visibility = other == page ? Visibility.Visible : Visibility.Collapsed;
        PageTitleText.Text = page == RemovalPage ? _removalTitle : _currentTab.Content as string ?? "";
        FitPagesToWidth();
        PageTransition.EnterPage(page, forward);
        MenuChanged();
    }

    private void Open(RadioButton tab)
    {
        if (tab.IsChecked == true)
            ShowPage(forward: true);
        else
            tab.IsChecked = true;
    }

    private void UpdateResponsiveLayout()
    {
        bool narrow = ActualWidth < NarrowBelowWidth * UiScale.Current && Look.SystemMenuWidth == 0;
        if (_narrow != narrow)
            ApplySidebarMode(narrow);
        FitPagesToWidth();
    }

    /// <summary>Pages are as wide as the window allows, up to a comfortable reading width.</summary>
    private void FitPagesToWidth()
    {
        foreach (var page in new[] { LeftoversPage, HistoryPage, SettingsPage, AboutPage })
            if (page.Content is FrameworkElement content && PageHost.ActualWidth > 0)
                content.Margin = new Thickness(0, 0, Math.Max(0, PageHost.ActualWidth - 48 - MaxPageWidth), 24);
        double beside = Math.Max(0, PageHost.ActualWidth - 48 - MaxPageWidth);
        _steps.Margin = new Thickness(0, 0, beside, 24);
        _answers.Padding = new Thickness(24, 12, 24 + beside, 12);
    }

    /// <summary>On a Mac the menu is a panel of glass that reaches to the top of the window.</summary>
    partial void PutSidebarOnGlass(bool narrow);

    /// <summary>The page, a word or the colors of the menu are others now. For a system that shows the menu by itself.</summary>
    partial void MenuChanged();

    /// <summary>The search box where the system draws the menu.</summary>
    partial void FocusSystemSearch(ref bool found);

    internal void OpenSettings() => Open(SettingsTab);

    internal void OpenAbout() => Open(AboutTab);

    /// <summary>Rounded corners and a dark frame, where the system does not do that by itself.</summary>
    partial void ApplyFrame();

    private void ApplySidebarMode(bool narrow)
    {
        _narrow = narrow;
        Grid.SetColumnSpan(SidebarPane, narrow ? 2 : 1);
        if (narrow)
            SidebarPane.SetResourceReference(Border.BackgroundProperty, "SolidBackgroundFillColorQuarternaryBrush");
        else
            SidebarPane.Background = null;
        PutSidebarOnGlass(narrow);
        SortLabel.Visibility = narrow ? Visibility.Collapsed : Visibility.Visible;
        MenuButton.Visibility = SearchButton.Visibility = narrow ? Visibility.Visible : Visibility.Collapsed;
        SetMenuOpen(false);
    }

    /// <summary>Only matters in a narrow window; in a wide one the menu is always there.</summary>
    private void SetMenuOpen(bool open)
    {
        bool slide = open && !_menuOpen && !Motion.Disabled;
        _menuOpen = open;
        SidebarPane.Visibility = Look.SystemMenuWidth > 0 ? Visibility.Hidden : open || _narrow == false ? Visibility.Visible : Visibility.Collapsed;
        MenuDismissArea.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        SidebarOffset.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty, slide ? Motion.FromTo(-SidebarPane.Width, 0, 200, Motion.SmoothOut) : null);
    }

    private void MenuButton_Click(object sender, RoutedEventArgs e)
    {
        SetMenuOpen(!_menuOpen);
        if (_menuOpen)
            _currentTab.Focus();
    }

    private void SearchButton_Click(object sender, RoutedEventArgs e) => FocusSearch();
    private void MenuDismissArea_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) => SetMenuOpen(false);

    private void FocusSearch()
    {
        bool found = false;
        FocusSystemSearch(ref found);
        if (found)
            return;
        if (_narrow == true)
        {
            SetMenuOpen(true);
            UpdateLayout(); // it can't have the keyboard before it is there
        }

        SearchBox.Focus();
        SearchBox.SelectAll();
    }

    private void HandleKeys(object sender, KeyEventArgs e)
    {
        bool command = Keyboard.Modifiers is ModifierKeys.Control or ModifierKeys.Windows;
        if (command && e.Key == Key.F)
            FocusSearch();
        else if (e.Key == Key.F5 || command && e.Key == Key.R)
            _ = LoadAppsAsync([]);
        else if (e.Key == Key.Escape && _menuOpen)
            SetMenuOpen(false);
        else if (e.Key == Key.Escape && _details is not null && _currentTab == AppsTab)
            LeaveDetails();
        else if (command && e.Key == Key.A && AppsPage.IsVisible && !SearchBox.IsKeyboardFocusWithin)
            _list.TickAll();
        else
            return;
        e.Handled = true;
    }

    // Colors

    private void ApplyColors()
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(ApplyColors);
            return;
        }

        Theme.ApplyTo(Resources);
        SidebarLogo.Source = Parts.Logo;
        ApplyFrame();
        MenuChanged();
    }

    // Dropped on the window

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = _removal is null && !_looking && e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop) ? System.Windows.DragDropEffects.Link : System.Windows.DragDropEffects.None;
        e.Handled = true;
    }

    private void Window_Drop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        if (e.Data.GetData(System.Windows.DataFormats.FileDrop) is string[] files)
            Dropped(files);
    }

    /// <summary>Not at once: the program it came from waits for the drop to end.</summary>
    internal void Dropped(string[] files)
    {
        if (_removal is null && !_looking)
            Dispatcher.BeginInvoke(() => RemoveFiles(files));
    }

    /// <summary>What came before the list was there. Without the list an installed app looks like a folder that nobody installed.</summary>
    private readonly List<string> _early = [];

    internal void RemoveFiles(IReadOnlyList<string> files)
    {
        if (!_loaded)
        {
            _early.AddRange(files);
            return;
        }

        var found = files.Select(file => _engine.FromPath(file, _apps)).OfType<InstalledApp>().DistinctBy(app => app.Id).ToList();
        Open(AppsTab);
        if (found.Count > 0)
            _ = StartRemovalAsync(found);
        else
            Tell("This is not an app", "OddUninstaller found no app in what you dropped. Drop an app, its shortcut, or its folder.");
    }
}
