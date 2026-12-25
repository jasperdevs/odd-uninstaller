namespace OddUninstaller.Services;

/// <summary>
/// Lets people type "odduninstaller" in a terminal. It is there after the installation, can be turned off in the settings,
/// and is only for the person who installed the app.
/// </summary>
internal static partial class TerminalCommand
{
    private const string Name = OddUninstaller.Engine.Commands.Program;

    /// <summary>False for a copy that has no lasting place, such as one that runs from its source.</summary>
    public static partial bool IsPossible { get; }

    public static partial bool IsOn { get; }

    /// <summary>Throws an IOException or UnauthorizedAccessException when the system does not let it.</summary>
    public static partial void Set(bool on);

    /// <summary>The same without a word when it does not work: the app is just as good without it.</summary>
    public static void Try(bool on)
    {
        try
        {
            if (IsPossible && IsOn != on)
                Set(on);
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            Log.Error("terminal", ex);
        }
    }
}
