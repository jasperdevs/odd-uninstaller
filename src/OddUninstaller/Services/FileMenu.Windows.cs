using Microsoft.Win32;

namespace OddUninstaller.Services;

/// <summary>
/// "Remove with OddUninstaller" where Windows shows what can be done with a program or a shortcut. Only for the person who
/// turned it on, and gone when the app is removed.
/// </summary>
internal static class FileMenu
{
    private const string Key = @"Software\Classes\{0}\shell\OddUninstaller";
    private static readonly string[] Kinds = ["lnkfile", "exefile"];

    /// <summary>For tests: a key of their own, so that the real menu stays as it is.</summary>
    internal static string Root { get; set; } = "";

    private static string PathOf(string kind) => Root + string.Format(System.Globalization.CultureInfo.InvariantCulture, Key, kind);

    private static string Command => $"\"{Environment.ProcessPath}\" \"%1\"";

    public static bool IsOn
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(PathOf(Kinds[0]) + @"\command");
            return key?.GetValue("") as string == Command;
        }
    }

    public static void Set(bool on)
    {
        foreach (var kind in Kinds)
        {
            if (!on)
            {
                Registry.CurrentUser.DeleteSubKeyTree(PathOf(kind), throwOnMissingSubKey: false);
                continue;
            }

            using var key = Registry.CurrentUser.CreateSubKey(PathOf(kind));
            key.SetValue("", OddSnap.Services.LocalizationService.Translate("Remove with OddUninstaller"));
            key.SetValue("Icon", $"\"{Environment.ProcessPath}\"");
            using var command = key.CreateSubKey("command");
            command.SetValue("", Command);
        }
    }

    /// <summary>When the app itself is removed. Nothing may stop that.</summary>
    public static void Leave()
    {
        try { Set(false); }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or System.Security.SecurityException) { Log.Error("menu", ex); }
    }
}
