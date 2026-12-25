using System.Text;
using System.Text.RegularExpressions;

namespace OddUninstaller.Engine.Windows;

public enum InstallerType { Unknown, Msi, InnoSetup, Nsis, Squirrel, Velopack }

/// <summary>What is written in the registry to remove a program, as a program and its arguments.</summary>
public sealed partial record UninstallCommand(string Program, string Arguments, InstallerType Type)
{
    [GeneratedRegex(@"\{[0-9A-F]{8}(-[0-9A-F]{4}){3}-[0-9A-F]{12}\}", RegexOptions.IgnoreCase)]
    private static partial Regex ProductCode();

    public static string? FindProductCode(string? text) => text is not null && ProductCode().Match(text) is { Success: true } match ? match.Value.ToUpperInvariant() : null;

    /// <summary>
    /// Splits the program from its arguments. Many are written without quotes though there are spaces in the path, so
    /// the longest beginning that is a file counts.
    /// </summary>
    public static (string Program, string Arguments)? Split(string? command, Func<string, bool> isFile)
    {
        command = Environment.ExpandEnvironmentVariables(command?.Trim() ?? "");
        if (command.Length == 0)
            return null;
        if (command[0] == '"')
        {
            int end = command.IndexOf('"', 1);
            return end <= 1 ? null : (command[1..end], command[(end + 1)..].Trim());
        }

        if (isFile(command))
            return (command, "");
        for (int at = command.IndexOf(' '); at > 0; at = command.IndexOf(' ', at + 1))
        {
            string start = command[..at];
            if (isFile(start))
                return (start, command[(at + 1)..].Trim());
            if (isFile(start + ".exe"))
                return (start + ".exe", command[(at + 1)..].Trim());
        }

        // Not there any more, or a command of Windows like msiexec.
        int exe = command.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        if (exe > 0)
            return (command[..(exe + 4)], command[(exe + 4)..].Trim());
        int space = command.IndexOf(' ');
        return space < 0 ? (command, "") : (command[..space], command[(space + 1)..].Trim());
    }

    public static UninstallCommand? For(InstalledApp app, bool quiet, Func<string, bool>? isFile = null, Func<string, InstallerType>? detect = null)
    {
        isFile ??= File.Exists;
        if (app.MsiProductCode is { } code)
            return new UninstallCommand("msiexec.exe", $"/x {code} {(quiet ? "/passive " : "")}/norestart", InstallerType.Msi);

        var normal = Split(app.UninstallCommand, isFile);
        if (quiet && Split(app.QuietUninstallCommand, isFile) is { } silent && (isFile(silent.Program) || normal is null))
            return new UninstallCommand(silent.Program, silent.Arguments, Detect(silent, detect));
        if (normal is not { } found)
            return null;
        var type = Detect(found, detect);
        string arguments = found.Arguments;
        if (quiet)
            arguments = type switch
            {
                InstallerType.InnoSetup => Add(arguments, "/SILENT", "/SUPPRESSMSGBOXES", "/NORESTART"),
                InstallerType.Nsis => Add(arguments, "/S"),
                InstallerType.Velopack => Add(arguments, "--silent"),
                _ => arguments,
            };
        return new UninstallCommand(found.Program, arguments, type);
    }

    private static string Add(string arguments, params string[] more)
    {
        var all = new StringBuilder(arguments);
        foreach (var one in more)
            if (!$" {arguments} ".Contains($" {one} ", StringComparison.OrdinalIgnoreCase))
                all.Append(all.Length > 0 ? " " : "").Append(one);
        return all.ToString();
    }

    private static InstallerType Detect((string Program, string Arguments) command, Func<string, InstallerType>? detect)
    {
        string name = Path.GetFileName(command.Program);
        if (name.StartsWith("msiexec", StringComparison.OrdinalIgnoreCase))
            return InstallerType.Msi;
        if (name.Equals("Update.exe", StringComparison.OrdinalIgnoreCase))
            return command.Arguments.Contains("--uninstall", StringComparison.OrdinalIgnoreCase) ? InstallerType.Squirrel : InstallerType.Velopack;
        return (detect ?? ReadType)(command.Program);
    }

    /// <summary>Says which kind it is by the words its maker puts in the file.</summary>
    public static InstallerType ReadType(string program)
    {
        try
        {
            string name = Path.GetFileNameWithoutExtension(program);
            if (name.StartsWith("unins", StringComparison.OrdinalIgnoreCase) && File.Exists(Path.ChangeExtension(program, ".dat")) && name[5..].All(char.IsDigit))
                return InstallerType.InnoSetup;
            using var stream = File.OpenRead(program);
            // The words are in the first part. The rest is what it installs.
            var start = new byte[Math.Min(stream.Length, 2 << 20)];
            stream.ReadExactly(start);
            if (start.AsSpan().IndexOf("Nullsoft"u8) >= 0 || start.AsSpan().IndexOf("NullsoftInst"u8) >= 0)
                return InstallerType.Nsis;
            if (start.AsSpan().IndexOf("Inno Setup"u8) >= 0)
                return InstallerType.InnoSetup;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return InstallerType.Unknown;
    }

    /// <summary>Whether the program of it is still there. Windows' own always are.</summary>
    public bool CanRun(Func<string, bool>? isFile = null) => Type == InstallerType.Msi || (isFile ?? File.Exists)(Program) || !Path.IsPathRooted(Program) && !Program.Contains('\\');
}
