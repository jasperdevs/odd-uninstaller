using System.IO;

namespace OddUninstaller.Services;

/// <summary>A small text file about what went wrong. It stays on this computer and never gets longer than two of its kind.</summary>
internal static class Log
{
    private const long Longest = 512 * 1024;
    private static readonly Lock Gate = new();

    public static void Error(string context, Exception exception) => Write("ERROR", context, exception.Message, exception);

    public static void Write(string level, string context, string message, Exception? exception)
    {
        try
        {
            lock (Gate)
            {
                string file = AppPaths.LogFile;
                Directory.CreateDirectory(AppPaths.Data);
                if (File.Exists(file) && new FileInfo(file).Length > Longest)
                    File.Move(file, file + ".old", overwrite: true);
                File.AppendAllText(file, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {level} {context}: {message}{(exception is null ? "" : Environment.NewLine + exception)}{Environment.NewLine}");
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Nothing is worse for not being written down.
        }
    }
}
