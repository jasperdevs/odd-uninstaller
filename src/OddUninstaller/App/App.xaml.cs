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
        Velopack.VelopackApp.Build().Run();
        if (args is [WindowsElevation.Switch, var pipe, var hash])
            return WindowsElevation.ServeAsync(pipe, hash, Computer.Real()).GetAwaiter().GetResult();
        if (args is ["update"])
        {
            UseTerminal();
            return Updates.RunAsync(Console.Out).GetAwaiter().GetResult();
        }

        if (CommandLine.IsCommand(args))
        {
            UseTerminal();
            return CommandLine.RunAsync(args, CreateEngine(), Console.Out, Console.In).GetAwaiter().GetResult();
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
        ApplyFluentControlTheme();
        Theme.Changed += ApplyFluentControlTheme;
        LocalizationService.PublishUiFontResources();
        new OddUninstaller.UI.MainWindow(CreateEngine(), _settings, _dropped).Show();
    }
}
