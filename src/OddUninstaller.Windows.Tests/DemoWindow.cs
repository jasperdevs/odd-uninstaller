using System.Windows;
using System.Windows.Media;
using OddUninstaller.Services;
using OddUninstaller.UI;

namespace OddUninstaller.Tests;

/// <summary>The window of the app, with the made-up apps of Demo in it.</summary>
internal static class DemoWindow
{
    public static MainWindow Make(StandIn system, Settings? settings = null, double width = 940, double height = 680, IReadOnlyList<string>? dropped = null)
    {
        settings ??= new Settings { CheckForUpdates = false, ShowNewsAfterUpdate = false };
        var window = new MainWindow(system.Engine, settings, dropped ?? [], new AppIcons(System.Windows.Threading.Dispatcher.CurrentDispatcher) { Instead = app => Demo.Apps.FirstOrDefault(one => one.Name == app.Name) is { } known ? Icon(known) : null })
        {
            Width = width, Height = height, ShowActivated = false, ShowInTaskbar = false, ShownPath = path => path == AppPaths.Data ? Demo.Data(system.Paths.Kind) : Demo.Shown(system, path),
        };
        window.List.Now = Demo.Now;
        return window;
    }

    /// <summary>A made-up icon: a tile with one simple shape on it.</summary>
    private static DrawingImage Icon(Demo.App app)
    {
        var color = Color.FromRgb((byte)(app.Color >> 16), (byte)(app.Color >> 8), (byte)app.Color);
        int which = Demo.Apps.ToList().IndexOf(app);
        var white = new SolidColorBrush(Colors.White);
        var tile = new GeometryDrawing(new SolidColorBrush(color), null, new RectangleGeometry(new Rect(0, 0, 32, 32), 7, 7));
        Geometry shape = (which % 5) switch
        {
            0 => new RectangleGeometry(new Rect(9, 7, 14, 18), 2, 2),
            1 => Geometry.Parse("M7 21 L16 8 L25 21 Z"),
            2 => new EllipseGeometry(new Point(16, 16), 8, 8),
            3 => Geometry.Parse("M8 20 L8 12 L16 16 L24 12 L24 20 L16 24 Z"),
            _ => Geometry.Parse("M16 7 L25 16 L16 25 L7 16 Z"),
        };
        return new DrawingImage(new DrawingGroup { Children = { tile, new GeometryDrawing(white, null, shape) } });
    }
}
