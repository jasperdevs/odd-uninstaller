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
    internal Removal? Removal => _removal;
    private string _removalTitle = "";
    /// <summary>The page in whose place it is shown.</summary>
    private System.Windows.Controls.RadioButton _removalTab = null!;
    private readonly StackPanel _steps = new();
    private readonly Border _answers = new() { BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(24, 12, 24, 12) };
    private bool IsCleaning { get; set; }
    /// <summary>From the first click until the removal begins or is called off. A second one at the same time would get lost.</summary>
    private bool _asking;
    /// <summary>The page with what was left behind waits for an answer.</summary>
    private bool _choosing;
    /// <summary>The one whose last page is there. It only waits for somebody to read it.</summary>
    private Removal? _doneWith;

    /// <summary>For tests, which answer questions instead of a person.</summary>
    internal Func<string, string, string, bool>? Answers { get; set; }

    private void SetUpRemoval()
    {
        _removalTab = AppsTab;
        RemovalPage.RowDefinitions.Add(new RowDefinition());
        RemovalPage.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RemovalPage.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Padding = new Thickness(24, 0, 24, 0), Content = _steps });
        _steps.Margin = new Thickness(0, 0, 0, 24);
        _answers.SetResourceReference(Border.BorderBrushProperty, "ThemeSeparatorBrush");
        Grid.SetRow(_answers, 1);
        RemovalPage.Children.Add(_answers);
    }

    private bool Ask(string title, string message, string yes, bool danger = true) =>
        Answers?.Invoke(title, message, yes) ?? Question.Ask(this, title, message, yes, "Cancel", danger);

    /// <summary>Says something that needs no answer.</summary>
    private void Tell(string title, string message)
    {
        if (Answers is null)
            Question.Tell(this, title, message);
        else
            Answers(title, message, "Close");
    }

    private bool IsUpdating()
    {
        if (_updating)
            Tell("OddUninstaller is being updated", "It starts again when that is done. Remove apps after that.");
        return _updating;
    }

    private static string Names(IReadOnlyList<InstalledApp> apps) => apps.Count <= 6 ? string.Join('\n', apps.Select(app => app.Name)) : string.Join('\n', apps.Take(5).Select(app => app.Name)) + "\n" + LocalizationService.Format("and {0} more", apps.Count - 5);

    /// <summary>Asks once, with everything that will happen, and then starts.</summary>
    /// <param name="force">Leaves out their uninstallers.</param>
    internal async Task StartRemovalAsync(IReadOnlyList<InstalledApp> apps, bool force = false)
    {
        // A second click on the same button is only a double click.
        if (apps.Count == 0 || _asking || IsUpdating() || !MakeRoom())
            return;

        List<InstalledApp>? going;
        _asking = true;
        try
        {
            going = await AskForRemovalAsync(apps, force);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex)
        {
            Services.Log.Error("removal.plan", ex);
            Tell("It couldn't be removed", ex.Message);
            return;
        }
        finally
        {
            _asking = false;
            ShowApps(toTop: false);
        }

        if (going is null || _removal is not null)
            return;
        LeaveDetailsQuietly();
        _notice = null;
        _removalTab = AppsTab;
        _removal = new Removal(_engine, going, quiet: _settings.QuietUninstallers || going.Count > 1) { Force = force, MayClose = (app, running, end) => Task.FromResult(MayClose(app, running, end)) };
        _removal.Changed += item =>
        {
            Dispatcher.BeginInvoke(ShowWorking);
            if (item.State == RemovalState.Removing)
                _ = Task.Delay(Patience + TimeSpan.FromMilliseconds(200)).ContinueWith(_ => Dispatcher.BeginInvoke(() =>
                {
                    if (_removal?.Items.Contains(item) == true && item.State == RemovalState.Removing)
                        ShowWorking();
                }), TaskScheduler.Default);
        };
        _removalTitle = going.Count == 1 ? LocalizationService.Format("Removing {0}...", going[0].Name) : LocalizationService.Format("Removing {0} apps...", going.Count);
        ShowWorking();
        Open(AppsTab);
        await GuardAsync(async () =>
        {
            await _removal.UninstallAsync();
            await AfterUninstallAsync();
        });
    }

    /// <summary>Runs a part of a removal. Whatever goes wrong in it, there is a page that says so and a way out of it.</summary>
    private async Task GuardAsync(Func<Task> part)
    {
        try
        {
            await part();
        }
        catch (OperationCanceledException) when (_closing.IsCancellationRequested) { }
        catch (Exception ex)
        {
            Services.Log.Error("removal", ex);
            _choosing = false;
            _doneWith = _removal;
            _removalTitle = Parts.T("It stopped in the middle");
            ShowStep([Lead("What was removed until then is in the history."), Parts.Card(this, "\uE7BA", Parts.T("This is what happened"), ex.Message, null)], null, WindowParts.Answer("Back to apps", LeaveRemoval, does: true));
        }
    }

    /// <summary>The question before it starts. Null when it is called off.</summary>
    private async Task<List<InstalledApp>?> AskForRemovalAsync(IReadOnlyList<InstalledApp> apps, bool force)
    {
        var going = new List<InstalledApp>();
        var also = new List<string>();
        var staying = new List<string>();
        foreach (var app in apps)
        {
            var asking = Task.Run(() => _engine.PlanAsync(app, _closing.Token));
            // The package manager of Linux needs a moment to say what else would go.
            if (await Task.WhenAny(asking, Task.Delay(300)) != asking)
                SummaryText.Text = Parts.T("Checking what needs it...");
            var plan = await asking;
            if (plan.Refused is { } reason)
                staying.Add($"{app.Name}: {Parts.T(reason)}");
            else
                going.Add(app);
            also.AddRange(plan.AlsoRemoved);
        }

        if (going.Count == 0)
        {
            Tell(apps.Count == 1 ? LocalizationService.Format("{0} stays", apps[0].Name) : "These apps stay", string.Join("\n\n", staying));
            return null;
        }

        var says = new List<string>();
        if (going.Count > 1)
            says.Add(Names(going));
        also = [.. also.Distinct().Except(going.Select(app => app.SystemName ?? ""))];
        if (also.Count > 0)
            says.Add(Parts.T("These go too, because they need it:") + " " + string.Join(", ", also));
        if (staying.Count > 0)
            says.Add(Parts.T("These stay:") + "\n" + string.Join('\n', staying));
        bool files = force || going.All(app => UninstallEngine.IsItsFiles(app) || UninstallEngine.HasNoUninstaller(app));
        says.Add(Parts.T(files && !force && going.Count == 1 && UninstallEngine.HasNoUninstaller(going[0]) ? "Its uninstaller is missing, so its files are removed instead. You see all of them first."
            : files ? "You see everything that belongs to it before anything is removed."
            : going.Count > 1 ? "Their uninstallers run one after the other, and ask nothing where they can. That can't be undone. Then you see what they left behind."
            : "Its own uninstaller runs first, and that can't be undone. Then you see what it left behind."));
        if (!Ask(going.Count == 1 ? LocalizationService.Format("Remove {0}?", going[0].Name) : LocalizationService.Format("Remove {0} apps?", going.Count), string.Join("\n\n", says), "Remove"))
            return null;
        return going;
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
        if (_currentTab == _removalTab)
        {
            PageTitleText.Text = _removalTitle;
            MenuChanged(); // a Mac draws the title itself
        }
    }

    private string StateText(RemovalItem item, bool quiet) => item.State switch
    {
        RemovalState.Waiting => Parts.T(_removal?.Items.Count == 1 ? "Getting ready..." : "Waiting"),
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
        // An uninstaller can hang, or have its window behind this one. After a while there is a way on without it.
        bool long_ = removal.Items.Any(item => item is { State: RemovalState.Removing, App.Source: AppSource.Program, Since: { } since } && DateTime.UtcNow - since > Patience);
        var leave = WindowParts.Answer("Stop waiting", removal.StopWaiting, tip: Parts.T("Goes on without this uninstaller. It is not ended."));
        if (long_ && removal.Items.Count(item => item.State == RemovalState.Waiting) == 0)
        {
            ShowStep(parts, Parts.Text(Parts.T("Its uninstaller takes long. It may have a window behind this one."), Sizes.SmallText, quiet: true), leave);
            return;
        }

        // Stop is for the ones that did not begin. What is running is never ended in the middle. One alone begins at once.
        if (removal.Items.Count == 1 || removal.Items.Count(item => item.State == RemovalState.Waiting) == 0 && !removal.Stop.IsCancellationRequested)
        {
            ShowStep(parts, null);
            return;
        }

        var stop = WindowParts.Answer("Stop", () =>
        {
            removal.Stop.Cancel();
            ShowWorking();
        });
        stop.IsEnabled = !removal.Stop.IsCancellationRequested;
        ShowStep(parts, Parts.Text(Parts.T(stop.IsEnabled ? "What is running is finished first." : "It stops after this one..."), Sizes.SmallText, quiet: true, wrap: false), long_ ? [leave, stop] : [stop]);
    }

    /// <summary>How long an uninstaller may take before there is a button to go on without it.</summary>
    internal TimeSpan Patience { get; set; } = TimeSpan.FromSeconds(20);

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

            parts.Add(Parts.Card(this, Glyph(item), item.App.Name, item.IsDone ? Parts.T(item.Force ? "Its uninstaller is left out" : "Removed") : StateText(item, true), choices, below: _narrow == true));
        }

        bool some = removal.Items.Any(item => item.IsDone);
        _removalTitle = Parts.T(some ? "Some apps are still there" : removal.Items.Count == 1 ? "It is still installed" : "They are still installed");
        if (some)
            ShowStep(parts, null, WindowParts.Answer("Continue", () => _ = GuardAsync(ShowLeftoversAsync), does: true));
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
        await GuardAsync(async () =>
        {
            await removal.UninstallAsync(item);
            await AfterUninstallAsync();
        });
    }

    private Task ForceAsync(RemovalItem item) => GuardAsync(async () =>
    {
        if (_removal is { } removal && await removal.ForceAsync(item))
            await AfterUninstallAsync();
    });

    // What it left behind

    private IReadOnlyList<InstalledApp> _installed = [];

    private async Task ShowLeftoversAsync()
    {
        if (_removal is not { } removal)
            return;
        _installed = await WaitingAsync(removal.SearchAsync(_closing.Token), () =>
        {
            _removalTitle = Parts.T("Looking for leftovers...");
            ShowStep([new ProgressBar { IsIndeterminate = true, Height = 4, Margin = new Thickness(0, 4, 0, 16) }, Parts.Text(Parts.T("Folders, settings, shortcuts, services, and startup entries that belong to it."), quiet: true)], null);
        });
        var done = removal.Items.Where(item => item.IsDone).ToList();
        if (done.All(item => item.Leftovers.Count == 0))
        {
            await CleanAsync(done.ToDictionary(item => item, _ => (IReadOnlyList<Leftover>)[]));
            return;
        }

        ShowLeftovers(done);
    }

    /// <summary>
    /// Shows the page for the wait only when there is one. Most of the time the next page is there in a moment, and one that
    /// is gone before anybody could read it looks like a fault.
    /// </summary>
    private async Task<T> WaitingAsync<T>(Task<T> work, Action show)
    {
        _answers.IsEnabled = _steps.IsHitTestVisible = false;
        try
        {
            if (await Task.WhenAny(work, Task.Delay(600)) != work)
                show();
            return await work;
        }
        finally
        {
            _answers.IsEnabled = _steps.IsHitTestVisible = true;
        }
    }

    private void ShowLeftovers(List<RemovalItem> done)
    {
        _choosing = true;
        var ticks = new Dictionary<RemovalItem, List<(CheckBox Box, Leftover Leftover)>>();
        var about = Parts.Text("", Sizes.SmallText, quiet: true);
        AutomationProperties.SetLiveSetting(about, AutomationLiveSetting.Polite);
        bool gone = done.All(item => item.App.Source == AppSource.Gone);
        bool itself = done.Any(item => UninstallEngine.IsItsFiles(item.App) || item.Force);
        bool unsure = itself && done.All(item => UninstallEngine.Ticked(item.App, item.Force, item.Leftovers).Count == 0);
        var remove = WindowParts.Answer("Remove", () => _ = CleanAsync(ticks.ToDictionary(one => one.Key, one => (IReadOnlyList<Leftover>)[.. one.Value.Where(tick => tick.Box.IsChecked == true).Select(tick => tick.Leftover)])), does: true);
        void Count()
        {
            var chosen = ticks.Values.SelectMany(one => one).Where(one => one.Box.IsChecked == true).ToList();
            long size = chosen.Sum(one => one.Leftover.SizeBytes ?? 0);
            string count = LocalizationService.Format("{0} of {1} selected", chosen.Count, ticks.Values.Sum(one => one.Count));
            long rest = ticks.Values.SelectMany(one => one).Where(one => one.Box.IsChecked != true).Sum(one => one.Leftover.SizeBytes ?? 0);
            about.Text = (size > 0 ? $"{count}, {Parts.Size(size)}" : count) + ". " + (rest > 0 ? LocalizationService.Format("The rest stays, {0}.", Parts.Size(rest)) + " " : "") + (chosen.Any(one => one.Leftover.Kind == LeftoverKind.PackageSettings) ? Parts.T("The settings of the package are deleted for good.") : Parts.PutBackHint);
            remove.IsEnabled = chosen.Count > 0;
        }

        bool certain = done.Any(item => UninstallEngine.Ticked(item.App, item.Force, item.Leftovers).Any());
        var parts = new List<UIElement> { Lead(gone ? certain ? "This is left of apps that are gone. What is certain is already selected. Look at the rest first." : "These seem to belong to apps that are gone. Nothing is certain, so nothing is selected." : itself ? unsure ? "This is what belongs to it. Nothing is selected, because it isn't certain that the folder is only the app's." : "This is what belongs to it. What is certain is already selected." : certain ? "It is removed. This is what it left behind, and what is certain is already selected." : "It is removed. This may be left of it. Nothing is certain, so nothing is selected.") };
        foreach (var item in done.Where(item => item.Leftovers.Count > 0))
        {
            var boxes = ticks[item] = [];
            var ticked = UninstallEngine.Ticked(item.App, item.Force, item.Leftovers);
            if (done.Count > 1)
            {
                var name = WindowParts.Heading(item.App.Name);
                name.TextWrapping = TextWrapping.Wrap;
                parts.Add(name);
            }

            foreach (var group in item.Leftovers.GroupBy(one => one.Confidence).OrderByDescending(one => one.Key))
            {
                var own = new List<CheckBox>();
                if (item.Leftovers.Select(one => one.Confidence).Distinct().Count() > 1 || group.Key != Confidence.Sure)
                {
                    var heading = Parts.Text(Parts.T(group.Key switch { Confidence.Sure => "Certain", Confidence.Likely => "Likely, have a look", _ => "Not sure, could belong to something else" }), Sizes.SmallText, quiet: true);
                    heading.Margin = new Thickness(0, 12, 0, 8);
                    if (group.Key == Confidence.Likely && group.Count() > 1)
                    {
                        heading.VerticalAlignment = VerticalAlignment.Center;
                        var all = WindowParts.Answer("Select all", () =>
                        {
                            bool on = own.Any(box => box.IsChecked != true);
                            foreach (var box in own)
                                box.IsChecked = on;
                        });
                        AutomationProperties.SetName(all, $"{Parts.T("Select all")}, {heading.Text}, {item.App.Name}");
                        (all.MinWidth, all.Margin) = (0, new Thickness(0, 8, 0, 6));
                        DockPanel.SetDock(all, Dock.Right);
                        parts.Add(new DockPanel { Children = { all, heading } });
                    }
                    else
                        parts.Add(heading);
                }

                foreach (var same in Alike([.. group]))
                {
                    var box = new CheckBox { IsChecked = same.All(ticked.Contains), MinWidth = 0, Width = 32, Padding = new Thickness(0), VerticalAlignment = VerticalAlignment.Center };
                    box.Checked += (_, _) => Count();
                    box.Unchecked += (_, _) => Count();
                    own.Add(box);
                    boxes.AddRange(same.Select(leftover => (box, leftover)));
                    parts.Add(LeftoverCard(box, same));
                }
            }
        }

        _removalTitle = done.Count == 1 ? done[0].App.Name : Parts.T("Leftovers");
        Count();
        ShowStep(parts, about, WindowParts.Answer(itself || gone ? "Cancel" : "Keep all", () => { if (gone || itself && done.All(item => UninstallEngine.IsItsFiles(item.App) || item.Force)) LeaveRemoval(); else _ = CleanAsync(done.ToDictionary(item => item, _ => (IReadOnlyList<Leftover>)[])); }), remove);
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

    /// <summary>
    /// An app can have fifty kinds of files, each with a key that says the same. Those are one line, or nobody would find
    /// the three folders between them.
    /// </summary>
    private static IEnumerable<IReadOnlyList<Leftover>> Alike(IReadOnlyList<Leftover> all) =>
        all.GroupBy(one => (one.Kind, one.Reason, one.Confidence)).SelectMany(same => same.Count() >= 4 && same.Key.Kind is LeftoverKind.RegistryKey or LeftoverKind.RegistryValue ? [[.. same]] : same.Select(one => (IReadOnlyList<Leftover>)[one]));

    /// <param name="box">Null when there is nothing to choose.</param>
    /// <param name="same">One, or several that say the same.</param>
    private Border LeftoverCard(CheckBox? box, IReadOnlyList<Leftover> same)
    {
        var leftover = same[0];
        var row = new Grid { MinHeight = 44 };
        foreach (var width in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto })
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        var path = Parts.Text(same.Count == 1 ? ShortPath(leftover.Path) : LocalizationService.Format("{0} entries in the registry", same.Count));
        path.ToolTip = same.Count == 1 ? leftover.Path : null;
        LocalizationService.SetIsLeftToRight(path, same.Count == 1);
        var reason = Parts.Text($"{Kind(leftover.Kind)}. {Parts.T(leftover.Reason)}", Sizes.SmallText, quiet: true);
        reason.Margin = new Thickness(0, 2, 0, 0);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 16, 0), Children = { path, reason } };
        FrameworkElement size = Parts.Text(Parts.Size(leftover.SizeBytes), quiet: true, wrap: false);
        if (same.Count > 1)
        {
            var list = Parts.Text(string.Join('\n', same.Select(one => one.Path)), Sizes.SmallText, quiet: true);
            LocalizationService.SetIsLeftToRight(list, true);
            list.Margin = new Thickness(0, 8, 0, 8);
            list.Visibility = Visibility.Collapsed;
            words.Children.Add(list);
            Wpf.Ui.Controls.Button more = null!;
            more = Parts.IconButton("\uE70D", "Show details", () =>
            {
                bool open = list.Visibility != Visibility.Visible;
                list.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
                more.RenderTransform = open ? new System.Windows.Media.ScaleTransform(1, -1, 16, 16) : null;
                more.ToolTip = Parts.T(open ? "Hide details" : "Show details");
                AutomationProperties.SetName(more, (string)more.ToolTip);
            });
            size = more;
        }

        size.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(words, 1);
        Grid.SetColumn(size, 2);
        if (box is not null)
        {
            row.Children.Add(box);
            AutomationProperties.SetName(box, same.Count == 1 ? leftover.Path : path.Text);
            AutomationProperties.SetHelpText(box, reason.Text);
        }
        else
            words.Margin = new Thickness(16, 0, 16, 0);
        row.Children.Add(words);
        row.Children.Add(size);
        return new Border { Style = (Style)FindResource("SettingCard"), Child = row };
    }

    /// <summary>With ~ for the own folder, on systems where that is known.</summary>
    private string ShortPath(string path) => ShownPath?.Invoke(path) ?? (!Parts.SeparateRows && path.StartsWith(_engine.Computer.Paths.Home + "/", StringComparison.Ordinal) ? "~" + path[_engine.Computer.Paths.Home.Length..] : path);

    /// <summary>For pictures of a made-up computer, whose folders are inside of a temporary one.</summary>
    internal Func<string, string>? ShownPath { get; set; }

    // The end of it

    private Task CleanAsync(Dictionary<RemovalItem, IReadOnlyList<Leftover>> chosen) => GuardAsync(async () =>
    {
        if (_removal is not { } removal || IsCleaning)
            return;
        IsCleaning = true;
        _choosing = false;
        try
        {
            var now = Parts.Text("", Sizes.SmallText, quiet: true, wrap: false);
            async Task<bool> WorkAsync()
            {
                await removal.CleanAsync(chosen, _installed, path => Dispatcher.BeginInvoke(() => now.Text = path.Length == 0 ? Parts.T("Asking for an administrator...") : ShortPath(path)));
                return true;
            }

            await WaitingAsync(WorkAsync(), () =>
            {
                _removalTitle = Parts.T("Cleaning up...");
                ShowStep([new ProgressBar { IsIndeterminate = true, Height = 4, Margin = new Thickness(0, 4, 0, 16) }, now], null);
            });
        }
        finally
        {
            IsCleaning = false;
            CloseIfAsked();
        }

        // What is gone leaves the list at once, not when all of it was read again.
        _apps = [.. _apps.Where(app => !removal.Items.Any(item => item.App.Id == app.Id && item.Entry?.AppRemoved == true))];
        if (_removalTab == AppsTab && removal.Items.All(WentWell))
        {
            ShowNotice(removal);
            return;
        }

        ShowDone();
        await LoadAppsAsync([]);
    });

    private static bool WentWell(RemovalItem item) => item.App.Source == AppSource.Gone ? item.Entry is null || item.Entry.Problem is null && item.Entry.Items.All(one => one.Error is null)
        : item.Entry is { AppRemoved: true, Problem: null } entry && entry.Items.All(one => one.Error is null);

    /// <summary>What was done last, under the list. A page of its own for "it worked" would only be one more click before the next app.</summary>
    private (string Text, bool Itself, IReadOnlyList<HistoryEntry> Entries)? _notice;

    /// <summary>Whether what can be put back is the app too. What an uninstaller took away has to be installed again.</summary>
    private static bool ItselfGoes(RemovalItem item) => item.Force || UninstallEngine.IsItsFiles(item.App);
    private static string PutBack(bool itself) => itself ? "Put it back" : "Put leftovers back";

    private void ShowNotice(Removal removal)
    {
        var entries = removal.Items.Select(item => item.Entry).OfType<HistoryEntry>().ToList();
        int leftovers = removal.Items.Sum(item => ItselfGoes(item) ? 0 : item.Entry!.Items.Count);
        bool one = removal.Items.Count == 1, itself = removal.Items.All(ItselfGoes);
        string name = one ? removal.Items[0].App.Name : LocalizationService.Format("{0} apps", removal.Items.Count);
        string text = leftovers == 1 ? LocalizationService.Format("{0} and 1 leftover are removed.", name) : leftovers > 1 ? LocalizationService.Format("{0} and {1} leftovers are removed.", name, leftovers)
            : LocalizationService.Format(one ? "{0} is removed." : "{0} are removed.", name) + (itself ? "" : " " + Parts.T(removal.Items.Any(item => item.Leftovers.Count > 0) ? "What was left behind is still there." : "Nothing was left behind."));
        if (removal.Items.Any(item => item.NeedsRestart))
            text += " " + Parts.T("Restart the computer to finish.");
        _notice = (text, itself, [.. entries.Where(UninstallEngine.CanUndo)]);
        LeaveRemoval();
    }

    private UIElement Notice(string text, bool itself, IReadOnlyList<HistoryEntry> entries)
    {
        var about = Parts.Text(text);
        about.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetLiveSetting(about, AutomationLiveSetting.Polite);
        var row = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
        if (entries.Count > 0)
            row.Children.Add(WindowParts.Answer(PutBack(itself), () => _ = PutBackAsync(entries)));
        var close = Parts.IconButton("\uE711", "Close", () => { _notice = null; ShowSelection(); });
        close.Margin = new Thickness(8, 0, 0, 0);
        row.Children.Add(close);
        DockPanel.SetDock(row, Dock.Right);
        return new DockPanel { Children = { row, about } };
    }

    private void ShowDone()
    {
        if (_removal is not { } removal)
            return;
        _doneWith = removal;
        var parts = new List<UIElement>();
        foreach (var item in removal.Items)
        {
            int removed = item.Entry?.Items.Count(one => one.Error is null) ?? 0, kept = item.Entry?.Items.Count(one => one.Error is not null) ?? 0;
            bool gone = item.Entry?.AppRemoved == true;
            // Those of which nothing was chosen are as they were, and nobody has to read that.
            if (item.App.Source == AppSource.Gone && item.Entry is null)
                continue;
            string line = item.App.Source == AppSource.Gone && item.Entry!.Problem is null ? (removed == 1 ? Parts.T("1 leftover is gone.") : LocalizationService.Format("{0} leftovers are gone.", removed)) + (item.Leftovers.Count - item.Entry.Items.Count is > 0 and var stay ? " " + LocalizationService.Format("Not selected and still there: {0}.", stay) : "")
                : item.Entry is null ? item.IsDone ? Parts.T("It is still there. Nothing was changed.") : StateText(item, true)
                : item.Entry.Problem is { } problem ? Parts.T("The history can't be written, and without it nothing is removed.") + " " + problem
                : !gone ? removed == 0 ? Parts.T("It is still there. Nothing was changed.") : Parts.T("It is still there. Some of what belongs to it was removed.")
                : (item.Force || UninstallEngine.IsItsFiles(item.App) && removed == 1) && kept == 0 ? Parts.T("Removed.")
                : removed == 0 && kept == 0 ? Parts.T(item.Leftovers.Count == 0 ? "Removed. It left nothing behind." : "Removed. Its leftovers are still there.")
                : removed == 1 ? Parts.T("The app and 1 leftover are removed.") : LocalizationService.Format("The app and {0} leftovers are removed.", removed);
            parts.Add(Parts.Card(this, gone || item.App.Source == AppSource.Gone && kept == 0 ? "\uE73E" : "\uE7BA", item.App.Name, line, null));
            if (kept > 0)
            {
                var heading = Parts.Text(Parts.T("These are still there"), Sizes.SmallText, quiet: true);
                heading.Margin = new Thickness(0, 12, 0, 8);
                parts.Add(heading);
                foreach (var one in item.Entry!.Items.Where(one => one.Error is not null))
                    parts.Add(Parts.Card(this, "\uE7BA", ShortPath(one.Path), Parts.T(one.Error!), null));
            }
        }

        var entries = removal.Items.Select(item => item.Entry).OfType<HistoryEntry>().Where(UninstallEngine.CanUndo).ToList();
        _removalTitle = Parts.T(removal.Items.All(WentWell) ? "Done" : "Done, except for these");
        var answers = new List<UIElement>();
        if (entries.Count > 0)
            answers.Add(WindowParts.Answer(PutBack(removal.Items.Where(item => item.Entry is not null).All(ItselfGoes)), () => _ = PutBackAsync(entries)));
        answers.Add(WindowParts.Answer(_removalTab == AppsTab ? "Back to apps" : "Back", LeaveRemoval, does: true));
        ShowStep(parts, entries.Count > 0 ? Parts.Text(Parts.T("You can also put it back later, from the history."), Sizes.SmallText, quiet: true) : null, [.. answers]);
    }

    private async Task PutBackAsync(IReadOnlyList<HistoryEntry> entries)
    {
        // Leftovers of others may be going away in this moment.
        if (!MakeRoom())
            return;
        _notice = null;
        LeaveRemoval();
        Open(HistoryTab);
        foreach (var entry in entries)
            await UndoAsync(entry);
    }

    /// <summary>
    /// One thing at a time. A search and a page that nothing was done with yet make room for the next, and so does one that is
    /// done with. Whatever is in the middle stays, and says so: a button that does nothing looks broken.
    /// </summary>
    private bool MakeRoom()
    {
        if (_asking)
        {
            Tell("One moment", "It is still being checked what goes with the app. Then you are asked.");
            return false;
        }

        if (_removal is { } removal && removal != _doneWith && !(_choosing && !IsCleaning && removal.Items.All(item => item.App.Source == AppSource.Gone)))
        {
            Tell("Something is still being removed", LocalizationService.Format("Finish that first. You find it under {0}.", (string)_removalTab.Content));
            return false;
        }

        _look = null;
        if (_removal is not null || _looking)
        {
            (_removal, _choosing, _looking) = (null, false, false);
            _steps.Children.Clear();
        }

        return true;
    }

    private void LeaveRemoval()
    {
        // What was ticked for this is done with. What was ticked beside it stays.
        var done = _removal?.Items.Select(item => item.App.Id).ToList() ?? [];
        _removal = null;
        _choosing = false;
        _steps.Children.Clear();
        foreach (var id in done)
            _list.Tick(id, false);
        ShowApps(toTop: false);
        if (_currentTab == _removalTab)
            ShowPage(forward: false);
        _ = LoadAppsAsync([]);
    }
}
