using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using OddSnap.Helpers;
using OddUninstaller.Engine;
using OddUninstaller.Services;
using Button = Wpf.Ui.Controls.Button;
using CheckBox = System.Windows.Controls.CheckBox;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Image = System.Windows.Controls.Image;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using Orientation = System.Windows.Controls.Orientation;

namespace OddUninstaller.UI;

/// <summary>
/// The list of apps. Only the rows that can be seen exist, so that a computer with two thousand packages scrolls as
/// smoothly as one with twenty.
/// </summary>
internal sealed class AppList : Grid
{
    private const double RowHeight = 64;
    private static readonly double Gap = Parts.SeparateRows ? 4 : 0;
    private const double ShowsSizeFrom = 440, ShowsUseFrom = 600, ShowsDateFrom = 780;

    private readonly ScrollViewer _scroller = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Padding = new Thickness(24, 0, 24, 0), Focusable = false };
    private readonly Canvas _canvas = new() { VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly Border _box = new() { VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 0, 0, 24) };
    private readonly Dictionary<int, Row> _shown = [];
    private readonly Stack<Row> _free = [];
    private readonly AppIcons _icons;
    private IReadOnlyList<InstalledApp> _apps = [];
    private readonly HashSet<string> _ticked = new(StringComparer.Ordinal);

    public event Action<InstalledApp>? RemoveClicked;
    public event Action? TicksChanged;
    /// <summary>Somebody wants to know what else can be done with this app. Beside the button, or null for the mouse.</summary>
    public event Action<InstalledApp, UIElement?>? MenuAsked;

    public AppList(AppIcons icons, FrameworkElement window)
    {
        _icons = icons;
        _box.Child = _canvas;
        if (!Parts.SeparateRows)
        {
            _box.SetResourceReference(Border.BackgroundProperty, "CardBackgroundFillColorDefaultBrush");
            _box.CornerRadius = window.TryFindResource("ControlCornerRadius") is CornerRadius corner ? corner : new CornerRadius(8);
        }

        _scroller.Content = _box;
        Children.Add(_scroller);
        _scroller.ScrollChanged += (_, _) => ShowRows();
        SizeChanged += (_, _) => ShowRows();
        _canvas.SizeChanged += (_, _) => ShowRows();
        PreviewKeyDown += Moved;
    }

    public DateTime Now { get; set; } = DateTime.Now;

    /// <summary>What the list is in the order of. That is always there, in a small window under the name.</summary>
    public SortBy Sort { get; set; }

    /// <summary>A row was clicked twice.</summary>
    public event Action<InstalledApp>? Opened;

    public IReadOnlyCollection<string> Ticked => _ticked;
    /// <summary>As they are shown.</summary>
    public IReadOnlyList<InstalledApp> Apps => _apps;
    /// <summary>The row that was ticked last. With Shift, all from there on are.</summary>
    private string? _lastTicked;

    public void Show(IReadOnlyList<InstalledApp> apps, bool toTop)
    {
        _apps = apps;
        _canvas.Height = Math.Max(0, apps.Count * (RowHeight + Gap) - Gap);
        _box.Visibility = apps.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        foreach (var row in _shown.Values)
            Free(row);
        _shown.Clear();
        if (toTop)
            _scroller.ScrollToTop();
        ShowRows();
    }

    /// <summary>The same apps in the same order, of which more is known now. No row moves, and the keyboard stays where it is.</summary>
    public void Update(IReadOnlyList<InstalledApp> apps)
    {
        _apps = apps;
        foreach (var (at, row) in _shown)
            if (!ReferenceEquals(row.App, apps[at]))
                row.Show(apps[at], at);
    }

    public void Tick(string id, bool on)
    {
        if (!(on ? _ticked.Add(id) : _ticked.Remove(id)))
            return;
        foreach (var row in _shown.Values)
            row.ShowTick(_ticked);
        TicksChanged?.Invoke();
    }

    /// <summary>Everything that is shown and can be removed. When it is all ticked already, none of it.</summary>
    public void TickAll()
    {
        var all = _apps.Where(app => !app.IsProtected).Select(app => app.Id).ToList();
        if (all.TrueForAll(_ticked.Contains))
            _ticked.ExceptWith(all);
        else
            _ticked.UnionWith(all);
        foreach (var row in _shown.Values)
            row.ShowTick(_ticked);
        TicksChanged?.Invoke();
    }

    private void Clicked(InstalledApp app)
    {
        bool on = !_ticked.Contains(app.Id);
        int from = _apps.ToList().FindIndex(one => one.Id == _lastTicked), to = _apps.ToList().FindIndex(one => one.Id == app.Id);
        if (Keyboard.Modifiers == ModifierKeys.Shift && from >= 0 && to >= 0)
        {
            _ticked.UnionWith(_apps.Skip(Math.Min(from, to)).Take(Math.Abs(from - to) + 1).Where(one => !one.IsProtected).Select(one => one.Id));
            foreach (var row in _shown.Values)
                row.ShowTick(_ticked);
            TicksChanged?.Invoke();
        }
        else
            Tick(app.Id, on);
        _lastTicked = app.Id;
    }

    public void ClearTicks()
    {
        _ticked.Clear();
        foreach (var row in _shown.Values)
            row.ShowTick(_ticked);
        TicksChanged?.Invoke();
    }

    /// <summary>Forgets ticks of what is not installed anymore.</summary>
    public void KeepTicks(IEnumerable<string> installed)
    {
        int before = _ticked.Count;
        _ticked.IntersectWith(installed);
        if (_ticked.Count != before)
            TicksChanged?.Invoke();
    }

    private void Free(Row row)
    {
        row.App = null;
        row.Box.Visibility = Visibility.Collapsed;
        _free.Push(row);
    }

    private void ShowRows()
    {
        double width = _canvas.ActualWidth;
        if (width <= 0 || _scroller.ActualHeight <= 0)
            return;
        // One more on each side, so that the keyboard finds the next one.
        int first = Math.Max(0, (int)(_scroller.VerticalOffset / (RowHeight + Gap)) - 1);
        int last = Math.Min(_apps.Count - 1, (int)((_scroller.VerticalOffset + _scroller.ActualHeight) / (RowHeight + Gap)) + 1);
        foreach (var (at, row) in _shown.Where(one => one.Key < first || one.Key > last).ToList())
        {
            // The one with the keyboard stays, or the keyboard would be nowhere.
            if (row.Box.IsKeyboardFocusWithin && at < _apps.Count)
                continue;
            _shown.Remove(at);
            Free(row);
        }

        for (int i = first; i <= last; i++)
        {
            if (!_shown.TryGetValue(i, out var row))
            {
                if (!_free.TryPop(out row))
                {
                    row = new Row(this);
                    _canvas.Children.Add(row.Box);
                }

                _shown[i] = row;
                row.Show(_apps[i], i);
                Canvas.SetTop(row.Box, i * (RowHeight + Gap));
            }

            row.Fit(width, i == _apps.Count - 1);
        }
    }

    /// <summary>The arrows go through the rows, Space ticks and Delete removes.</summary>
    private void Moved(object sender, KeyEventArgs e)
    {
        if (_shown.FirstOrDefault(one => one.Value.Box.IsKeyboardFocusWithin) is not { Value: { App: { } app } row, Key: var at })
            return;
        int page = Math.Max(1, (int)(_scroller.ActualHeight / (RowHeight + Gap)) - 1);
        int? target = e.Key switch { Key.Down => at + 1, Key.Up => at - 1, Key.PageDown => at + page, Key.PageUp => at - page, Key.Home => 0, Key.End => _apps.Count - 1, _ => null };
        if (target is { } next)
            Focus(Math.Clamp(next, 0, _apps.Count - 1));
        else if (e.Key == Key.Space && row.Box.IsKeyboardFocused && !app.IsProtected)
            Tick(app.Id, !_ticked.Contains(app.Id));
        else if (e.Key == Key.Apps || e.Key == Key.F10 && Keyboard.Modifiers == ModifierKeys.Shift)
            MenuAsked?.Invoke(app, row.More);
        else if (e.Key is Key.Delete or Key.Enter && row.Box.IsKeyboardFocused && !app.IsProtected)
            RemoveClicked?.Invoke(app);
        else
            return;
        e.Handled = true;
    }

    public void FocusFirst()
    {
        if (_apps.Count > 0)
            Focus(0);
    }

    public void Focus(string id)
    {
        if (_apps.ToList().FindIndex(app => app.Id == id) is >= 0 and var index)
            Focus(index);
    }

    private void Focus(int index)
    {
        double top = index * (RowHeight + Gap);
        if (top < _scroller.VerticalOffset)
            _scroller.ScrollToVerticalOffset(top);
        else if (top + RowHeight > _scroller.VerticalOffset + _scroller.ActualHeight)
            _scroller.ScrollToVerticalOffset(top + RowHeight - _scroller.ActualHeight + 8);
        UpdateLayout();
        ShowRows();
        if (_shown.TryGetValue(index, out var row))
            row.Box.Focus();
    }

    /// <summary>A border that takes the keyboard, and that a screen reader reads as an entry of a list.</summary>
    private sealed class RowBorder : Border
    {
        protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

        private sealed class Peer(RowBorder owner) : FrameworkElementAutomationPeer(owner)
        {
            protected override AutomationControlType GetAutomationControlTypeCore() => Parts.RowType;
            protected override string GetClassNameCore() => "ListItem";
            protected override bool IsControlElementCore() => true;
            protected override bool IsContentElementCore() => true;
        }
    }

    /// <summary>One app: a tick, its icon, what it is, how large, when it was used, and the button that removes it.</summary>
    private sealed class Row
    {
        private readonly AppList _list;
        private readonly CheckBox _tick = new() { VerticalAlignment = VerticalAlignment.Center, MinWidth = 0, Width = 32, Padding = new Thickness(0), Margin = new Thickness(0, 0, 4, 0), IsTabStop = false };
        private readonly Image _picture = new() { Width = 32, Height = 32, Stretch = Stretch.Uniform };
        private readonly Border _letterBox = new() { Width = 32, Height = 32, CornerRadius = new CornerRadius(4) };
        private readonly TextBlock _letter = new() { FontSize = 16, FontWeight = FontWeights.SemiBold, FontFamily = UiChrome.UiFontFamily, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        private readonly TextBlock _name = Parts.Text("", wrap: false), _about = Parts.Text("", Sizes.SmallText, quiet: true, wrap: false), _size = Parts.Text("", quiet: true, wrap: false), _used = Parts.Text("", quiet: true, wrap: false);
        private readonly Button _remove = new() { Content = Parts.T("Remove"), MinWidth = 88, Height = Sizes.ControlHeight, FontSize = Sizes.Text, VerticalAlignment = VerticalAlignment.Center };
        public Button More { get; }
        private readonly Grid _line = new();
        private readonly Border _separator = new() { Height = 1, VerticalAlignment = VerticalAlignment.Bottom, IsHitTestVisible = false };
        private bool _filling;

        public Border Box { get; } = new RowBorder { Height = RowHeight, Focusable = true, Background = System.Windows.Media.Brushes.Transparent };
        public InstalledApp? App { get; set; }

        public Row(AppList list)
        {
            _list = list;
            RenderOptions.SetBitmapScalingMode(_picture, BitmapScalingMode.HighQuality);
            foreach (double width in new[] { 0d, 44, 1, 0, 0, 0, 0 })
                _line.ColumnDefinitions.Add(new ColumnDefinition { Width = width == 0 ? GridLength.Auto : width == 1 ? new GridLength(1, GridUnitType.Star) : new GridLength(width) });
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0), Children = { _name, _about } };
            _letterBox.Child = _letter;
            _letterBox.SetResourceReference(Border.BackgroundProperty, "SubtleFillColorSecondaryBrush");
            _letter.SetResourceReference(TextBlock.ForegroundProperty, "ThemeTextSecondaryBrush");
            var icon = new Grid { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Children = { _letterBox, _picture } };
            _size.VerticalAlignment = _used.VerticalAlignment = VerticalAlignment.Center;
            _size.TextAlignment = _used.TextAlignment = TextAlignment.Right;
            _size.Width = 76;
            _used.Width = 132;
            _size.Margin = _used.Margin = new Thickness(0, 0, 16, 0);
            More = Parts.IconButton("\uE712", "More", () => { if (App is { } app) _list.MenuAsked?.Invoke(app, More); });
            More.Margin = new Thickness(4, 0, 0, 0);
            More.VerticalAlignment = VerticalAlignment.Center;
            UIElement[] parts = [_tick, icon, words, _used, _size, _remove, More];
            for (int i = 0; i < parts.Length; i++)
            {
                SetColumn(parts[i], i);
                _line.Children.Add(parts[i]);
            }

            _line.Margin = new Thickness(16, 0, 12, 0);
            var inside = new Grid { Children = { _line } };
            if (Parts.SeparateRows)
            {
                Box.SetResourceReference(Border.BackgroundProperty, "CardBackgroundFillColorDefaultBrush");
                Box.SetResourceReference(Border.BorderBrushProperty, "CardStrokeColorDefaultBrush");
                Box.BorderThickness = new Thickness(1);
                Box.CornerRadius = new CornerRadius(4);
            }
            else
            {
                _separator.SetResourceReference(Border.BackgroundProperty, "ThemeSeparatorBrush");
                inside.Children.Add(_separator);
            }

            Box.Child = inside;
            Box.SetResourceReference(FocusVisualStyleProperty, "DefaultControlFocusVisualStyle");
            _tick.Checked += (_, _) => Ticked(true);
            _tick.Unchecked += (_, _) => Ticked(false);
            _remove.Click += (_, _) => { if (App is { } app) _list.RemoveClicked?.Invoke(app); };
            // Anywhere on the row ticks it, as in a list of files. A second click takes that back and opens the app's page.
            bool opened = false;
            Box.MouseLeftButtonDown += (_, e) =>
            {
                opened = e.ClickCount == 2;
                if (!opened || App is not { } app)
                    return;
                if (!app.IsProtected)
                    _list.Clicked(app);
                e.Handled = true;
                _list.Opened?.Invoke(app);
            };
            Box.MouseLeftButtonUp += (_, e) =>
            {
                if (opened || App is not { IsProtected: false } app)
                    return;
                _list.Clicked(app);
                e.Handled = true;
            };
            Box.MouseRightButtonUp += (_, e) =>
            {
                if (App is { } app)
                    _list.MenuAsked?.Invoke(app, null);
                e.Handled = true;
            };
        }

        private void Ticked(bool on)
        {
            if (!_filling && App is { } app)
                _list.Tick(app.Id, on);
        }

        public void ShowTick(HashSet<string> ticked)
        {
            _filling = true;
            _tick.IsChecked = App is { } app && ticked.Contains(app.Id);
            _filling = false;
        }

        public void Show(InstalledApp app, int index)
        {
            bool isSame = App?.Id == app.Id;
            App = app;
            Box.Visibility = Visibility.Visible;
            _name.Text = app.Name;
            _name.ToolTip = app.Location;
            _size.Text = Parts.Size(app.SizeBytes);
            // Nobody looks for it, unless that is what the list is in the order of.
            _used.Text = app.LastUsed is null && _list.Sort == SortBy.LastUsed ? Parts.T("Use not known") : Parts.Used(app.LastUsed, _list.Now);
            About();
            _tick.IsEnabled = _remove.IsEnabled = !app.IsProtected;
            ShowTick(_list._ticked);
            string what = $"{app.Name}, {_about.Text}, {_size.Text}, {_used.Text}";
            AutomationProperties.SetName(Box, what);
            AutomationProperties.SetName(_tick, app.Name);
            AutomationProperties.SetName(_remove, $"{Parts.T("Remove")} {app.Name}");
            AutomationProperties.SetName(More, $"{Parts.T("More")} {app.Name}");
            _letter.Text = app.Name.FirstOrDefault(char.IsLetterOrDigit) is var letter and not '\0' ? char.ToUpper(letter, System.Globalization.CultureInfo.CurrentCulture).ToString() : "?";
            if (isSame)
                return; // it has its picture
            ShowPicture(null);
            _list._icons.Get(app, picture =>
            {
                if (App?.Id == app.Id)
                    ShowPicture(picture);
            });
        }

        /// <summary>What there is room for.</summary>
        private (bool Date, bool Size, bool Used) _fits;

        private void About()
        {
            if (App is not { } app)
                return;
            string? day = Parts.Day(app.InstalledOn, _list.Now);
            string? first = _list.Sort switch { SortBy.Installed => day, SortBy.Size when !_fits.Size => _size.Text, SortBy.LastUsed when !_fits.Used => _used.Text, _ => null };
            // "cmake" beside the apps of a Mac needs a word about what it is.
            string?[] parts = [first, app.Publisher ?? (app.Source == AppSource.BrewFormula ? Parts.One(app.Source) : null), app.Version, _fits.Date && _list.Sort != SortBy.Installed ? day : null];
            _about.Text = app.ProtectedBecause is { } reason ? Parts.T(reason) : string.Join("  ·  ", parts.Where(part => !string.IsNullOrEmpty(part)));
        }

        private void ShowPicture(ImageSource? picture)
        {
            _picture.Source = picture;
            _letterBox.Visibility = picture is null ? Visibility.Visible : Visibility.Collapsed;
        }

        public void Fit(double width, bool last)
        {
            Box.Width = width;
            var fits = (width >= ShowsDateFrom, width >= ShowsSizeFrom, width >= ShowsUseFrom);
            if (_fits != fits)
            {
                _fits = fits;
                About();
            }

            _size.Visibility = width >= ShowsSizeFrom ? Visibility.Visible : Visibility.Collapsed;
            _used.Visibility = width >= ShowsUseFrom && _used.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            _separator.Visibility = last ? Visibility.Collapsed : Visibility.Visible;
        }
    }
}
