using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using OddSnap.Services;
using OddSnap.UI;
using OddUninstaller.Engine;
using OddUninstaller.Services;
using ContextMenu = System.Windows.Controls.ContextMenu;
using MenuItem = System.Windows.Controls.MenuItem;
using ProgressBar = System.Windows.Controls.ProgressBar;

namespace OddUninstaller.UI;

/// <summary>What else can be done with an app, and everything that is known about it.</summary>
public partial class MainWindow
{
    /// <summary>Tests take the address here, so that no browser and no folder opens.</summary>
    internal Action<string> OpenAddress { get; set; } = OpenLink;

    private ContextMenu Menu(params (string Name, Action? Clicked)[] items)
    {
        var menu = new ContextMenu();
        menu.SetResourceReference(StyleProperty, "HistoryActionsMenuStyle");
        // It takes over the font of the button it opens beside, and that is one with icons instead of letters.
        menu.SetResourceReference(FontFamilyProperty, "UiFontFamily");
        menu.FontSize = Sizes.Text;
        foreach (var (name, clicked) in items)
        {
            if (clicked is null)
                continue;
            var item = new MenuItem { Header = Parts.T(name) };
            item.SetResourceReference(StyleProperty, "HistoryActionsMenuItem");
            item.SetResourceReference(FontFamilyProperty, "UiFontFamily");
            item.Click += (_, _) => clicked();
            menu.Items.Add(item);
        }

        return menu;
    }

    /// <summary>Beside its button, or where the mouse is.</summary>
    private static void OpenMenu(ContextMenu menu, UIElement? beside)
    {
        menu.PlacementTarget = beside;
        menu.Placement = beside is null ? System.Windows.Controls.Primitives.PlacementMode.MousePoint : System.Windows.Controls.Primitives.PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    /// <summary>What the menu of an app has, which depends on the app.</summary>
    internal ContextMenu MenuOf(InstalledApp app) => Menu(
        ("Show details", () => _ = ShowDetailsAsync(app)),
        ("Open its folder", FolderOf(app) is { } folder ? () => OpenAddress(folder) : null),
        ("Change or repair", UninstallEngine.CanChange(app) && !app.IsProtected ? () => _ = ChangeAsync(app) : null),
        ("Look it up online", () => OpenAddress(SearchFor(app))),
        ("Remove without its uninstaller", app is { Source: AppSource.Program, IsProtected: false } ? () => _ = StartRemovalAsync([app], force: true) : null));

    /// <summary>The folder it is in. An app of a Mac is a folder too, and opening that would start it.</summary>
    internal static string? FolderOf(InstalledApp app)
    {
        if (app.Location is not { } place || !Files.Exists(place))
            return null;
        return app.Source is AppSource.MacApp or AppSource.BrewCask or AppSource.AppImage || !System.IO.Directory.Exists(place) ? System.IO.Path.GetDirectoryName(place) : place;
    }

    internal static string SearchFor(InstalledApp app) => "https://duckduckgo.com/?q=" + Uri.EscapeDataString($"{Engine.Names.WithoutVersion(app.Name)} {app.Publisher}".Trim());

    private async Task ChangeAsync(InstalledApp app)
    {
        try
        {
            if (await Task.Run(() => _engine.ChangeAsync(app, _closing.Token)) is { Removed: false, Cancelled: false } outcome)
                Tell("It didn't open", Parts.T(outcome.Message ?? ""));
            await LoadAppsAsync([]); // it may have another version now, or be gone
        }
        catch (OperationCanceledException) { }
    }

    // The page

    private InstalledApp? _details;
    private CancellationTokenSource? _detailsStop;

    internal async Task ShowDetailsAsync(InstalledApp app)
    {
        if (!MakeRoom())
            return;
        _detailsStop?.Cancel();
        var stop = (_detailsStop = CancellationTokenSource.CreateLinkedTokenSource(_closing.Token)).Token;
        _details = app;
        _removalTab = AppsTab;
        _removalTitle = app.Name;
        ShowDetails(app, null);
        Open(AppsTab);
        try
        {
            var size = app.SizeBytes ?? (_measured.TryGetValue(app.Id, out long known) ? known : await _engine.MeasureAsync(app, stop));
            var found = await Task.Run(async () => await _engine.FindLeftoversAsync(await _engine.RememberAsync(app, stop), _apps, stop), stop);
            if (_details?.Id == app.Id && !stop.IsCancellationRequested)
                ShowDetails(app with { SizeBytes = size }, found);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Log.Error("details", ex);
            if (_details?.Id == app.Id)
                ShowDetails(app, []);
        }
    }

    private void ShowDetails(InstalledApp app, IReadOnlyList<Leftover>? belongs)
    {
        var parts = new List<UIElement>();
        if (app.ProtectedBecause is { } reason)
            parts.Add(Lead(Parts.T("It can't be removed.") + " " + Parts.T(reason)));
        parts.Add(Facts(app));
        var links = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        void Button(string name, Action? clicked)
        {
            if (clicked is null)
                return;
            var button = WindowParts.Answer(name, clicked);
            button.Margin = new Thickness(0, 8, 8, 0);
            links.Children.Add(button);
        }

        Button("Open its folder", FolderOf(app) is { } folder ? () => OpenAddress(folder) : null);
        Button("Change or repair", UninstallEngine.CanChange(app) && !app.IsProtected ? () => _ = ChangeAsync(app) : null);
        Button("Open its website", app.Website is { } page ? () => OpenAddress(page) : null);
        Button("Look it up online", app.Website is null ? () => OpenAddress(SearchFor(app)) : null);
        Button("Copy details", () => CopyText(string.Join(Environment.NewLine, FactsOf(app).Select(fact => $"{fact.Name}: {fact.Value}").Prepend(app.Name))));
        parts.Add(links);

        parts.Add(WindowParts.Heading("What belongs to it"));
        if (belongs is null)
            parts.Add(new ProgressBar { IsIndeterminate = true, Height = 4, Margin = new Thickness(0, 4, 0, 16) });
        else if (belongs.Count == 0)
            parts.Add(Parts.Text(Parts.T("Nothing was found but the app itself."), quiet: true));
        else
            parts.AddRange(Alike(belongs).Select(same => (UIElement)LeftoverCard(null, same)));

        var answers = new List<UIElement> { WindowParts.Answer("Back to apps", LeaveDetails, cancels: true) };
        if (!app.IsProtected)
            answers.Add(WindowParts.Answer("Remove", () => _ = RemoveFromDetailsAsync(app), does: true));
        ShowStep(parts, belongs is { Count: > 0 } ? Parts.Text(Parts.T("Looking changes nothing."), Sizes.SmallText, quiet: true) : null, [.. answers]);
    }

    /// <summary>When it is called off, the details are still there.</summary>
    private async Task RemoveFromDetailsAsync(InstalledApp app)
    {
        await StartRemovalAsync([app]);
        if (_removal is not null)
            _details = null;
    }

    private bool LeaveDetailsQuietly()
    {
        _detailsStop?.Cancel();
        if (_details is null)
            return false;
        _details = null;
        _steps.Children.Clear();
        return true;
    }

    private void LeaveDetails()
    {
        string? id = _details?.Id;
        if (!LeaveDetailsQuietly())
            return;
        ShowPage(forward: false);
        if (id is not null)
            Dispatcher.BeginInvoke(() => _list.Focus(id));
    }

    private IEnumerable<(string Name, string Value)> FactsOf(InstalledApp app)
    {
        (string, string?)[] all =
        [
            ("Version", app.Version), ("Publisher", app.Publisher), ("Size", Parts.Size(app.SizeBytes)), ("Installed", Parts.Day(app.InstalledOn, _list.Now)), ("Last used", Parts.Day(app.LastUsed, _list.Now)),
            ("Kind", Parts.One(app.Source)), ("Folder", app.Location is { } place ? ShortPath(place) : null), ("Website", app.Website), ("Name in the system", app.SystemName),
            ("Uninstaller", app.MsiProductCode is { } code ? "msiexec /x " + code : app.UninstallCommand is { } command && app.Source == AppSource.Program ? ShownPath?.Invoke(command.Trim('"')) ?? command : null),
            ("Registry", Address(app.RegistryKey)),
        ];
        return all.Where(fact => !string.IsNullOrEmpty(fact.Item2)).Select(fact => (Parts.T(fact.Item1), fact.Item2!));
    }

    /// <summary>As the Registry Editor takes it in its address bar. It doesn't know our word for the side of 32-bit programs.</summary>
    internal static string? Address(string? key) => key is not null && key.StartsWith(@"HKLM32\Software\", StringComparison.OrdinalIgnoreCase) ? @"HKLM\Software\WOW6432Node\" + key[@"HKLM32\Software\".Length..] : key;

    private Border Facts(InstalledApp app)
    {
        var table = new Grid { Margin = new Thickness(16, 12, 16, 12) };
        table.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        table.ColumnDefinitions.Add(new ColumnDefinition());
        foreach (var (name, value) in FactsOf(app))
        {
            int row = table.RowDefinitions.Count;
            table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var (about, text) = (Parts.Text(name, quiet: true, wrap: false), Parts.Text(value));
            about.Margin = new Thickness(0, row == 0 ? 0 : 8, 24, 0);
            text.Margin = new Thickness(0, row == 0 ? 0 : 8, 0, 0);
            AutomationProperties.SetName(text, $"{name}: {value}");
            Grid.SetRow(about, row);
            Grid.SetRow(text, row);
            Grid.SetColumn(text, 1);
            table.Children.Add(about);
            table.Children.Add(text);
        }

        return new Border { Style = (Style)FindResource("SettingCard"), Child = table };
    }

    // The whole list

    private void MoreButton_Click(object sender, RoutedEventArgs e) => OpenMenu(Menu(
        ("Select all", _apps.Count > 0 ? _list.TickAll : null),
        ("Save the list", _apps.Count > 0 ? SaveList : null),
        ("Refresh the list", () => _ = LoadAppsAsync([]))), (UIElement)sender);

    /// <summary>Tests give the path here. Null is no file.</summary>
    internal Func<string?>? AskForFile { get; set; }

    internal void SaveList()
    {
        string? path;
        if (AskForFile is not null)
            path = AskForFile();
        else
        {
            var dialog = new Microsoft.Win32.SaveFileDialog { FileName = $"{Parts.T("Apps")} {DateTime.Now:yyyy-MM-dd}.csv", Filter = $"{Parts.T("Table")}|*.csv|{Parts.T("Only the names")}|*.txt", DefaultExt = ".csv", AddExtension = true, OverwritePrompt = true };
            path = dialog.ShowDialog(this) == true ? dialog.FileName : null;
        }

        if (path is null)
            return;
        try
        {
            // What is searched for and chosen is what one sees, so it is what is saved. Excel needs the mark at the beginning to read umlauts.
            string text = path.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) ? string.Join(Environment.NewLine, _list.Apps.Select(app => app.Name)) + Environment.NewLine : AppTable.Csv(_list.Apps);
            System.IO.File.WriteAllText(path, text, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
        {
            Log.Error("list.save", ex);
            Tell("The list couldn't be saved", ex.Message);
        }
    }
}
