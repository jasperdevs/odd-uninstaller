namespace OddUninstaller.Services;

/// <summary>
/// Lets people type "odduninstaller" in a terminal. It is there after the installation, can be turned off in the settings,
/// and is only for the person who installed the app.
/// </summary>
internal static partial class TerminalCommand
{
    private const string Name = OddUninstaller.Engine.Commands.Program;

    /// <summary>For the pictures of the tests: it looks as if it was there, and nothing is changed.</summary>
    internal static bool Pretend { get; set; }

    /// <summary>False for a copy that has no lasting place, such as one that runs from its source.</summary>
    public static bool IsPossible => Pretend || HasPlace;

    public static bool IsOn => Pretend || IsThere;

    /// <summary>Throws an IOException or UnauthorizedAccessException when the system does not let it.</summary>
    public static void Set(bool on)
    {
        if (!Pretend)
            Change(on);
    }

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

    private static partial bool HasPlace { get; }
    private static partial bool IsThere { get; }
    private static partial void Change(bool on);
}
