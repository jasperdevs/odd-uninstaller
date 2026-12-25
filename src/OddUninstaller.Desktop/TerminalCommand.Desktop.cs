using System.IO;

namespace OddUninstaller.Services;

/// <summary>On Linux and macOS it is a small script in a folder where the terminal looks for programs.</summary>
internal static partial class TerminalCommand
{
    private const string Mark = "# Made by OddUninstaller";

    /// <summary>The app as a file that stays: an AppImage is somewhere else each time it runs. Tests put another one here.</summary>
    internal static string? Program { get; set; } = Environment.GetEnvironmentVariable("APPIMAGE") is { Length: > 0 } image ? image : AppContext.BaseDirectory.Contains(".app/Contents/", StringComparison.Ordinal) ? Environment.ProcessPath : null;

    /// <summary>The first two are where a Mac looks. They can only be written to with Homebrew. The last one is for Linux.</summary>
    internal static string[] Folders { get; set; } =
        [.. OperatingSystem.IsMacOS() ? new[] { "/opt/homebrew/bin", "/usr/local/bin" } : [], Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "bin")];

    private static string Text => $"#!/bin/sh\n{Mark}\nexec '{Program!.Replace("'", "'\\''")}' cli \"$@\"\n";

    public static partial bool IsPossible => Program is not null;

    /// <summary>Only when it leads to this copy. After the app was moved, it is made again.</summary>
    public static partial bool IsOn => Program is not null && Folders.Any(folder => Path.Combine(folder, "odduninstaller") is var file && IsOurs(file) && File.ReadAllText(file) == Text);

    /// <summary>There is one, but it leads to where the app was before.</summary>
    public static bool IsSomewhereElse => Program is not null && !IsOn && Folders.Any(folder => IsOurs(Path.Combine(folder, "odduninstaller")));

    public static partial void Set(bool on)
    {
        foreach (var file in Folders.Select(folder => Path.Combine(folder, "odduninstaller")))
            if (IsOurs(file))
                File.Delete(file);
        if (!on || Program is null)
            return;

        Exception? problem = null;
        foreach (var folder in Folders)
        {
            string file = Path.Combine(folder, "odduninstaller");
            try
            {
                if (folder == Folders[^1])
                    Directory.CreateDirectory(folder);
                if (!Directory.Exists(folder) || File.Exists(file))
                    continue;
                File.WriteAllText(file, Text);
                if (!OperatingSystem.IsWindows())
                    File.SetUnixFileMode(file, (UnixFileMode)0b111_101_101);
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { problem = ex; }
        }

        throw new IOException("There is no folder for the command.", problem);
    }

    private static bool IsOurs(string file)
    {
        try { return File.Exists(file) && File.ReadLines(file).Skip(1).FirstOrDefault() == Mark; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }
}
