using System.Runtime.ExceptionServices;
using System.Windows;
using Avalonia.Headless;
using Avalonia.Threading;
using OddSnap;
using OddSnap.Desktop.Tests;
using OddSnap.Services;
using OddSnap.Toolkit;
using OddUninstaller.Engine;
using SkiaSharp;

namespace OddUninstaller.Tests;

/// <summary>The one thread that all windows live on. They are only in memory. After OddSnap's AppThread.</summary>
internal static class AppThread
{
    private static readonly System.Collections.Concurrent.BlockingCollection<Action> Work = [];
    private static readonly QuietDesktop Quiet = new();
    private static readonly string DataFolder = Directory.CreateTempSubdirectory("odduninstaller-look-").FullName;

    static AppThread()
    {
        // Never the settings and the log of the person whose computer this is.
        Services.AppPaths.Override = DataFolder;
        new Thread(() =>
        {
            HostApp.Platform = builder => builder.UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
            OddSnap.Toolkit.Desktop.Current = Quiet;
            HostApp.PopupsStayInside = true;
            HostApp.Start();
            foreach (var work in Work.GetConsumingEnumerable())
                work();
        })
        { IsBackground = true, Name = "Windows" }.Start();
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            try { Directory.Delete(DataFolder, true); }
            catch (IOException) { }
        };
    }

    /// <summary>The looks this version has, with the system each belongs to.</summary>
    public static IEnumerable<(string Look, SystemKind Kind, bool Dark)> Looks =>
        from system in new[] { ("mac", SystemKind.Mac), ("linux", SystemKind.Linux) }
        from dark in new[] { false, true }
        select (system.Item1, system.Item2, dark);

    public static void Run(Action test)
    {
        Exception? problem = null;
        using var done = new ManualResetEventSlim();
        Work.Add(() =>
        {
            try { test(); }
            catch (Exception ex) { problem = ex; }
            done.Set();
        });
        if (!done.Wait(TimeSpan.FromMinutes(3)))
            throw new TimeoutException("The window did not finish.");
        if (problem is not null)
            ExceptionDispatchInfo.Throw(problem);
    }

    public static void Settle()
    {
        for (int i = 0; i < 6; i++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
    }

    public static void UseLook(SystemKind kind, bool dark)
    {
        bool mac = kind == SystemKind.Mac;
        bool isNew = System.Windows.Application.Current is null || SystemLook.IsMac != mac;
        SystemLook.IsMac = OddSnap.Helpers.HotkeyFormatter.IsMacStyle = mac;
        LocalizationService.ForgetLanguages();
        Quiet.IsDark = dark;
        Quiet.Accent = mac ? System.Drawing.Color.FromArgb(0, 122, 255) : System.Drawing.Color.FromArgb(0x35, 0x84, 0xE4);
        if (isNew)
        {
            var app = new App { OnlyHasResources = true };
            OddSnap.Presentation.Theme.OnSystemThemeChanged();
            App.ApplyFluentControlTheme();
            app.InitializeComponent();
        }

        OddSnap.Presentation.Theme.OnSystemThemeChanged();
        App.ApplyFluentControlTheme();
        Settle();
    }

    /// <summary>What a window looks like now, in this many pixels per unit.</summary>
    public static void Save(Window window, string name, double scale = 1.5)
    {
        Settle();
        if (Environment.GetEnvironmentVariable("ODDUNINSTALLER_TEST_PICTURES") is not { Length: > 0 } folder)
            return;
        Directory.CreateDirectory(folder);
        var surface = window.Surface!;
        var size = surface.Root.RenderSize;
        using var picture = new SKBitmap((int)Math.Ceiling(size.Width * scale), (int)Math.Ceiling(size.Height * scale), SKColorType.Bgra8888, SKAlphaType.Premul);
        using (var canvas = new SKCanvas(picture))
        {
            canvas.Clear(SKColors.Transparent);
            canvas.Scale((float)(scale / surface.Scale));
            surface.Draw(canvas);
        }

        using var file = File.Create(Path.Combine(folder, name + ".png"));
        picture.Encode(file, SKEncodedImageFormat.Png, 100);
    }
}
