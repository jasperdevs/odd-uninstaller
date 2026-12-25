using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using OddUninstaller.Engine;
using OddUninstaller.Services;
using OddUninstaller.UI;
using Xunit;

namespace OddUninstaller.Tests;

/// <summary>
/// Goes through the window as a person would, in every look and with made-up apps, and takes a picture of each page.
/// The version for Linux and macOS compiles this file too.
/// </summary>
[Collection("App")]
public class WindowTests
{
    private static MainWindow Make(StandIn system, SystemKind kind, bool dark, Settings? settings = null, double width = 940, double height = 680, IReadOnlyList<string>? dropped = null)
    {
        AppThread.UseLook(kind, dark);
        return DemoWindow.Make(system, settings, width, height, dropped);
    }

    private static MainWindow Open(StandIn system, SystemKind kind, bool dark, Settings? settings = null, double width = 940, double height = 680, IReadOnlyList<string>? dropped = null)
    {
        var window = Make(system, kind, dark, settings, width, height, dropped);
        window.Show();
        Until(() => window.Apps.Count > 0);
        AppThread.Settle();
        return window;
    }

    /// <summary>Runs what waits on the thread of the window, until something is so.</summary>
    internal static void Until(Func<bool> so)
    {
        var time = Stopwatch.StartNew();
        while (!so())
        {
            Assert.True(time.Elapsed < TimeSpan.FromSeconds(60), "It did not happen in time.");
            AppThread.Settle();
            Thread.Sleep(5);
        }

        AppThread.Settle();
    }

    public static IEnumerable<object[]> Looks => AppThread.Looks.Select(one => new object[] { one.Look, one.Kind, one.Dark });

    /// <summary>A picture of the window, once nothing in it moves any more.</summary>
    private static void Take(Window window, string look, bool dark, string page)
    {
        if (Environment.GetEnvironmentVariable("ODDUNINSTALLER_TEST_PICTURES") is { Length: > 0 })
            for (var time = Stopwatch.StartNew(); time.ElapsedMilliseconds < 300; Thread.Sleep(10))
                AppThread.Settle();
        AppThread.Save(window, $"{look}-{(dark ? "dark" : "light")}-{page}");
    }

    private static IEnumerable<T> All<T>(DependencyObject root) where T : DependencyObject
    {
        if (root is T found)
            yield return found;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            foreach (var inner in All<T>(VisualTreeHelper.GetChild(root, i)))
                yield return inner;
    }

    internal static void Click(Window window, string text)
    {
        var button = All<Wpf.Ui.Controls.Button>(window).First(one => one.IsVisible && one.Content as string == text);
        Assert.True(button.IsEnabled);
        button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        AppThread.Settle();
    }

    private static bool Shows(Window window, string text) => All<TextBlock>(window).Any(one => one.IsVisible && one.Text.Contains(text, StringComparison.Ordinal));

    [Theory, MemberData(nameof(Looks))]
    public void RemovesAnAppAndPutsItBack(string look, SystemKind kind, bool dark) => AppThread.Run(() =>
    {
        using var system = Demo.Create(kind);
        var window = Open(system, kind, dark);
        try
        {
            Assert.Equal(13, window.Apps.Count);
            Until(() => window.Apps.All(app => app.SizeBytes is not null));
            Take(window, look, dark, "1-apps");
            var questions = new List<string>();
            window.Answers = (title, _, _) => { questions.Add(title); return true; };
            var going = window.Apps.Single(app => app.Name == "Inkwell");
            _ = window.StartRemovalAsync([going]);
            Until(() => Shows(window, "selected"));
            Assert.Equal(["Remove Inkwell?"], questions);
            Take(window, look, dark, "2-leftovers");
            // What only has a similar name is shown, and not ticked.
            var boxes = All<CheckBox>(window.RemovalPage).ToList();
            Assert.Contains(boxes, box => box.IsChecked == false);
            Assert.All(boxes.Where(box => System.Windows.Automation.AutomationProperties.GetName(box).Contains("hemes", StringComparison.Ordinal)), box => Assert.False(box.IsChecked));
            foreach (var scroll in All<ScrollViewer>(window.RemovalPage))
                scroll.ScrollToEnd();
            Take(window, look, dark, "13-unsure");
            Click(window, "Remove");
            // On a Mac an app is its files, so it comes back whole. An uninstaller takes it away for good.
            string back = kind == SystemKind.Mac ? "Put it back" : "Put leftovers back";
            Until(() => All<Wpf.Ui.Controls.Button>(window).Any(one => one.IsVisible && one.Content as string == back));
            Take(window, look, dark, "3-done");
            Until(() => window.Apps.Count == 12);

            Click(window, back);
            Until(() => system.Engine.History.Load().Single().Items.Any(item => item.Restored));
            Until(() => !Shows(window, "Putting it back"));
            Take(window, look, dark, "4-history");
        }
        finally { window.Close(); }
    });

    [Theory, MemberData(nameof(Looks))]
    public void OtherPagesAndWidths(string look, SystemKind kind, bool dark) => AppThread.Run(() =>
    {
        using var system = Demo.Create(kind);
        TerminalCommand.Pretend = true;
        var window = Open(system, kind, dark);
        try
        {
            Until(() => window.Apps.All(app => app.SizeBytes is not null));
            window.SearchBox.Text = "in";
            Take(window, look, dark, "12-search");
            window.SearchBox.Text = "";
            AppThread.Settle();
            window.List.Tick(window.Apps[2].Id, true);
            window.List.Tick(window.Apps[4].Id, true);
            Take(window, look, dark, "5-selected");
            window.SettingsTab.IsChecked = true;
            Take(window, look, dark, "6-settings");
            foreach (var scroll in All<ScrollViewer>(window))
                scroll.ScrollToEnd();
            Take(window, look, dark, "15-settings-end");
            window.AboutTab.IsChecked = true;
            Take(window, look, dark, "7-about");
            window.HistoryTab.IsChecked = true;
            Until(() => Shows(window, "Nothing removed yet"));
            Take(window, look, dark, "14-no-history");
        }
        finally {
            TerminalCommand.Pretend = false; window.Close(); }

        // For the picture of all three systems.
        window = Open(system, kind, dark, width: 857);
        try
        {
            Until(() => window.Apps.All(app => app.SizeBytes is not null));
            Take(window, look, dark, "20-three");
        }
        finally { window.Close(); }

        window = Open(system, kind, dark, width: 520, height: 560);
        try
        {
            Take(window, look, dark, "8-narrow");
            window.SearchBox.Text = "zzz";
            Take(window, look, dark, "9-nothing");
            Assert.True(Shows(window, "No apps match your search"));
        }
        finally { window.Close(); }
    });

    [Theory, MemberData(nameof(Looks))]
    public void StartsWithOneQuestion(string look, SystemKind kind, bool dark) => AppThread.Run(() =>
    {
        using var system = Demo.Create(kind);
        var settings = new Settings { Welcomed = false };
        var main = Make(system, kind, dark, settings);
        try
        {
            foreach (bool later in new[] { true, false })
            {
                var window = new WelcomeWindow(main, settings) { ShowActivated = false, ShowInTaskbar = false };
                window.Show();
                AppThread.Settle();
                Assert.True(Shows(window, "Welcome to OddUninstaller"));
                Assert.Equal((520d, 560d), (window.Width, window.Height));
                if (later)
                    window.NotNow();
                else
                {
                    Take(window, look, dark, "21-first-start");
                    var toggle = Assert.Single(All<Wpf.Ui.Controls.ToggleSwitch>(window));
                    toggle.IsChecked = true;
                    Click(window, "Start");
                }

                Assert.False(window.IsVisible);
                Assert.Equal(!later, settings.Welcomed);
            }

            Assert.True(settings.QuietUninstallers);
            Assert.True(Settings.Load().QuietUninstallers);
        }
        finally { main.Close(); }
    });

    [Theory, MemberData(nameof(Looks))]
    public void ShowsDetailsAndWhatIsLeftOfOthers(string look, SystemKind kind, bool dark) => AppThread.Run(() =>
    {
        using var system = Demo.Create(kind);
        var window = Open(system, kind, dark);
        try
        {
            Until(() => window.Apps.All(app => app.SizeBytes is not null));
            var inkwell = window.Apps.Single(app => app.Name == "Inkwell");
            var opened = new List<string>();
            string copied = "";
            window.OpenAddress = opened.Add;
            window.CopyText = text => copied = text;
            var menu = window.MenuOf(inkwell);
            Assert.True(menu.Items.Count >= 2);
            // It has letters, also beside a button that has a font of icons.
            menu.PlacementTarget = All<Wpf.Ui.Controls.Button>(window).First(one => one.IsVisible && one.Content as string == "\uE712");
            menu.IsOpen = true;
            AppThread.Settle();
            Assert.All(menu.Items.OfType<System.Windows.Controls.MenuItem>(), item => Assert.DoesNotContain("Icons", item.FontFamily.Source));
            menu.IsOpen = false;
            _ = window.ShowDetailsAsync(inkwell);
            Until(() => Shows(window, "Looking changes nothing."));
            Assert.True(Shows(window, "Inkwell Labs") || kind != SystemKind.Windows);
            Take(window, look, dark, "16-details");
            Click(window, "Look it up online");
            Assert.StartsWith("https://duckduckgo.com/?q=Inkwell", Assert.Single(opened));
            Click(window, "Copy details");
            Assert.StartsWith("Inkwell" + Environment.NewLine, copied);
            Assert.Equal(kind == SystemKind.Windows, copied.Contains(@"Registry: HK", StringComparison.Ordinal));
            Assert.Equal(@"HKLM\Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\A", MainWindow.Address(@"HKLM32\Software\Microsoft\Windows\CurrentVersion\Uninstall\A"));
            Click(window, "Back to apps");
            Until(() => window.List.IsVisible);

            // Those that are gone. Looking changes nothing, and what is only likely is not ticked.
            window.LeftoversTab.IsChecked = true;
            AppThread.Settle();
            Take(window, look, dark, "17-leftovers");
            _ = window.LookForGoneAsync(null);
            Until(() => Shows(window, "selected"));
            Take(window, look, dark, "18-gone");
            Assert.True(Shows(window, "Saltmarsh"));
            var boxes = All<CheckBox>(window.RemovalPage).ToList();
            Assert.Contains(boxes, box => box.IsChecked == false);
            boxes.ForEach(box => box.IsChecked = true);
            Click(window, "Remove");
            Until(() => Shows(window, "Done"));
            Take(window, look, dark, "19-gone-done");
            Assert.True(Shows(window, "gone."));
            Click(window, "Back");
            Until(() => Shows(window, "Look for all of them"));
            _ = window.LookForGoneAsync(null);
            Until(() => Shows(window, "Nothing leads to an app that is gone."));
            Click(window, "Back");
            var said = new List<string>();
            _ = window.LookForGoneAsync("Inkwell");
            Until(() => Shows(window, "is in the list of apps"));
            Click(window, "Back");
            Assert.True(system.Engine.History.Load().Count >= 1);
        }
        finally { window.Close(); }
    });

    [Fact]
    public void SelectsAndSavesTheWholeList() => AppThread.Run(() =>
    {
        using var system = Demo.Create(SystemKind.Windows);
        var window = Open(system, SystemKind.Windows, false);
        string file = Path.Combine(system.Folder, "apps.csv");
        try
        {
            window.List.TickAll();
            Assert.Equal(13, window.List.Ticked.Count);
            window.List.TickAll();
            Assert.Empty(window.List.Ticked);
            window.SearchBox.Text = "kiln";
            AppThread.Settle();
            window.AskForFile = () => file;
            window.SaveList();
            Assert.Equal(2, File.ReadAllLines(file).Length);
            // Nothing has this name, but something may be left of it.
            window.SearchBox.Text = "Saltmarsh";
            AppThread.Settle();
            Click(window, "Look for its leftovers");
            Until(() => Shows(window, "selected"));
            // Nothing was done with them yet, so the next thing takes their place instead of doing nothing.
            _ = window.ShowDetailsAsync(window.Apps.Single(app => app.Name == "Kiln Editor"));
            Until(() => Shows(window, "What belongs to it") && window.PageTitleText.Text == "Kiln Editor");
            _ = window.LookForGoneAsync(null);
            _ = window.LookForGoneAsync("Saltmarsh");
            Until(() => Shows(window, "selected"));
            Assert.False(Shows(window, "Wren Chat"));
            Click(window, "Cancel");
            Until(() => Shows(window, "Look for all of them"));
        }
        finally { window.Close(); }
    });

    /// <summary>Its uninstaller is gone, so nobody has to fail first to get to its files.</summary>
    [Theory, InlineData(true), InlineData(false)]
    public void GoesOnWithoutAnUninstaller(bool missing) => AppThread.Run(() =>
    {
        using var system = Demo.Create(SystemKind.Windows);
        if (missing)
            File.Delete(system.At("Program Files/Inkwell/uninstall.exe"));
        var window = Open(system, SystemKind.Windows, false);
        try
        {
            window.Answers = (_, _, _) => true;
            _ = window.StartRemovalAsync([window.Apps.Single(app => app.Name == "Inkwell")], force: !missing);
            Until(() => Shows(window, "This is what belongs to it."));
            Assert.Empty(system.Runner.Ran);
            Click(window, "Remove");
            Until(() => Shows(window, "Inkwell is removed"));
            Assert.False(Directory.Exists(system.At("Program Files/Inkwell")));
        }
        finally { window.Close(); }
    });

    [Fact]
    public void ABrokenUninstallerCanBeLeftOut() => AppThread.Run(() =>
    {
        var (look, kind, dark) = AppThread.Looks.First(one => one.Dark);
        if (kind != SystemKind.Windows)
            return;
        using var system = Demo.Create(kind);
        system.Runner.Uninstall = (_, _) => new UninstallOutcome(true, 0, null); // says yes and does nothing
        var window = Open(system, kind, dark);
        try
        {
            window.Answers = (_, _, _) => true;
            _ = window.StartRemovalAsync([.. window.Apps.Where(app => app.Name is "Inkwell" or "Sundial")]);
            Until(() => Shows(window, "They are still installed"));
            Take(window, look, dark, "10-problems");
            Click(window, "Remove it anyway");
            Until(() => Shows(window, "left out"));
            Click(window, "Continue");
            Until(() => Shows(window, "selected"));
            Take(window, look, dark, "11-anyway");
            Click(window, "Remove");
            Until(() => Shows(window, "Done, except"));
            Assert.False(Directory.Exists(system.At("Program Files/Inkwell")));
            Assert.True(Directory.Exists(system.At("Program Files/Sundial")));
        }
        finally { window.Close(); }
    });

    /// <summary>A row that moves while somebody clicks is another app.</summary>
    [Fact]
    public void RowsStayWhereTheyAreWhileSizesArrive() => AppThread.Run(() =>
    {
        using var system = Demo.Create(SystemKind.Windows);
        var window = Open(system, SystemKind.Windows, false, new Settings { CheckForUpdates = false, ShowNewsAfterUpdate = false, Sort = SortBy.Size });
        try
        {
            Until(() => window.Apps.All(app => app.SizeBytes is not null));
            Until(() => MainWindow.Pick(window.Apps, "", null, SortBy.Size).Select(app => app.Id).SequenceEqual(window.List.Apps.Select(app => app.Id)));
            var before = window.List.Apps.Select(app => app.Id).ToList();
            var more = window.List.Apps.ToList();
            more[2] = more[2] with { SizeBytes = 987L << 30 };
            window.List.Update(more);
            AppThread.Settle();
            Assert.Equal(before, window.List.Apps.Select(app => app.Id));
            Assert.True(Shows(window, Parts.Size(987L << 30)));
        }
        finally { window.Close(); }
    });

    [Fact]
    public async Task SearchingAndSorting()
    {
        using var system = Demo.Create(SystemKind.Windows);
        var apps = await system.Engine.ListAsync();
        Assert.Equal("Driftwood", MainWindow.Pick(apps, "", null, SortBy.Size)[0].Name);
        Assert.Equal("Fieldbook", MainWindow.Pick(apps, "", null, SortBy.Installed)[0].Name);
        // The one nobody has touched for the longest time comes first, and one that is not known last.
        var used = MainWindow.Pick(apps, "", null, SortBy.LastUsed);
        Assert.Equal(("Papercut Scanner", "Lantern VPN"), (used[0].Name, used[^1].Name));
        Assert.Equal(["Papercut Scanner"], MainWindow.Pick(apps, "imaging pap", null, SortBy.Name).Select(app => app.Name));
    }

    [Fact]
    public void ManyAppsStaySmooth() => AppThread.Run(() =>
    {
        var (_, kind, dark) = AppThread.Looks.First();
        using var system = Demo.Create(kind);
        var window = Open(system, kind, dark);
        try
        {
            window.List.Show([.. Enumerable.Range(0, 5000).Select(i => new InstalledApp { Id = "x" + i, Name = "App " + i, Source = AppSource.Program })], toTop: true);
            AppThread.Settle();
            Assert.InRange(All<CheckBox>(window.List).Count(), 5, 40);
        }
        finally { window.Close(); }
    });

    // What a review found

    private static Removal RemovalOf(MainWindow window) => window.Removal!;

    [Fact]
    public void StopKeepsWhatIsAlreadyDone() => AppThread.Run(() =>
    {
        using var system = Demo.Create(SystemKind.Windows);
        var window = Open(system, SystemKind.Windows, false);
        try
        {
            window.Answers = (_, _, _) => true;
            var uninstall = system.Runner.Uninstall;
            system.Runner.Uninstall = (program, arguments) =>
            {
                RemovalOf(window).Stop.Cancel();
                return uninstall(program, arguments);
            };
            _ = window.StartRemovalAsync([.. window.Apps.Where(app => app.Name is "Inkwell" or "Sundial")]);
            Until(() => Shows(window, "Some apps are still there"));
            Assert.Single(system.Runner.Ran);
            Assert.Equal("Inkwell", system.Engine.History.Load().Single().AppName);
            Click(window, "Continue");
            Until(() => Shows(window, "selected"));
            Click(window, "Remove");
            Until(() => Shows(window, "Done, except for these"));
            Assert.False(Directory.Exists(system.At("home/me/AppData/Local/Inkwell")));
            Assert.True(Directory.Exists(system.At("Program Files/Sundial")));
        }
        finally { window.Close(); }
    });

    [Fact]
    public void ClosingAsksWhileSomethingWouldBeLost() => AppThread.Run(() =>
    {
        using var system = Demo.Create(SystemKind.Windows);
        var window = Open(system, SystemKind.Windows, false);
        var asked = new List<string>();
        bool yes = true, closed = false;
        window.Closed += (_, _) => closed = true;
        window.Answers = (title, _, _) => { asked.Add(title); return yes; };
        _ = window.StartRemovalAsync([window.Apps.Single(app => app.Name == "Inkwell")]);
        Until(() => Shows(window, "selected"));
        // It is in the history from the moment it is gone.
        Assert.True(system.Engine.History.Load().Single().AppRemoved);
        yes = false;
        window.Close();
        Assert.False(closed);
        yes = true;
        window.Close();
        Assert.True(closed);
        Assert.Equal(["Remove Inkwell?", "Close without cleaning up?", "Close without cleaning up?"], asked);
    });

    /// <summary>Some uninstallers never end. The window goes on without them, and does not end them.</summary>
    [Fact]
    public void GoesOnWithoutAnUninstallerThatHangs() => AppThread.Run(() =>
    {
        using var system = Demo.Create(SystemKind.Windows);
        using var end = new ManualResetEventSlim();
        system.Runner.Uninstall = (_, _) => { end.Wait(TimeSpan.FromMinutes(2)); return new UninstallOutcome(false, 1, null); };
        var window = Open(system, SystemKind.Windows, false);
        window.Answers = (_, _, _) => true;
        window.Patience = TimeSpan.FromMilliseconds(300);
        _ = window.StartRemovalAsync([window.Apps.Single(app => app.Name == "Inkwell")]);
        Until(() => Shows(window, "It may have a window behind this one."));
        Click(window, "Stop waiting");
        Until(() => Shows(window, "Look for its window and close it first."));
        Click(window, "Back to apps");
        end.Set();
        AppThread.Settle();
        window.Close();
    });

    /// <summary>What was ticked beside it stays ticked, and Remove in a ticked row means all that are.</summary>
    [Fact]
    public void KeepsWhatElseIsTicked() => AppThread.Run(() =>
    {
        using var system = Demo.Create(SystemKind.Windows);
        var window = Open(system, SystemKind.Windows, false);
        var asked = new List<string>();
        window.Answers = (title, _, _) => { asked.Add(title); return asked.Count > 2; };
        string[] ticked = ["Cadence Player", "Fieldbook"];
        foreach (var app in window.Apps.Where(app => ticked.Contains(app.Name)))
            window.List.Tick(app.Id, true);
        void Remove(string name) => All<Wpf.Ui.Controls.Button>(window).First(one => one.IsVisible && System.Windows.Automation.AutomationProperties.GetName(one) == "Remove " + name).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Remove("Fieldbook");
        Until(() => asked.Count == 1);
        AppThread.Settle();
        Remove("Bluebird Mail");
        Until(() => asked.Count == 2);
        AppThread.Settle();
        Remove("Bluebird Mail");
        Until(() => window.Apps.All(app => app.Name != "Bluebird Mail"));
        Until(() => Shows(window, "2 apps selected"));
        Assert.Equal(["Remove 2 apps?", "Remove Bluebird Mail?", "Remove Bluebird Mail?"], asked);
        window.Close();
    });

    [Fact]
    public void ClosingWaitsForAnUndo() => AppThread.Run(() =>
    {
        using var system = Demo.Create(SystemKind.Windows);
        var window = Open(system, SystemKind.Windows, false);
        window.Answers = (_, _, _) => true;
        _ = window.StartRemovalAsync([window.Apps.Single(app => app.Name == "Inkwell")]);
        Until(() => Shows(window, "selected"));
        Click(window, "Remove");
        Until(() => Shows(window, "Inkwell and 7 leftovers are removed"));
        bool closed = false;
        window.Closed += (_, _) => closed = true;
        var back = All<Wpf.Ui.Controls.Button>(window).First(one => one.IsVisible && one.Content as string == "Put leftovers back");
        back.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        window.Close();
        Assert.False(closed);
        Until(() => closed);
        Assert.True(system.Engine.History.Load().Single().Items.All(item => item.Restored));
    });

    [Fact]
    public void ShowsTheCommandForWhatIsTicked() => AppThread.Run(() =>
    {
        using var system = Demo.Create(SystemKind.Windows);
        var window = Open(system, SystemKind.Windows, dark: false);
        try
        {
            Assert.Equal("odduninstaller remove Inkwell 'Kiln Editor'", window.CommandFor([.. window.Apps.Where(app => app.Name is "Inkwell" or "Kiln Editor")]));
        }
        finally
        {
            window.Close();
        }
    });

    [Theory, InlineData(true), InlineData(false)]
    public void NeverSaysRemovedWhenItIsStillThere(bool locked) => AppThread.Run(() =>
    {
        if (locked && !OperatingSystem.IsWindows())
            return; // elsewhere an open file can be moved
        using var system = Demo.Create(SystemKind.Windows);
        string program = system.Write("Tools/Zephyr Tool/ZephyrTool.exe");
        system.Write("home/me/AppData/Local/Zephyr Tool/x.txt");
        var window = Open(system, SystemKind.Windows, false);
        FileStream? held = null;
        try
        {
            window.Answers = (_, _, _) => true;
            window.RemoveFiles([system.At("Tools/Zephyr Tool")]);
            Until(() => Shows(window, "selected"));
            if (locked)
                held = new FileStream(program, FileMode.Open, FileAccess.Read, FileShare.None);
            else
                All<CheckBox>(window.RemovalPage).First(box => System.Windows.Automation.AutomationProperties.GetName(box).Contains("Tools", StringComparison.Ordinal)).IsChecked = false;
            Click(window, "Remove");
            Until(() => Shows(window, "Done, except for these"));
            Assert.True(Shows(window, "It is still there."));
            Assert.True(File.Exists(program));
            Assert.False(system.Engine.History.Load().Single().AppRemoved);
        }
        finally { held?.Dispose(); window.Close(); }
    });

    [Fact]
    public void WaitsForTheListBeforeItTakesWhatIsDropped() => AppThread.Run(() =>
    {
        using var system = Demo.Create(SystemKind.Windows);
        var window = Make(system, SystemKind.Windows, false);
        window.Answers = (_, _, _) => true;
        window.RemoveFiles([system.At("Program Files/Inkwell")]);
        window.Show();
        Until(() => Shows(window, "selected"));
        Assert.Single(system.Runner.Ran);
        window.Close();
    });

    [Fact]
    public void OnlyOneRemovalAtATime() => AppThread.Run(() =>
    {
        using var system = Demo.Create(SystemKind.Windows);
        var window = Open(system, SystemKind.Windows, false);
        int asked = 0;
        window.Answers = (title, _, _) =>
        {
            // On a fast computer the first one has begun by now, and then a message says so.
            asked += title.StartsWith("Remove ", StringComparison.Ordinal) ? 1 : 0;
            AppThread.Settle(); // a dialog runs the messages of the window too
            return true;
        };
        _ = window.StartRemovalAsync([window.Apps.Single(app => app.Name == "Inkwell")]);
        _ = window.StartRemovalAsync([window.Apps.Single(app => app.Name == "Sundial")]);
        Until(() => Shows(window, "selected"));
        Assert.Equal((1, 1), (asked, system.Runner.Ran.Count));
        window.Close();
    });

    [Theory, InlineData(true), InlineData(false)]
    public void AnUnexpectedProblemHasAPage(bool whileRemoving) => AppThread.Run(() =>
    {
        using var system = Demo.Create(SystemKind.Windows);
        var window = Open(system, SystemKind.Windows, false);
        window.Answers = (_, _, _) => true;
        if (whileRemoving)
            system.Runner.Uninstall = (_, _) => throw new AggregateException("made up");
        else
            system.Commands.Running = line => { if (line.StartsWith("schtasks", StringComparison.Ordinal)) throw new IOException("made up"); };
        _ = window.StartRemovalAsync([window.Apps.Single(app => app.Name == "Inkwell")]);
        Until(() => Shows(window, "made up"));
        Click(window, "Back to apps");
        Until(() => window.List.IsVisible);
        window.Close();
    });

    /// <summary>The main button had the color of the old mode with the text of the new one.</summary>
    [Fact]
    public void FollowsTheModeWhileItIsOpen() => AppThread.Run(() =>
    {
        using var system = Demo.Create(SystemKind.Windows);
        (string, string)[] Colors(bool dark, bool open)
        {
            var window = Open(system, SystemKind.Windows, open ? !dark : dark);
            _ = window.ShowDetailsAsync(window.Apps.Single(app => app.Name == "Inkwell"));
            Until(() => Shows(window, "Looking changes nothing."));
            if (open)
                AppThread.UseLook(SystemKind.Windows, dark);
            var main = All<Wpf.Ui.Controls.Button>(window).Single(button => button.IsVisible && button.Appearance == Wpf.Ui.Controls.ControlAppearance.Primary);
            (string, string)[] colors = [($"{main.Background}", $"{main.Foreground}")];
            window.Close();
            return colors;
        }

        foreach (bool dark in new[] { true, false, true })
            Assert.Equal(Colors(dark, open: false), Colors(dark, open: true));
    });

    [Fact]
    public void SaysWhenTheHistoryCannotBeWritten() => AppThread.Run(() =>
    {
        using var system = Demo.Create(SystemKind.Windows);
        system.Write("home/me/AppData/Local/OddUninstaller/History", "a file where the folder should be");
        var window = Open(system, SystemKind.Windows, false);
        window.Answers = (_, _, _) => true;
        _ = window.StartRemovalAsync([window.Apps.Single(app => app.Name == "Inkwell")]);
        Until(() => Shows(window, "selected"));
        Click(window, "Remove");
        Until(() => Shows(window, "The history can't be written"));
        Assert.True(Directory.Exists(system.At("home/me/AppData/Local/Inkwell")));
        window.Close();
    });

    [Fact]
    public void SeveralAppsAskForAnAdministratorOnce() => AppThread.Run(() =>
    {
        using var system = Demo.Create(SystemKind.Windows);
        system.Write("ProgramData/Sundial/a");
        var window = Open(system, SystemKind.Windows, false);
        window.Answers = (_, _, _) => true;
        _ = window.StartRemovalAsync([.. window.Apps.Where(app => app.Name is "Inkwell" or "Sundial")]);
        Until(() => Shows(window, "selected"));
        Click(window, "Remove");
        Until(() => Shows(window, "2 apps and"));
        Assert.Single(system.Elevation.Jobs);
        Assert.False(Directory.Exists(system.At("ProgramData/Sundial")) || Directory.Exists(system.At("ProgramData/Inkwell")));
        window.Close();
    });

    /// <summary>The keyboard is on Cancel, so that Enter alone removes nothing. A message has one button.</summary>
    [Theory, InlineData(true), InlineData(false)]
    public void ADangerousQuestionStartsAtCancel(bool question) => AppThread.Run(() =>
    {
        AppThread.UseLook(AppThread.Looks.First().Kind, false);
        var dialog = OddSnap.UI.ThemedConfirmDialog.Create("Remove Inkwell?", "Its own uninstaller runs first. Then you see what it left behind.", question ? "Remove" : "", question ? "Cancel" : "Close");
        dialog.ShowActivated = false;
        dialog.Loaded += (_, _) => Question.Prepare(dialog, question);
        dialog.Show();
        Until(() => dialog.IsLoaded);
        var shown = All<Wpf.Ui.Controls.Button>(dialog).Where(button => button.IsVisible).ToList();
        Assert.Equal(question ? 2 : 1, shown.Count);
        Assert.Equal([question ? "Cancel" : "Close"], shown.Where(button => button.IsDefault).Select(button => button.Content as string));
        Take(dialog, AppThread.Looks.First().Look, false, question ? "15-question" : "16-message");
        dialog.Close();
    });

    [Fact]
    public void TheNewsAreQuiet() => AppThread.Run(() =>
    {
        AppThread.UseLook(AppThread.Looks.First().Kind, false);
        var news = NewsWindow.Create("## New\n- Apps can be put back from the history, and this line is so long that it needs a second one.\n- Faster");
        Assert.False(news.ShowActivated);
        news.Show();
        Until(() => news.IsLoaded);
        Take(news, AppThread.Looks.First().Look, false, "17-news");
        news.Close();
    });

    /// <summary>The largest text in the smallest window.</summary>
    [Fact]
    public void LargeTextInASmallWindow() => AppThread.Run(() =>
    {
        var (look, kind, dark) = AppThread.Looks.First();
        using var system = Demo.Create(kind);
        if (kind == SystemKind.Windows)
            system.Runner.Uninstall = (_, _) => new UninstallOutcome(true, 0, null);
        OddSnap.UI.UiScale.Set(1.4);
        try
        {
            var window = Open(system, kind, dark, width: 700, height: 616);
            Take(window, look, dark, "18-large");
            window.Answers = (_, _, _) => true;
            _ = window.StartRemovalAsync([.. window.Apps.Where(app => app.Name is "Inkwell" or "Sundial")]);
            Until(() => Shows(window, "They are still installed") || Shows(window, "selected"));
            Take(window, look, dark, "19-large-removal");
            window.Close();
        }
        finally { OddSnap.UI.UiScale.Set(1); }
    });
}
