using System.IO;
using System.Windows;
using OddSnap.Toolkit;

namespace OddSnap;

public partial class App
{
    /// <summary>The resources of the app take some of theirs from the look of the system, so that comes first.</summary>
    static partial void PrepareSystem()
    {
        // On a new account the folder for settings may not be there yet, and then .NET gives no path for it at all.
        Directory.CreateDirectory(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.DoNotVerify));
        try
        {
            OddUninstaller.Services.OwnApp.Start();
            Desktop.Current = Platform.Systems.Open();
            OddUninstaller.Services.OwnApp.Opened();
        }
        catch (InvalidOperationException ex)
        {
            // Without a screen there is only the terminal to say it in.
            Console.Error.WriteLine(ex.Message);
            Environment.Exit(1);
        }

        Theme.OnSystemThemeChanged();
        ApplyFluentControlTheme();
    }

    /// <summary>
    /// Nothing runs here when the app is installed: it is only a file. So the command comes with the first window. Later it
    /// is only made again when the app was moved, and not when somebody turned it off.
    /// </summary>
    static partial void OnFirstWindow(bool isNew)
    {
        if (isNew && !OddUninstaller.Services.TerminalCommand.ChangesProfile || OddUninstaller.Services.TerminalCommand.IsSomewhereElse)
            OddUninstaller.Services.TerminalCommand.Try(on: true);
    }

    /// <summary>The controls look like those of the system, in its light or dark mode and its accent.</summary>
    internal static void ApplyFluentControlTheme()
    {
        SystemLook.Apply(Theme.IsDark, Theme.AccentFill);
        if (Current is null)
            return;
        Current.Resources[Look.OutlineKey] = Look.Outline;
        Theme.ApplyTo(Current.Resources);
    }
}
