using System.IO;
using Microsoft.Win32;
using Odd.Commands;

namespace OddUninstaller.Services;

/// <summary>
/// On Windows its folder is added to the person's own path, not to that of the whole PC. It is a folder of its own, because
/// Windows takes odduninstaller.exe and OddUninstaller.exe for the same file. It stays the same after an update.
/// </summary>
internal static partial class TerminalCommand
{
    private static readonly string Program = Path.Combine(AppContext.BaseDirectory, "command", Name + ".exe");

    /// <summary>A copy that only runs from its source has no such program.</summary>
    private static partial bool HasPlace => File.Exists(Program);

    private static partial bool IsThere
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey("Environment");
            string path = key?.GetValue("Path", "", RegistryValueOptions.DoNotExpandEnvironmentNames) as string ?? "";
            return path.Split(';').Any(folder => Path.TrimEndingDirectorySeparator(folder.Trim('"')).Equals(Path.GetDirectoryName(Program), StringComparison.OrdinalIgnoreCase));
        }
    }

    private static partial void Change(bool on)
    {
        if (on)
            OnPath.Add(Name, Program);
        else
            OnPath.Remove(Name, Program);
    }
}
