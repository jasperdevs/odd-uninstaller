using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using OddSnap;
using OddUninstaller.Engine;

namespace OddUninstaller.Tests;

/// <summary>The thread that the windows live on. They are far outside of the screen and never get the keyboard.</summary>
internal static class AppThread
{
    private static readonly Dispatcher Window;
    private static readonly string DataFolder = Directory.CreateTempSubdirectory("odduninstaller-look-").FullName;

    static AppThread()
    {
        Services.AppPaths.Override = DataFolder;
        using var ready = new ManualResetEventSlim();
        Dispatcher? dispatcher = null;
        Exception? problem = null;
        var thread = new Thread(() =>
        {
            dispatcher = Dispatcher.CurrentDispatcher;
            try
            {
            // The pictures are in the app, not in the program that runs the tests, which WPF takes it for.
            typeof(System.Windows.Application).GetField("_resourceAssembly", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!.SetValue(null, typeof(App).Assembly);
            var app = new App { OnlyHasResources = true, ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.InitializeComponent();
            }
            catch (Exception ex) { problem = ex; }
            ready.Set();
            Dispatcher.Run();
        })
        { IsBackground = true, Name = "Windows" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        ready.Wait();
        if (problem is not null)
            throw problem;
        Window = dispatcher!;
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            try { Directory.Delete(DataFolder, true); }
            catch (IOException) { }
        };
    }

    public static IEnumerable<(string Look, SystemKind Kind, bool Dark)> Looks => [("windows", SystemKind.Windows, false), ("windows", SystemKind.Windows, true)];

    public static void Run(Action test)
    {
        Exception? problem = null;
        Window.Invoke(() =>
        {
            try { test(); }
            catch (Exception ex) { problem = ex; }
        }, DispatcherPriority.Normal, CancellationToken.None, TimeSpan.FromMinutes(1));
        if (problem is not null)
            ExceptionDispatchInfo.Throw(problem);
    }

    public static void Settle()
    {
        var frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () => frame.Continue = false);
        Dispatcher.PushFrame(frame);
    }

    public static void UseLook(SystemKind kind, bool dark)
    {
        // Windows itself stays in its own mode, so the two that decide it are told directly.
        typeof(OddSnap.Presentation.Theme).GetProperty("IsDark")!.SetValue(null, dark);
        OddSnap.Presentation.Theme.ApplyTo(System.Windows.Application.Current.Resources);
        typeof(App).GetMethod("ApplyFluentControlTheme", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!.Invoke(null, null);
        Settle();
    }

    public static void Save(Window window, string name, double scale = 1.5)
    {
        Settle();
        if (Environment.GetEnvironmentVariable("ODDUNINSTALLER_TEST_PICTURES") is not { Length: > 0 } folder)
            return;
        Directory.CreateDirectory(folder);
        window.UpdateLayout();
        var root = (FrameworkElement)VisualTreeHelper.GetChild(window, 0);
        var drawing = new DrawingVisual();
        using (var canvas = drawing.RenderOpen())
        {
            var area = new Rect(0, 0, root.ActualWidth, root.ActualHeight);
            canvas.DrawRectangle(window.Background, null, area);
            canvas.DrawRectangle(new VisualBrush(root) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top }, null, area);
        }

        var picture = new RenderTargetBitmap((int)Math.Ceiling(root.ActualWidth * scale), (int)Math.Ceiling(root.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        picture.Render(drawing);
        var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(picture) } };
        using var file = File.Create(Path.Combine(folder, name + ".png"));
        encoder.Save(file);
    }
}
