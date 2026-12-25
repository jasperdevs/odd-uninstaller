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

// The window of the app on a real Mac: macOS draws the sidebar, the buttons and the letters. What it shows and removes is
// made up, and lies in a temporary folder.
if (!OperatingSystem.IsMacOS() || Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true" || args is not [var folder])
{
    Console.Error.WriteLine("This takes pictures of the screen of a Mac on GitHub Actions: OddUninstaller.Photos <folder>");
    return 2;
}

OddUninstaller.Services.AppPaths.Override = Directory.CreateTempSubdirectory("odduninstaller-photos-").FullName;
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
    using var system = Demo.Create(SystemKind.Mac);
    var window = DemoWindow.Make(system);
    window.ShowActivated = window.ShowInTaskbar = true;
    window.Show();
    window.Activate();
    await Until(() => window.Apps.Count > 0 && window.Apps.All(one => one.SizeBytes is not null));
    await Take(window, "apps");
    window.SearchBox.Text = "in";
    await Take(window, "search");
    window.SearchBox.Text = "";
    await Until(() => window.List.IsLoaded);
    foreach (int i in (int[])[2, 4])
        window.List.Tick(window.Apps[i].Id, true);
    await Take(window, "selected");
    foreach (int i in (int[])[2, 4])
        window.List.Tick(window.Apps[i].Id, false);
    window.SettingsTab.IsChecked = true;
    await Take(window, "settings");
    window.AppsTab.IsChecked = true;

    window.Answers = (_, _, _) => true;
    _ = window.StartRemovalAsync([window.Apps.Single(one => one.Name == "Inkwell")]);
    await Until(() => Shows(window, "selected"));
    await Take(window, "leftovers");
    foreach (var scroll in All<ScrollViewer>(window.RemovalPage))
        scroll.ScrollToEnd();
    await Take(window, "unsure");
    Click(window, "Remove");
    await Until(() => Shows(window, "Done"));
    await Take(window, "done");
    Click(window, "Put it back");
    await Until(() => system.Engine.History.Load().Single().Items.Any(item => item.Restored) && !Shows(window, "Putting it back"));
    await Take(window, "history");
}

async Task Take(Window window, string name)
{
    await Task.Delay(1500);
    nint number = Send(new WindowInteropHelper(window).Handle, Selector("windowNumber"));
    using var camera = Process.Start("/usr/sbin/screencapture", ["-x", "-o", "-l", number.ToString(), Path.Combine(folder, name + ".png")]);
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

static void Click(Window window, string text) => All<Wpf.Ui.Controls.Button>(window).First(one => one.IsVisible && one.Content as string == text)
    .RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

[DllImport("/usr/lib/libobjc.dylib", EntryPoint = "sel_registerName")]
static extern nint Selector(string name);

[DllImport("/usr/lib/libobjc.dylib", EntryPoint = "objc_msgSend")]
static extern nint Send(nint target, nint selector);
