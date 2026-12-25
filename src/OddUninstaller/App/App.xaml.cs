using System.Windows;
using OddSnap.Services;
using OddSnap.UI;
using OddUninstaller.Engine;
using OddUninstaller.Engine.Windows;
using OddUninstaller.Services;

namespace OddSnap;

/// <summary>
/// The app. It has OddSnap's name here because it is the class behind OddSnap's App.xaml, which holds the styles, title
/// bars and fonts that every window of the family uses. Everything of OddUninstaller itself is in OddUninstaller.*.
/// </summary>
public partial class App : Application
{
    [STAThread]
    public static int Main(string[] args)
    {
        // Setup starts the app for a moment while it installs, updates or removes it. Velopack answers and ends it.
        // An update is only put in place when somebody asks for it, and never in the middle of a removal or a script.
        var setup = Velopack.VelopackApp.Build().SetAutoApplyOnStartup(false);
        OnSetup(setup);
        setup.Run();
        if (args is [WindowsElevation.Switch, var pipe, var hash])
            return WindowsElevation.ServeAsync(pipe, hash, Computer.Real()).GetAwaiter().GetResult();
        if (CommandPrompt.IsCommand(args))
        {
            UseTerminal();
            return CommandPrompt.Run(args, CreateEngine);
        }

        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Error("app", e.ExceptionObject as Exception ?? new InvalidOperationException("Unknown"));
        TaskScheduler.UnobservedTaskException += (_, e) => Log.Error("app.task", e.Exception);
        var settings = Settings.Load();
        UiScale.Set(settings.UiScale);
        Motion.Disabled = settings.DisableAnimations;
        PrepareSystem(); // the language of the system comes from the desktop, too
        LocalizationService.ApplyCurrentCulture(settings.Language);
        var app = new App { _settings = settings, _dropped = args };
        app.InitializeComponent();
        return app.Run();
    }

    private Settings _settings = null!;
    private string[] _dropped = [];

    static partial void PrepareSystem();

    static partial void OnFirstWindow(bool isNew);

    /// <summary>What else happens when it is installed or removed.</summary>
    static partial void OnSetup(Velopack.VelopackApp setup);

    /// <summary>The app has no terminal of its own on Windows, and uses that of the program that started it.</summary>
    static partial void UseTerminal();

    internal static UninstallEngine CreateEngine()
    {
        IStoreApps? store = null;
        FindStore(ref store);
        return new UninstallEngine(Computer.Real(), store);
    }

    static partial void FindStore(ref IStoreApps? store);

    /// <summary>For tests, which make the windows by themselves.</summary>
    internal bool OnlyHasResources { get; init; }

    /// <summary>
    /// The look of the system. Buttons that are there already take their color while it changes, when the accent is still that of
    /// the old mode. So it is applied to them once more.
    /// </summary>
    internal static void ApplyLook()
    {
        ApplyFluentControlTheme();
#if WINDOWS
        if (Current is { Windows.Count: > 0 })
            ApplyFluentControlTheme();
#endif
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (OnlyHasResources)
            return;
        ShutdownMode = ShutdownMode.OnLastWindowClose;
        DispatcherUnhandledException += (_, problem) =>
        {
            Log.Error("app.window", problem.Exception);
            problem.Handled = true;
        };
        OddSnap.Helpers.UiChrome.UseQuickToolTips();
        WheelScrolling.Register();
        Theme.Refresh();
        ApplyLook();
        Theme.Changed += ApplyLook;
        LocalizationService.PublishUiFontResources();
        OnFirstWindow(_settings.IsNew);
        var main = new OddUninstaller.UI.MainWindow(CreateEngine(), _settings, _dropped);
        if (_settings.Welcomed || _dropped.Length > 0)
        {
            main.Show();
            return;
        }

        // Between the two there is no window for a moment.
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var welcome = new OddUninstaller.UI.WelcomeWindow(main, _settings);
        welcome.Closed += (_, _) =>
        {
            ShutdownMode = ShutdownMode.OnLastWindowClose;
            main.Show();
        };
        welcome.Show();
    }
}
