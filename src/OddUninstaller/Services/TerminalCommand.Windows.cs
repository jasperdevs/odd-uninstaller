using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace OddUninstaller.Services;

/// <summary>On Windows its folder is added to the person's own PATH, not to that of the whole PC.</summary>
internal static partial class TerminalCommand
{
    private const string Name = "Path";

    /// <summary>
    /// The same folder after every update. It is one of its own, because Windows takes odduninstaller.exe and
    /// OddUninstaller.exe for the same file. Tests put another one here, and another key.
    /// </summary>
    internal static string Folder { get; set; } = Path.Combine(AppContext.BaseDirectory, "command");
    internal static string Key { get; set; } = "Environment";

    public static partial bool IsPossible => File.Exists(Path.Combine(Folder, "odduninstaller.exe"));

    public static partial bool IsOn => Read().Split(';').Any(IsOurs);

    public static partial void Set(bool on)
    {
        string before = Read();
        var parts = before.Split(';', StringSplitOptions.RemoveEmptyEntries).Where(part => !IsOurs(part)).ToList();
        if (on)
            parts.Add(Folder);
        string after = string.Join(';', parts);
        if (after == before)
            return;
        using var key = Registry.CurrentUser.CreateSubKey(Key);
        // Written as it was: "%USERPROFILE%" in the entries of others has to stay that.
        key.SetValue(Name, after, key.GetValue(Name) is null ? RegistryValueKind.ExpandString : key.GetValueKind(Name));
        // Explorer reads it again, so that the next terminal has it.
        if (Key == "Environment")
            SendMessageTimeout(0xFFFF, 0x001A, 0, "Environment", 2, 2000, out _);
    }

    private static bool IsOurs(string entry) => string.Equals(Path.TrimEndingDirectorySeparator(entry.Trim().Trim('"')), Folder, StringComparison.OrdinalIgnoreCase);

    private static string Read()
    {
        using var key = Registry.CurrentUser.OpenSubKey(Key);
        return key?.GetValue(Name, "", RegistryValueOptions.DoNotExpandEnvironmentNames) as string ?? "";
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "SendMessageTimeoutW")]
    private static extern nint SendMessageTimeout(nint window, uint message, nint wParam, string lParam, uint flags, uint milliseconds, out nint result);
}
