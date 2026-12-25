using System.Reflection;
using OddSnap.Toolkit;
using OddUninstaller.Engine;
using Xunit;

namespace OddUninstaller.Tests;

/// <summary>On a real Mac the system draws the menu and the title of the page, from what the window tells it.</summary>
public sealed class SystemMenuTests
{
    [Fact]
    public void TheTitleGoesAlongWithARemoval() => AppThread.Run(() =>
    {
        AppThread.UseLook(SystemKind.Mac, dark: true);
        var before = OddSnap.Toolkit.Desktop.Current;
        var proxy = DispatchProxy.Create<IDesktop, WithMenu>();
        ((WithMenu)(object)proxy).Real = before;
        OddSnap.Toolkit.Desktop.Current = proxy;
        try
        {
            using var system = Demo.Create(SystemKind.Mac);
            var window = DemoWindow.Make(system);
            window.Show();
            try
            {
                WindowTests.Until(() => window.Apps.Count > 0 && window.SystemMenu?.Title == "Apps");
                window.Answers = (_, _, _) => true;
                _ = window.StartRemovalAsync([window.Apps.Single(app => app.Name == "Inkwell")]);
                WindowTests.Until(() => window.SystemMenu?.Title == "Inkwell"); // its leftovers
                WindowTests.Click(window, "Remove");
                WindowTests.Until(() => window.SystemMenu?.Title == "Apps");
            }
            finally { window.Close(); }
        }
        finally { OddSnap.Toolkit.Desktop.Current = before; }
    });
}

/// <summary>The desktop of the tests, with a menu like that of a Mac.</summary>
public class WithMenu : DispatchProxy
{
    internal IDesktop Real { get; set; } = null!;

    protected override object? Invoke(MethodInfo? method, object?[]? arguments) =>
        method!.Name == "get_" + nameof(IDesktop.MenuWidth) ? 232.0 : method.Invoke(Real, arguments);
}
