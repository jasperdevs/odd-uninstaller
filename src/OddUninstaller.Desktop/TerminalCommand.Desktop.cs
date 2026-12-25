using System.IO;

namespace OddUninstaller.Services;

/// <summary>
/// On Linux and macOS it is a small script in a folder where the terminal looks for programs. A link would do too, but then
/// the app could not tell "odduninstaller" from somebody who opens its window.
/// </summary>
internal static partial class TerminalCommand
{
    private const string Mark = "# Made by OddUninstaller";
    private const string Lines = Mark + ", so that the terminal finds " + Name + "\nexport PATH=\"$HOME/.local/bin:$PATH\"\n";

    private static readonly string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    /// <summary>The app as a file that stays: an AppImage is somewhere else each time it runs. Tests put another one here.</summary>
    internal static string? Program { get; set; } = Environment.GetEnvironmentVariable("APPIMAGE") is { Length: > 0 } image ? image : AppContext.BaseDirectory.Contains(".app/Contents/", StringComparison.Ordinal) ? Environment.ProcessPath : null;

    /// <summary>The first two are where a Mac looks. They can only be written to with Homebrew.</summary>
    internal static string[] Folders { get; set; } = [.. OperatingSystem.IsMacOS() ? new[] { "/opt/homebrew/bin", "/usr/local/bin" } : [], Path.Combine(Home, ".local", "bin")];

    /// <summary>A Mac doesn't look in the last one by itself. Then a line in this file tells it to.</summary>
    internal static string? Profile { get; set; } = OperatingSystem.IsMacOS() ? Path.Combine(Home, ".zprofile") : null;

    private static string Text => $"#!/bin/sh\n{Mark}\nexec '{Program!.Replace("'", "'\\''")}' cli \"$@\"\n";
    private static IEnumerable<string> Files => Folders.Select(folder => Path.Combine(folder, Name));

    public static partial bool IsPossible => Program is not null;

    /// <summary>Only when it leads to this copy.</summary>
    public static partial bool IsOn => Program is not null && Files.Any(file => IsOurs(file) && File.ReadAllText(file) == Text);

    /// <summary>There is one, but it leads to where the app was before.</summary>
    public static bool IsSomewhereElse => Program is not null && !IsOn && Files.Any(IsOurs);

    /// <summary>Whether it would change a file of the person. That is asked first.</summary>
    public static bool ChangesProfile => Profile is not null && !Folders.SkipLast(1).Any(CanWrite) && !(File.Exists(Profile) && File.ReadAllText(Profile).Contains(".local/bin", StringComparison.Ordinal));

    public static partial void Set(bool on)
    {
        foreach (var file in Files.Where(IsOurs))
            File.Delete(file);
        if (!on || Program is null)
        {
            if (Profile is not null && File.Exists(Profile) && File.ReadAllText(Profile) is var lines && lines.Contains(Lines, StringComparison.Ordinal))
                File.WriteAllText(Profile, lines.Replace(Lines, ""));
            return;
        }

        bool changes = ChangesProfile;
        Directory.CreateDirectory(Folders[^1]);
        string place = Folders.Where(CanWrite).Select(folder => Path.Combine(folder, Name)).FirstOrDefault(file => !File.Exists(file)) ?? throw new IOException($"There is another {Name} already.");
        File.WriteAllText(place, Text);
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(place, (UnixFileMode)0b111_101_101);
        if (changes)
        {
            string before = File.Exists(Profile) ? File.ReadAllText(Profile!) : "";
            File.WriteAllText(Profile!, before + (before.Length == 0 || before.EndsWith('\n') ? "" : "\n") + Lines);
        }
    }

    private static bool CanWrite(string folder)
    {
        if (!Directory.Exists(folder))
            return false;
        try
        {
            using var probe = new FileStream(Path.Combine(folder, $".{Guid.NewGuid():N}"), FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    private static bool IsOurs(string file)
    {
        try { return File.Exists(file) && File.ReadLines(file).Skip(1).FirstOrDefault() == Mark; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }
}
