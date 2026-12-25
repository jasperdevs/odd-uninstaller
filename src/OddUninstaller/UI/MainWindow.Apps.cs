using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using OddSnap.Services;
using OddSnap.UI;
using OddUninstaller.Engine;
using OddUninstaller.Services;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace OddUninstaller.UI;

/// <summary>The list of everything that is installed.</summary>
public partial class MainWindow
{
    private AppList _list = null!;
    private IReadOnlyList<InstalledApp> _apps = [];
    private bool _loaded;

    internal AppList List => _list;
    internal IReadOnlyList<InstalledApp> Apps => _apps;
    private CancellationTokenSource? _measuring;
    private readonly Dictionary<string, long> _measured = new(StringComparer.Ordinal);

    private void SetUpApps()
    {
        _list = new AppList(_icons, this);
        ListHost.Children.Add(_list);
        // In a row that is ticked, together with others, it means all of them, as in a list of files.
        _list.RemoveClicked += app => _ = StartRemovalAsync(_list.Ticked.Contains(app.Id) ? [.. _apps.Where(one => _list.Ticked.Contains(one.Id))] : [app]);
        _list.TicksChanged += ShowSelection;
        _list.MouseLeave += (_, _) => SortWhenLeft();
        _list.LostKeyboardFocus += (_, _) => Dispatcher.BeginInvoke(SortWhenLeft);
        _list.Opened += app => _ = ShowDetailsAsync(app);
        _list.MenuAsked += (app, beside) => OpenMenu(MenuOf(app), beside);
        FillSort();
        SummaryText.Text = Parts.T("Looking for apps...");
    }

    private void FillSort()
    {
        _filling++;
        SortCombo.Items.Clear();
        foreach (var (sort, name) in new[] { (SortBy.Name, "Name"), (SortBy.Size, "Size"), (SortBy.Installed, "Date installed"), (SortBy.LastUsed, "Last used") })
            // Linux does not write down when an app was opened.
            if (sort != SortBy.LastUsed || _apps.Any(app => app.LastUsed is not null))
                SortCombo.Items.Add(new ComboBoxItem { Content = Parts.T(name), Tag = sort });
        SortCombo.SelectedIndex = (int)_settings.Sort < SortCombo.Items.Count ? (int)_settings.Sort : 0;
        _filling--;
    }

    /// <summary>Reads the list. Everything stays usable while it does.</summary>
    internal async Task LoadAppsAsync(IReadOnlyList<string> dropped)
    {
        try
        {
            var apps = await Task.Run(() => _engine.ListAsync(_closing.Token));
            _apps = [.. apps.Select(app => app.SizeBytes is null && _measured.TryGetValue(app.Id, out long size) ? app with { SizeBytes = size } : app)];
            _loaded = true;
            FillSort();
            _list.KeepTicks(_apps.Select(app => app.Id));
            FillSources();
            ShowApps(toTop: false);
            if (dropped.Count + _early.Count > 0)
            {
                string[] files = [.. dropped, .. _early];
                _early.Clear();
                RemoveFiles(files);
            }

            await MeasureAsync();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Log.Error("apps.list", ex);
            SummaryText.Text = "";
            Parts.FillEmpty(EmptyPanel, "Couldn't read the list", Parts.T("Your apps are fine.") + " " + ex.Message, WindowParts.Answer("Try again", () => _ = LoadAppsAsync(dropped)));
        }
    }

    /// <summary>Many apps do not say how large they are. Those are measured while the list is there, a few at once: one can have a million files.</summary>
    private async Task MeasureAsync()
    {
        _measuring?.Cancel();
        var stop = (_measuring = CancellationTokenSource.CreateLinkedTokenSource(_closing.Token)).Token;
        var waiting = new Queue<InstalledApp>(_apps.Where(app => app.SizeBytes is null && app.Location is not null));
        var shown = System.Diagnostics.Stopwatch.StartNew();
        bool any = _sizesMissing = waiting.Count > 0;
        if (any)
            ShowApps(toTop: false);

        async Task WorkAsync()
        {
            while (waiting.TryDequeue(out var app))
            {
                if (await _engine.MeasureAsync(app, stop) is not { } size || stop.IsCancellationRequested)
                    continue;
                _measured[app.Id] = size;
                _apps = [.. _apps.Select(one => one.Id == app.Id ? one with { SizeBytes = size } : one)];
                // Not after each of them. There can be hundreds.
                if (shown.Elapsed < TimeSpan.FromSeconds(1.5))
                    continue;
                shown.Restart();
                ShowSizes();
            }
        }

        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => WorkAsync()));
        if (stop.IsCancellationRequested)
            return;
        _sizesMissing = false;
        if (any)
            ShowSizes();
    }

    /// <summary>
    /// Sizes that came in are put where their apps are. A list in the order of size is sorted once, when all are there and
    /// nobody points at it, because a row must not move away from under a click.
    /// </summary>
    private void ShowSizes()
    {
        var picked = Picked();
        bool isSorted = picked.Select(app => app.Id).SequenceEqual(_list.Apps.Select(app => app.Id));
        if (!isSorted && !_sizesMissing && !_list.IsMouseOver && !_list.IsKeyboardFocusWithin)
        {
            ShowApps(toTop: false);
            return;
        }

        var known = picked.ToDictionary(app => app.Id);
        if (known.Count != _list.Apps.Count || !_list.Apps.All(app => known.ContainsKey(app.Id)))
        {
            ShowApps(toTop: false);
            return;
        }

        _list.Update([.. _list.Apps.Select(app => known[app.Id])]);
        ShowSummary(picked);
        ShowSelection();
    }

    /// <summary>The order that had to wait.</summary>
    private void SortWhenLeft()
    {
        if (_loaded && !_sizesMissing && _settings.Sort == SortBy.Size && !_list.IsMouseOver && !_list.IsKeyboardFocusWithin && !Picked().Select(app => app.Id).SequenceEqual(_list.Apps.Select(app => app.Id)))
            ShowApps(toTop: false);
    }

    /// <summary>While some are still being measured, the sum is not all of it.</summary>
    private bool _sizesMissing;

    private void FillSources()
    {
        var sources = _apps.Select(app => Parts.Name(app.Source)).Distinct().OrderBy(name => name, StringComparer.CurrentCulture).ToList();
        string? chosen = SourceCombo.SelectedIndex > 0 ? (SourceCombo.SelectedItem as ComboBoxItem)?.Tag as string : null;
        _filling++;
        SourceCombo.Items.Clear();
        SourceCombo.Items.Add(new ComboBoxItem { Content = Parts.T("All apps") });
        foreach (var name in sources)
            SourceCombo.Items.Add(new ComboBoxItem { Content = name, Tag = name });
        SourceCombo.SelectedIndex = chosen is null ? 0 : sources.IndexOf(chosen) + 1;
        SourceCombo.Visibility = sources.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        _filling--;
    }

    /// <summary>What is searched for and chosen, in the order that is chosen.</summary>
    internal static List<InstalledApp> Pick(IEnumerable<InstalledApp> apps, string search, string? source, SortBy sort)
    {
        var words = search.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var picked = apps.Where(app => (source is null || Parts.Name(app.Source) == source) && words.All(word => Has(app.Name, word) || Has(app.Publisher, word) || Has(app.SystemName, word)));
        var byName = StringComparer.CurrentCultureIgnoreCase;
        return [.. sort switch
        {
            SortBy.Size => picked.OrderByDescending(app => app.SizeBytes ?? -1).ThenBy(app => app.Name, byName),
            SortBy.Installed => picked.OrderByDescending(app => app.InstalledOn ?? DateTime.MinValue).ThenBy(app => app.Name, byName),
            // Those that were not used for the longest time are who one is looking for. Those that nobody knows of come last.
            SortBy.LastUsed => picked.OrderBy(app => app.LastUsed ?? DateTime.MaxValue).ThenBy(app => app.Name, byName),
            _ => picked.OrderBy(app => app.Name, byName),
        }];

        static bool Has(string? text, string word) => text is not null && System.Globalization.CultureInfo.CurrentCulture.CompareInfo.IndexOf(text, word, System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace) >= 0;
    }

    private void ShowApps(bool toTop)
    {
        if (!_loaded)
            return;
        var picked = Picked();
        _list.Sort = _settings.Sort;
        _list.Show(picked, toTop);
        ShowSummary(picked);
        if (picked.Count > 0)
            EmptyPanel.Visibility = Visibility.Collapsed;
        else if (_apps.Count == 0)
            Parts.FillEmpty(EmptyPanel, "No apps yet", Parts.T("Apps will appear here after you install them."));
        else
        {
            string text = SearchBox.Text.Trim();
            bool isName = Engine.Names.Key(text).Length > 1;
            Parts.FillEmpty(EmptyPanel, "No apps match your search", isName ? Parts.T("It may have left something behind.") : null, isName ? WindowParts.Answer("Look for its leftovers", () => _ = LookForGoneAsync(text)) : null);
        }
        ShowSelection();
    }

    private List<InstalledApp> Picked() => Pick(_apps, SearchBox.Text, (SourceCombo.SelectedItem as ComboBoxItem)?.Tag as string, _settings.Sort);

    private void ShowSummary(IReadOnlyCollection<InstalledApp> picked)
    {
        long size = picked.Sum(app => app.SizeBytes ?? 0);
        string count = picked.Count == 1 ? Parts.T("1 app") : LocalizationService.Format("{0} apps", picked.Count);
        SummaryText.Text = size == 0 ? count : _sizesMissing ? LocalizationService.Format("{0}, {1} so far", count, Parts.Size(size)) : $"{count}, {Parts.Size(size)}";
    }

    /// <summary>What is ticked, at the bottom, with the button that removes it.</summary>
    private void ShowSelection()
    {
        var ticked = _apps.Where(app => _list.Ticked.Contains(app.Id)).ToList();
        if (ticked.Count > 0)
            _notice = null; // it is read, and the next ones are chosen
        SelectionBar.Visibility = ticked.Count > 0 || _notice is not null ? Visibility.Visible : Visibility.Collapsed;
        if (ticked.Count == 0)
        {
            SelectionBar.Child = _notice is { } notice ? Notice(notice.Text, notice.Itself, notice.Entries) : null;
            return;
        }

        string count = ticked.Count == 1 ? Parts.T("1 app selected") : LocalizationService.Format("{0} apps selected", ticked.Count);
        long size = ticked.Sum(app => app.SizeBytes ?? 0);
        var about = Parts.Text(size > 0 ? $"{count}, {Parts.Size(size)}" : count, wrap: false);
        about.VerticalAlignment = VerticalAlignment.Center;
        var row = WindowParts.Row(8, WindowParts.InOrder(WindowParts.Answer("Clear", _list.ClearTicks), WindowParts.Answer("Remove", () => _ = StartRemovalAsync(ticked), does: true)));
        if (_narrow != true && TerminalCommand.IsOn)
        {
            var copy = WindowParts.Answer("Copy as command", () => CopyText(CommandFor(ticked)));
            copy.Margin = new Thickness(0, 0, 8, 0);
            row = WindowParts.Row(0, copy, row);
        }

        DockPanel.SetDock(row, Dock.Right);
        SelectionBar.Child = new DockPanel { Children = { row, about } };
    }

    /// <summary>Tests take the text here, because the clipboard belongs to the person at the computer.</summary>
    internal Action<string> CopyText { get; set; } = Parts.Copy;

    /// <summary>What does the same in a terminal. An app that shares its name with another one goes by its id.</summary>
    internal string CommandFor(IReadOnlyList<InstalledApp> apps) => Odd.Commands.Quoting.Line(Commands.Program, ["remove", .. apps.Select(app => _apps.Count(other => other.Name.Equals(app.Name, StringComparison.OrdinalIgnoreCase)) > 1 ? app.Id : app.Name)]);

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!IsInitialized || _list is null)
            return;
        if (SearchBox.Text.Length > 0 && LeaveDetailsQuietly())
            ShowPage(forward: false);
        if (_currentTab != AppsTab && SearchBox.Text.Length > 0)
        {
            Open(AppsTab);
            SearchBox.Focus();
        }

        ShowApps(toTop: true);
        MenuChanged();
    }

    private void SearchBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && SearchBox.Text.Length > 0)
            SearchBox.Clear();
        else if (e.Key is Key.Down or Key.Enter)
            _list.FocusFirst();
        else
            return;
        e.Handled = true;
    }

    private void SortCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_filling > 0 || _list is null || SortCombo.SelectedItem is not ComboBoxItem { Tag: SortBy sort })
            return;
        _settings.Sort = sort;
        _settings.Save();
        ShowApps(toTop: true);
    }

    private void SourceCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_filling == 0 && _list is not null)
            ShowApps(toTop: true);
    }
}
