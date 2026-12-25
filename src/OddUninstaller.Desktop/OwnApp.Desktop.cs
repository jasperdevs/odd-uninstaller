using System.Reflection;
using System.Windows;
using System.Windows.Threading;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using OddSnap.Platform.Mac;
using OddUninstaller.UI;

namespace OddUninstaller.Services;

/// <summary>
/// What a program with a window has on macOS and Linux: its icon in the Dock, its menu next to the apple, its own name. OddSnap
/// has none of these, because it lives in the menu bar only.
/// </summary>
internal static class OwnApp
{
    private const string Name = "OddUninstaller";

    /// <summary>On a Mac before OddSnap's part opens it, because that one would start it without the Dock.</summary>
    public static void Start()
    {
        if (!OperatingSystem.IsMacOS())
            return;
        HostApp.Platform = builder => Avalonia.AvaloniaNativePlatformExtensions.UseAvaloniaNative(builder)
            .With(new Avalonia.MacOSPlatformOptions { ShowInDock = true, DisableDefaultApplicationMenuItems = true })
            .AfterSetup(one => one.Instance!.Name = Name);
        HostApp.Start();
        if (Avalonia.Application.Current?.TryGetFeature(typeof(IActivatableLifetime)) is IActivatableLifetime life)
            life.Activated += (_, e) =>
            {
                if (e is not FileActivatedEventArgs { Files: var files })
                    return;
                string[] paths = [.. files.Where(file => file.Path.IsFile).Select(file => file.Path.LocalPath)];
                if (_window is { } window)
                    window.Dropped(paths);
                else
                {
                    Early.AddRange(paths);
                    System.Windows.Application.Current?.Windows.OfType<WelcomeWindow>().FirstOrDefault()?.NotNow();
                }
            };
    }

    /// <summary>Apps that were dropped on the icon in the Dock before there was a window.</summary>
    private static readonly List<string> Early = [];
    private static MainWindow? _window;

    /// <summary>On Linux after OddSnap's part opened it. Without this the bar of the desktop takes the window for OddSnap.</summary>
    public static void Opened()
    {
        if (!OperatingSystem.IsLinux() || HostApp.Platform is not { } before)
            return;
#pragma warning disable AVALONIA_X11_FORCE_CSD // as in OddSnap's LinuxDesktop
        HostApp.Platform = builder => before(builder).With(new Avalonia.X11PlatformOptions { WmClass = Name, ForceDrawnDecorations = true });
#pragma warning restore AVALONIA_X11_FORCE_CSD
    }

    /// <summary>The menus at the top of the screen. Without Edit, not even pasting works in the search box, which macOS draws.</summary>
    public static void AddMenus(MainWindow window, Avalonia.Controls.Window host, Avalonia.Input.InputElement keys)
    {
        if (Avalonia.Application.Current is not { } app)
            return;
        _window = window;
        if (Early.Count > 0)
            window.Dropped([.. Early]);
        Early.Clear();
        nint system = ObjC.Send(ObjC.Class("NSApplication", "AppKit"), "sharedApplication");
        var own = NativeMenu.GetMenu(app) ?? new NativeMenu();
        own.Items.Clear(); // Avalonia's has a line about Avalonia in it
        Add(own, "About OddUninstaller", null, window.OpenAbout);
        own.Items.Add(new NativeMenuItemSeparator());
        Add(own, "Settings...", new KeyGesture(Key.OemComma, KeyModifiers.Meta), window.OpenSettings);
        own.Items.Add(new NativeMenuItemSeparator());
        Add(own, "Hide OddUninstaller", new KeyGesture(Key.H, KeyModifiers.Meta), () => ObjC.Send(system, "hide:", 0));
        Add(own, "Hide others", new KeyGesture(Key.H, KeyModifiers.Meta | KeyModifiers.Alt), () => ObjC.Send(system, "hideOtherApplications:", 0));
        Add(own, "Show all", null, () => ObjC.Send(system, "unhideAllApplications:", 0));
        own.Items.Add(new NativeMenuItemSeparator());
        Add(own, "Quit OddUninstaller", new KeyGesture(Key.Q, KeyModifiers.Meta), window.Close);
        NativeMenu.SetMenu(app, own);

        var edit = new NativeMenu();
        Edit("Undo", "undo:", Key.Z);
        edit.Items.Add(new NativeMenuItemSeparator());
        Edit("Cut", "cut:", Key.X);
        Edit("Copy", "copy:", Key.C);
        Edit("Paste", "paste:", Key.V);
        Edit("Select all", "selectAll:", Key.A);
        edit.Items.Add(new NativeMenuItemSeparator());
        Add(edit, "Find an app", new KeyGesture(Key.F, KeyModifiers.Meta), () => Press(Key.F));
        Add(edit, "Refresh the list", new KeyGesture(Key.R, KeyModifiers.Meta), () => Press(Key.R));

        var windows = new NativeMenu();
        Add(windows, "Minimize", new KeyGesture(Key.M, KeyModifiers.Meta), () => host.WindowState = Avalonia.Controls.WindowState.Minimized);
        Add(windows, "Close", new KeyGesture(Key.W, KeyModifiers.Meta), window.Close);
        NativeMenu.SetMenu(host, new NativeMenu { new NativeMenuItem(Parts.T("Edit")) { Menu = edit }, new NativeMenuItem(Parts.T("Window")) { Menu = windows } });
        AskBeforeQuitting(window);

        // What macOS itself draws answers first. Everything else in the window hears the key, which the menu took from it.
        void Edit(string text, string command, Key key) => Add(edit, text, new KeyGesture(key, KeyModifiers.Meta), () =>
        {
            if (!ObjC.Is(system, "sendAction:to:from:", ObjC.Selector(command), 0, 0))
                Press(key);
        });

        void Press(Key key)
        {
            keys.RaiseEvent(new Avalonia.Input.KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, KeyModifiers = KeyModifiers.Meta, Source = keys });
            keys.RaiseEvent(new Avalonia.Input.KeyEventArgs { RoutedEvent = InputElement.KeyUpEvent, Key = key, Source = keys });
        }
    }

    /// <summary>Before the window of the app is there, only what every program has.</summary>
    public static void AddMenus(WelcomeWindow window)
    {
        if (Avalonia.Application.Current is not { } app)
            return;
        nint system = ObjC.Send(ObjC.Class("NSApplication", "AppKit"), "sharedApplication");
        var own = NativeMenu.GetMenu(app) ?? new NativeMenu();
        own.Items.Clear();
        Add(own, "Hide OddUninstaller", new KeyGesture(Key.H, KeyModifiers.Meta), () => ObjC.Send(system, "hide:", 0));
        own.Items.Add(new NativeMenuItemSeparator());
        Add(own, "Quit OddUninstaller", new KeyGesture(Key.Q, KeyModifiers.Meta), () => Environment.Exit(0));
        NativeMenu.SetMenu(app, own);
        if (Early.Count > 0)
            window.NotNow();
    }

    private static void Add(NativeMenu menu, string text, KeyGesture? keys, Action does)
    {
        var item = new NativeMenuItem(Parts.T(text)) { Gesture = keys };
        item.Click += (_, _) => does();
        menu.Items.Add(item);
    }

    /// <summary>Quit in the Dock, or when the Mac shuts down. Avalonia only tells its own kind of app about it, which this is not.</summary>
    private static void AskBeforeQuitting(MainWindow window)
    {
        try
        {
            var kind = typeof(Avalonia.Application).Assembly.GetTypes().First(type => type.Name == "IPlatformLifetimeEventsImpl");
            var locator = AppDomain.CurrentDomain.GetAssemblies().Select(one => one.GetType("Avalonia.AvaloniaLocator")).First(type => type is not null)!;
            object current = locator.GetProperty("Current", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!.GetValue(null)!;
            object? events = current.GetType().GetMethod("GetService", [typeof(Type)])!.Invoke(current, [kind]);
            kind.GetEvent("ShutdownRequested")!.AddEventHandler(events, new EventHandler<ShutdownRequestedEventArgs>((_, e) =>
            {
                if (!window.IsBusy)
                    return;
                e.Cancel = true;
                Dispatcher.CurrentDispatcher.BeginInvoke(window.Close);
            }));
        }
        catch (Exception ex) when (ex is InvalidOperationException or NullReferenceException or TargetInvocationException or ArgumentException)
        {
            Log.Error("mac.quit", ex);
        }
    }

    /// <summary>The search box in the menu that macOS draws.</summary>
    public static bool FocusSearch(nint window) => ObjC.Pool(() => Find(ObjC.Send(window, "contentView")) is not 0 and var box && ObjC.Is(window, "makeFirstResponder:", box));

    private static nint Find(nint view)
    {
        foreach (nint part in ObjC.Items(ObjC.Send(view, "subviews")))
        {
            if (ObjC.Is(part, "isKindOfClass:", ObjC.Class("NSSearchField")))
                return part;
            if (Find(part) is not 0 and var found)
                return found;
        }

        return 0;
    }
}
