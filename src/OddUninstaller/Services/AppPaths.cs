using System.IO;

namespace OddUninstaller.Services;

/// <summary>Where OddUninstaller keeps its settings, its history and its log.</summary>
internal static class AppPaths
{
    /// <summary>For tests: everything goes into this folder instead.</summary>
    public static string? Override { get; set; } = Environment.GetEnvironmentVariable("ODDUNINSTALLER_DATA") is { Length: > 0 } folder ? Path.GetFullPath(folder) : null;

    public static string Data => Override ?? (_data ??= Engine.SystemPaths.Real().Data);
    private static string? _data;

    public static string SettingsFile => Path.Combine(Data, "settings.json");
    public static string LogFile => Path.Combine(Data, "log.txt");
}
