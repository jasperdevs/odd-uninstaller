using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using OddSnap;
using OddSnap.Presentation;
using OddSnap.Services;
using OddSnap.UI;
using OddUninstaller.Engine;
using OddUninstaller.Tests;
using OddUninstaller.UI;

// The app on a real Mac or Linux: the system draws the sidebar, the buttons and the letters. What it shows and removes is
// made up, and lies in a temporary folder.
if (OperatingSystem.IsWindows() || Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true" || args.Length == 0)
{
    Console.Error.WriteLine("This takes pictures of the screen on GitHub Actions: OddUninstaller.Photos <folder>, or cli <command>...");
    return 2;
}

bool mac = OperatingSystem.IsMacOS();
OddUninstaller.Services.AppPaths.Override = Directory.CreateTempSubdirectory("odduninstaller-photos-").FullName;
if (args[0] == "cli")
{
    using var pretended = Demo.Create(mac ? SystemKind.Mac : SystemKind.Linux);
    Console.SetOut(new AsOnARealComputer(pretended, Console.Out));
    return OddUninstaller.Services.CommandPrompt.Run(args, () => pretended.Engine);
}

string folder = args[0];
Directory.CreateDirectory(folder);
Motion.Disabled = true;
OddSnap.Toolkit.Desktop.Current = OddSnap.Platform.Systems.Open();
Theme.OnSystemThemeChanged();
App.ApplyFluentControlTheme();
LocalizationService.ApplyCurrentCulture("en");
var app = new App { OnlyHasResources = true };
app.InitializeComponent();
Theme.Refresh();
App.ApplyFluentControlTheme();
LocalizationService.PublishUiFontResources();
int code = 1;
var places = new Dictionary<string, double[]>();
app.Startup += async (_, _) =>
{
    try
    {
        await TakeAll();
        code = 0;
    }
    catch (Exception ex) { Console.Error.WriteLine(ex); }
    Environment.Exit(code); // the system may still hold a window
};
return app.Run();

async Task TakeAll()
{
    using var system = Demo.Create(mac ? SystemKind.Mac : SystemKind.Linux);
    // For the picture of all three systems, where each window has its own shape.
    var window = DemoWindow.Make(system, width: mac ? 960 : 857);
    window.ShowActivated = window.ShowInTaskbar = true;
    window.Show();
    window.Activate();
    await Until(() => window.Apps.Count > 0 && window.Apps.All(one => one.SizeBytes is not null));
    await Take(window, "three");
    window.Close();

    window = DemoWindow.Make(system);
    window.ShowActivated = window.ShowInTaskbar = true;
    window.Show();
    window.Activate();
    await Until(() => window.Apps.Count > 0 && window.Apps.All(one => one.SizeBytes is not null));
    await Take(window, "apps");
    foreach (string name in (string[])["Remove Inkwell", "Remove Fieldbook", "Cadence Player", "Fieldbook"])
        Place(window, name, Named<Control>(window, name));
    Place(window, "Sort by", window.SortCombo);
    Place(window, "More Inkwell", Named<Control>(window, "More Inkwell"));
    var list = All<ScrollViewer>(window.List).First();
    for (int i = 1; i <= 8; i++)
    {
        list.ScrollToVerticalOffset(list.ScrollableHeight * i / 8);
        await Take(window, $"apps-{i}", 300);
    }

    list.ScrollToTop();
    window.SortCombo.SelectedIndex = 1;
    await Take(window, "sorted");
    window.SortCombo.SelectedIndex = 0;
    window.SearchBox.Text = "i";
    await Take(window, "search-1");
    window.SearchBox.Text = "in";
    await Take(window, "search");
    window.SearchBox.Text = "";
    window.List.Tick(window.Apps[2].Id, true);
    await Take(window, "selected-1");
    window.List.Tick(window.Apps[4].Id, true);
    await Take(window, "selected");
    foreach (int i in (int[])[2, 4])
        window.List.Tick(window.Apps[i].Id, false);
    _ = window.ShowDetailsAsync(window.Apps.Single(one => one.Name == "Inkwell"));
    await Until(() => Shows(window, "Looking changes nothing."));
    await Take(window, "details");
    window.LeftoversTab.IsChecked = true;
    await Take(window, "leftovers-page");
    Place(window, "Look", Button(window, "Look"));
    _ = window.LookForGoneAsync(null);
    await Until(() => Shows(window, "selected"));
    await Take(window, "gone");
    window.SettingsTab.IsChecked = true;
    await Take(window, "settings");
    var first = All<Wpf.Ui.Controls.ToggleSwitch>(window).First(one => one.IsVisible);
    Place(window, "Quiet uninstallers", first);
    first.IsChecked = true;
    await Take(window, "settings-on");
    window.AppsTab.IsChecked = true;

    window.Answers = (_, _, _) => true;
    _ = window.StartRemovalAsync([window.Apps.Single(one => one.Name == "Inkwell")]);
    await Until(() => Shows(window, "selected"));
    await Take(window, "leftovers");
    var unsure = All<CheckBox>(window.RemovalPage).First(one => one.IsChecked == false);
    foreach (var scroll in All<ScrollViewer>(window.RemovalPage))
        scroll.ScrollToEnd();
    await Take(window, "unsure");
    Place(window, "Unsure", unsure);
    Place(window, "Remove", Button(window, "Remove"));
    unsure.IsChecked = true;
    await Take(window, "unsure-on");
    unsure.IsChecked = false;
    Click(window, "Remove");
    string back = mac ? "Put it back" : "Put leftovers back"; // an app on a Mac is only its files
    await Until(() => All<Wpf.Ui.Controls.Button>(window).Any(one => one.IsVisible && one.Content as string == back)); // a Mac shows the title by itself
    await Take(window, "done");
    Place(window, "Put it back", Button(window, back));
    window.HistoryTab.IsChecked = true;
    await Take(window, "history");
    Place(window, "Put back", Button(window, "Put back"));
    window.AppsTab.IsChecked = true;
    Click(window, back);
    await Until(() => system.Engine.History.Load().Single().Items.Any(item => item.Restored));
    await Take(window, "restored");
    File.WriteAllText(Path.Combine(folder, "places.json"), System.Text.Json.JsonSerializer.Serialize(places));
}

/// <summary>The middle of something, as a part of the width and the height of the window. The film moves its pointer there.</summary>
void Place(Window window, string name, FrameworkElement what)
{
    var at = what.TranslatePoint(new Point(what.ActualWidth / 2, what.ActualHeight / 2), window);
    places[name] = [at.X / window.ActualWidth, at.Y / window.ActualHeight];
}

async Task Take(Window window, string name, int wait = 1500)
{
    await Task.Delay(wait);
    nint handle = new WindowInteropHelper(window).Handle;
    string file = Path.Combine(folder, name + ".png");
    using var camera = mac ? Process.Start("/usr/sbin/screencapture", ["-x", "-o", "-l", Send(handle, Selector("windowNumber")).ToString(), file]) : Process.Start("import", ["-window", handle.ToString(), file]);
    await camera.WaitForExitAsync();
    Console.WriteLine($"{name} {camera.ExitCode}");
}

static async Task Until(Func<bool> so)
{
    for (var time = Stopwatch.StartNew(); !so(); await Task.Delay(50))
        if (time.Elapsed > TimeSpan.FromSeconds(30))
            throw new TimeoutException("It did not happen in time.");
}

static IEnumerable<T> All<T>(DependencyObject root) where T : DependencyObject
{
    if (root is T found)
        yield return found;
    for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        foreach (var inner in All<T>(VisualTreeHelper.GetChild(root, i)))
            yield return inner;
}

static bool Shows(Window window, string text) => All<TextBlock>(window).Any(one => one.IsVisible && one.Text.Contains(text, StringComparison.Ordinal));

static T Named<T>(DependencyObject root, string name) where T : FrameworkElement => All<T>(root).First(one => one.IsVisible && System.Windows.Automation.AutomationProperties.GetName(one) == name);

static Wpf.Ui.Controls.Button Button(Window window, string text) => All<Wpf.Ui.Controls.Button>(window).First(one => one.IsVisible && one.Content as string == text);

static void Click(Window window, string text) => Button(window, text).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

[DllImport("/usr/lib/libobjc.dylib", EntryPoint = "sel_registerName")]
static extern nint Selector(string name);

[DllImport("/usr/lib/libobjc.dylib", EntryPoint = "objc_msgSend")]
static extern nint Send(nint target, nint selector);

/// <summary>Puts the paths of the made-up computer where they would be on a real one.</summary>
internal sealed class AsOnARealComputer(StandIn system, TextWriter real) : TextWriter
{
    public override System.Text.Encoding Encoding => real.Encoding;
    public override void Write(char value) => real.Write(value);
    public override void Write(string? value) => real.Write(value?.Replace(system.At("home/me"), "~", StringComparison.Ordinal).Replace(system.Folder, "", StringComparison.Ordinal));
    public override void WriteLine(string? value) => Write(value + "\n");
    public override void Flush() => real.Flush();
}
