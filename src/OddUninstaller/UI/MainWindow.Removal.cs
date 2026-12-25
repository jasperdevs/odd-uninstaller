using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using OddSnap.Services;
using OddSnap.UI;
using OddUninstaller.Engine;
using CheckBox = System.Windows.Controls.CheckBox;
using ProgressBar = System.Windows.Controls.ProgressBar;

namespace OddUninstaller.UI;

/// <summary>Removing apps, from the question to the button that puts it all back.</summary>
public partial class MainWindow
{
    private Removal? _removal;
    private string _removalTitle = "";
    private readonly StackPanel _steps = new();
    private readonly Border _answers = new() { BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(24, 12, 24, 12) };
    private bool IsCleaning { get; set; }

    /// <summary>For tests, which answer questions instead of a person.</summary>
    internal Func<string, string, string, bool>? Answers { get; set; }

    private void SetUpRemoval()
    {
        RemovalPage.RowDefinitions.Add(new RowDefinition());
        RemovalPage.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RemovalPage.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Padding = new Thickness(24, 48, 24, 0), Content = _steps });
        _steps.Margin = new Thickness(0, 0, 0, 24);
        _answers.SetResourceReference(Border.BorderBrushProperty, "ThemeSeparatorBrush");
        Grid.SetRow(_answers, 1);
        RemovalPage.Children.Add(_answers);
    }

    private bool Ask(string title, string message, string yes, string no = "Cancel", bool danger = true) =>
        Answers?.Invoke(title, message, yes) ?? ThemedConfirmDialog.Confirm(this, title, message, yes, no, danger);

    private static string Names(IReadOnlyList<InstalledApp> apps) => apps.Count <= 6 ? string.Join('\n', apps.Select(app => app.Name)) : string.Join('\n', apps.Take(5).Select(app => app.Name)) + "\n" + LocalizationService.Format("and {0} more", apps.Count - 5);

    /// <summary>Asks once, with everything that will happen, and then starts.</summary>
    internal async Task StartRemovalAsync(IReadOnlyList<InstalledApp> apps)
    {
        if (_removal is not null || apps.Count == 0)
            return;
        var going = new List<InstalledApp>();
        var also = new List<string>();
        var staying = new List<string>();
        foreach (var app in apps)
        {
            var plan = await Task.Run(() => _engine.PlanAsync(app, _closing.Token));
            if (plan.Refused is { } reason)
                staying.Add($"{app.Name}: {Parts.T(reason)}");
            else
                going.Add(app);
            also.AddRange(plan.AlsoRemoved);
        }

        if (_removal is not null)
            return;
        if (going.Count == 0)
        {
            Ask(apps.Count == 1 ? LocalizationService.Format("{0} stays", apps[0].Name) : "These apps stay", string.Join("\n\n", staying), "OK", "Close", danger: false);
            return;
        }

        var says = new List<string>();
        if (going.Count > 1)
            says.Add(Names(going));
        also = [.. also.Distinct().Except(going.Select(app => app.SystemName ?? ""))];
        if (also.Count > 0)
            says.Add(Parts.T("These go too, because they need it:") + " " + string.Join(", ", also));
        if (staying.Count > 0)
            says.Add(Parts.T("These stay:") + "\n" + string.Join('\n', staying));
        says.Add(Parts.T(going.All(UninstallEngine.IsItsFiles) ? "You see everything that belongs to it before anything is moved."
            : going.Count > 1 ? "Their uninstallers run one after the other. Then you see what they left behind."
            : "Its own uninstaller runs first. Then you see what it left behind."));
        if (!Ask(going.Count == 1 ? LocalizationService.Format("Remove {0}?", going[0].Name) : LocalizationService.Format("Remove {0} apps?", going.Count), string.Join("\n\n", says), "Remove"))
            return;

        _removal = new Removal(_engine, going, quiet: _settings.QuietUninstallers || going.Count > 1) { MayClose = (app, running, end) => Task.FromResult(MayClose(app, running, end)) };
        _removal.Changed += _ => Dispatcher.BeginInvoke(ShowWorking);
        _removalTitle = going.Count == 1 ? LocalizationService.Format("Removing {0}...", going[0].Name) : LocalizationService.Format("Removing {0} apps", going.Count);
        ShowWorking();
        Open(AppsTab);
        await _removal.UninstallAsync();
        await AfterUninstallAsync();
    }

    private bool MayClose(InstalledApp app, IReadOnlyList<RunningProgram> running, bool end) => end
        ? Ask(LocalizationService.Format("{0} did not close", app.Name), "It may be asking whether to save something. End it anyway? What is not saved is lost.", "End it")
        : Ask(LocalizationService.Format("{0} is open", app.Name), "It has to be closed before it can be removed. Save your work in it first.", "Close it", danger: false);

    // Pages of it

    private void ShowStep(IEnumerable<UIElement> parts, UIElement? about, params UIElement[] answers)
    {
        _steps.Children.Clear();
        foreach (var part in parts)
            _steps.Children.Add(part);
        var row = WindowParts.Row(8, WindowParts.InOrder(answers));
        row.HorizontalAlignment = System.Windows.HorizontalAlignment.Right;
        DockPanel.SetDock(row, Dock.Right);
        var line = new DockPanel { Children = { row } };
        if (about is FrameworkElement element)
        {
            element.Margin = new Thickness(0, 0, 16, 0);
            element.VerticalAlignment = VerticalAlignment.Center;
            line.Children.Add(element);
        }

        _answers.Child = line;
        _answers.Visibility = answers.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (_currentTab == AppsTab)
            PageTitleText.Text = _removalTitle;
    }

    private static string StateText(RemovalItem item, bool quiet) => item.State switch
    {
        RemovalState.Waiting => Parts.T("Waiting"),
        RemovalState.Closing => Parts.T("Waiting for it to close..."),
        RemovalState.Removing => Parts.T(item.App.Source is not AppSource.Program || quiet ? "Removing" : "Its own uninstaller is open. Follow its steps."),
        RemovalState.Removed => Parts.T(UninstallEngine.IsItsFiles(item.App) ? "Ready" : "Removed"),
        RemovalState.Cancelled => Parts.T(item.Message ?? "Canceled"),
        _ => Parts.T(item.Message ?? "It is still installed."),
    };

    private void ShowWorking()
    {
        if (_removal is not { } removal || removal.Items.All(item => item.State is not (RemovalState.Waiting or RemovalState.Closing or RemovalState.Removing)))
            return;
        bool quiet = _settings.QuietUninstallers || removal.Items.Count > 1;
        var parts = new List<UIElement> { new ProgressBar { IsIndeterminate = true, Height = 4, Margin = new Thickness(0, 4, 0, 16) } };
        parts.AddRange(removal.Items.Select(item => Parts.Card(this, Glyph(item), item.App.Name, StateText(item, quiet), null)));
        ShowStep(parts, Parts.Text(Parts.T("What is running is finished first."), Sizes.SmallText, quiet: true, wrap: false), WindowParts.Answer("Stop", () => removal.Stop.Cancel()));
    }

    private static string Glyph(RemovalItem item) => item.IsDone ? "\uE73E" : item.State switch
    {
        RemovalState.Waiting => "\uE916",
        RemovalState.Closing or RemovalState.Removing => "\uE895",
        RemovalState.Cancelled => "\uE711",
        _ => "\uE7BA",
    };

    private async Task AfterUninstallAsync()
    {
        if (_removal is not { } removal)
            return;
        if (removal.Items.Any(item => !item.IsDone))
            ShowProblems();
        else
            await ShowLeftoversAsync();
    }

    /// <summary>Those that are still there, each with what can be done about it.</summary>
    private void ShowProblems()
    {
        if (_removal is not { } removal)
            return;
        var parts = new List<UIElement>();
        foreach (var item in removal.Items)
        {
            UIElement? choices = null;
            if (!item.IsDone && item.State != RemovalState.Refused)
            {
                var again = WindowParts.Answer("Try again", () => _ = TryAgainAsync(item));
                AutomationProperties.SetName(again, $"{Parts.T("Try again")} {item.App.Name}");
                if (item.App.Source == AppSource.Program && item.State == RemovalState.Failed)
                {
                    var force = WindowParts.Answer("Remove it anyway", () => _ = ForceAsync(item), tip: Parts.T("Leaves out its uninstaller, and shows its files and settings to remove."));
                    AutomationProperties.SetName(force, $"{Parts.T("Remove it anyway")} {item.App.Name}");
                    choices = WindowParts.Row(8, again, force);
                }
                else
                    choices = again;
            }

            parts.Add(Parts.Card(this, Glyph(item), item.App.Name, item.IsDone ? Parts.T(item.Force ? "Its uninstaller is left out" : "Removed") : StateText(item, true), choices));
        }

        bool some = removal.Items.Any(item => item.IsDone);
        _removalTitle = Parts.T(some ? "Some apps are still there" : removal.Items.Count == 1 ? "It is still installed" : "They are still installed");
        if (some)
            ShowStep(parts, null, WindowParts.Answer("Continue", () => _ = ShowLeftoversAsync(), does: true));
        else
            ShowStep(parts, null, WindowParts.Answer("Back to apps", LeaveRemoval, does: true));
    }

    private async Task TryAgainAsync(RemovalItem item)
    {
        if (_removal is not { } removal)
            return;
        if (removal.Stop.IsCancellationRequested)
        {
            // The whole of it was stopped. This one starts over.
            LeaveRemoval();
            await StartRemovalAsync([item.App]);
            return;
        }

        foreach (var other in removal.Items.Where(one => !one.IsDone))
            other.State = other == item ? RemovalState.Waiting : other.State;
        ShowWorking();
        await removal.UninstallAsync(item);
        await AfterUninstallAsync();
    }

    private async Task ForceAsync(RemovalItem item)
    {
        if (_removal is { } removal && await removal.ForceAsync(item))
            await AfterUninstallAsync();
    }

    // What it left behind

    private IReadOnlyList<InstalledApp> _installed = [];

    private async Task ShowLeftoversAsync()
    {
        if (_removal is not { } removal)
            return;
        _removalTitle = Parts.T("Looking for leftovers...");
        ShowStep([new ProgressBar { IsIndeterminate = true, Height = 4, Margin = new Thickness(0, 4, 0, 16) }, Parts.Text(Parts.T("Folders, settings, shortcuts, services, and startup entries that belong to it."), quiet: true)], null);
        try
        {
            _installed = await removal.SearchAsync();
        }
        catch (OperationCanceledException)
        {
            LeaveRemoval();
            return;
        }

        var done = removal.Items.Where(item => item.IsDone).ToList();
        if (done.All(item => item.Leftovers.Count == 0))
        {
            await CleanAsync(done.ToDictionary(item => item, _ => (IReadOnlyList<Leftover>)[]));
            return;
        }

        ShowLeftovers(done);
    }

    private void ShowLeftovers(List<RemovalItem> done)
    {
        var ticks = new Dictionary<RemovalItem, List<(CheckBox Box, Leftover Leftover)>>();
        var about = Parts.Text("", Sizes.SmallText, quiet: true);
        AutomationProperties.SetLiveSetting(about, AutomationLiveSetting.Polite);
        bool itself = done.Any(item => UninstallEngine.IsItsFiles(item.App) || item.Force);
        var remove = WindowParts.Answer("Remove", () => _ = CleanAsync(ticks.ToDictionary(one => one.Key, one => (IReadOnlyList<Leftover>)[.. one.Value.Where(tick => tick.Box.IsChecked == true).Select(tick => tick.Leftover)])), does: true);
        void Count()
        {
            var chosen = ticks.Values.SelectMany(one => one).Where(one => one.Box.IsChecked == true).ToList();
            long size = chosen.Sum(one => one.Leftover.SizeBytes ?? 0);
            string count = LocalizationService.Format("{0} of {1} selected", chosen.Count, ticks.Values.Sum(one => one.Count));
            about.Text = (size > 0 ? $"{count}, {Parts.Size(size)}" : count) + ". " + Parts.PutBackHint;
            remove.IsEnabled = chosen.Count > 0;
        }

        var parts = new List<UIElement> { Lead(itself ? "This is what belongs to it. What is certain is already selected." : "It is removed. This is what it left behind, and what is certain is already selected.") };
        foreach (var item in done.Where(item => item.Leftovers.Count > 0))
        {
            var boxes = ticks[item] = [];
            if (done.Count > 1)
                parts.Add(WindowParts.Heading(item.App.Name));
            foreach (var group in item.Leftovers.GroupBy(one => one.Confidence).OrderByDescending(one => one.Key))
            {
                if (item.Leftovers.Select(one => one.Confidence).Distinct().Count() > 1 || group.Key != Confidence.Sure)
                {
                    var heading = Parts.Text(Parts.T(group.Key switch { Confidence.Sure => "Certain", Confidence.Likely => "Likely, have a look", _ => "Not sure, could belong to something else" }), Sizes.SmallText, quiet: true);
                    heading.Margin = new Thickness(0, 12, 0, 6);
                    parts.Add(heading);
                }

                foreach (var leftover in group)
                {
                    var box = new CheckBox { IsChecked = leftover.Confidence == Confidence.Sure, MinWidth = 0, Width = 32, Padding = new Thickness(0), VerticalAlignment = VerticalAlignment.Center };
                    box.Checked += (_, _) => Count();
                    box.Unchecked += (_, _) => Count();
                    boxes.Add((box, leftover));
                    parts.Add(LeftoverCard(box, leftover));
                }
            }
        }

        _removalTitle = done.Count == 1 ? done[0].App.Name : Parts.T("Leftovers");
        Count();
        ShowStep(parts, about, WindowParts.Answer(itself ? "Cancel" : "Keep all", () => { if (itself && done.All(item => UninstallEngine.IsItsFiles(item.App) || item.Force)) LeaveRemoval(); else _ = CleanAsync(done.ToDictionary(item => item, _ => (IReadOnlyList<Leftover>)[])); }), remove);
    }

    private static TextBlock Lead(string text)
    {
        var line = Parts.Text(Parts.T(text));
        line.Margin = new Thickness(0, 0, 0, 12);
        return line;
    }

    internal static string Kind(LeftoverKind kind) => Parts.T(kind switch
    {
        LeftoverKind.Folder => "Folder",
        LeftoverKind.File => "File",
        LeftoverKind.Shortcut => "Shortcut",
        LeftoverKind.RegistryKey or LeftoverKind.RegistryValue => "Registry",
        LeftoverKind.Service => "Service",
        LeftoverKind.ScheduledTask => "Scheduled task",
        LeftoverKind.StartupEntry => "Startup entry",
        _ => "Settings of the package",
    });

    private Border LeftoverCard(CheckBox box, Leftover leftover)
    {
        var row = new Grid { MinHeight = 44 };
        foreach (var width in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto })
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        var path = Parts.Text(ShortPath(leftover.Path));
        path.ToolTip = leftover.Path;
        LocalizationService.SetIsLeftToRight(path, true);
        var reason = Parts.Text($"{Kind(leftover.Kind)}. {Parts.T(leftover.Reason)}", Sizes.SmallText, quiet: true);
        reason.Margin = new Thickness(0, 2, 0, 0);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 16, 0), Children = { path, reason } };
        var size = Parts.Text(Parts.Size(leftover.SizeBytes), quiet: true, wrap: false);
        size.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(words, 1);
        Grid.SetColumn(size, 2);
        row.Children.Add(box);
        row.Children.Add(words);
        row.Children.Add(size);
        AutomationProperties.SetName(box, leftover.Path);
        AutomationProperties.SetHelpText(box, reason.Text);
        return new Border { Style = (Style)FindResource("SettingCard"), Child = row };
    }

    /// <summary>With ~ for the own folder, on systems where that is known.</summary>
    private string ShortPath(string path) => ShownPath?.Invoke(path) ?? (!Parts.SeparateRows && path.StartsWith(_engine.Computer.Paths.Home + "/", StringComparison.Ordinal) ? "~" + path[_engine.Computer.Paths.Home.Length..] : path);

    /// <summary>For pictures of a made-up computer, whose folders are inside of a temporary one.</summary>
    internal Func<string, string>? ShownPath { get; set; }

    // The end of it

    private async Task CleanAsync(Dictionary<RemovalItem, IReadOnlyList<Leftover>> chosen)
    {
        if (_removal is not { } removal || IsCleaning)
            return;
        IsCleaning = true;
        try
        {
            var now = Parts.Text("", Sizes.SmallText, quiet: true, wrap: false);
            _removalTitle = Parts.T("Cleaning up...");
            ShowStep([new ProgressBar { IsIndeterminate = true, Height = 4, Margin = new Thickness(0, 4, 0, 16) }, now], null);
            foreach (var item in removal.Items.Where(item => item.IsDone))
                await removal.CleanAsync(item, chosen.GetValueOrDefault(item) ?? [], _installed, path => Dispatcher.BeginInvoke(() => now.Text = path.Length == 0 ? Parts.T("Asking for an administrator...") : ShortPath(path)));
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
        {
            Services.Log.Error("removal.clean", ex);
        }
        finally
        {
            IsCleaning = false;
        }

        ShowDone();
        await LoadAppsAsync([]);
    }

    private void ShowDone()
    {
        if (_removal is not { } removal)
            return;
        var parts = new List<UIElement>();
        foreach (var item in removal.Items)
        {
            int removed = item.Entry?.Items.Count(one => one.Error is null) ?? 0, kept = item.Entry?.Items.Count(one => one.Error is not null) ?? 0;
            string line = item.Entry is null ? StateText(item, true)
                : removed == 0 && kept == 0 ? Parts.T(item.Leftovers.Count == 0 ? "Removed. It left nothing behind." : "Removed. Its leftovers are still there.")
                : removed == 1 ? Parts.T("Removed, with 1 leftover.") : LocalizationService.Format("Removed, with {0} leftovers.", removed);
            parts.Add(Parts.Card(this, item.Entry is null ? "\uE7BA" : "\uE73E", item.App.Name, line, null));
            if (kept > 0)
            {
                var heading = Parts.Text(Parts.T("These are still there"), Sizes.SmallText, quiet: true);
                heading.Margin = new Thickness(0, 12, 0, 6);
                parts.Add(heading);
                foreach (var one in item.Entry!.Items.Where(one => one.Error is not null))
                    parts.Add(Parts.Card(this, "\uE7BA", ShortPath(one.Path), Parts.T(one.Error!), null));
            }
        }

        var entries = removal.Items.Select(item => item.Entry).OfType<HistoryEntry>().Where(UninstallEngine.CanUndo).ToList();
        _removalTitle = Parts.T(removal.Items.All(item => item.Entry is not null) ? "Done" : "Done, except for these");
        var answers = new List<UIElement>();
        if (entries.Count > 0)
            answers.Add(WindowParts.Answer("Put it back", () => _ = PutBackAsync(entries)));
        answers.Add(WindowParts.Answer("Back to apps", LeaveRemoval, does: true));
        ShowStep(parts, entries.Count > 0 ? Parts.Text(Parts.T("You can also put it back later, from the history."), Sizes.SmallText, quiet: true) : null, [.. answers]);
    }

    private async Task PutBackAsync(List<HistoryEntry> entries)
    {
        LeaveRemoval();
        Open(HistoryTab);
        foreach (var entry in entries)
            await UndoAsync(entry);
    }

    private void LeaveRemoval()
    {
        _removal = null;
        _steps.Children.Clear();
        _list.ClearTicks();
        if (_currentTab == AppsTab)
            ShowPage(forward: false);
        _ = LoadAppsAsync([]);
    }
}
