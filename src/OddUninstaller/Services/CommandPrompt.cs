using System.Diagnostics;
using System.Globalization;
using System.IO;
using OddSnap.Services;
using OddUninstaller.Engine;

namespace OddUninstaller.Services;

/// <summary>The commands with the settings, updates and windows of this program.</summary>
internal static class CommandPrompt
{
    public static int Run(string[] arguments, UninstallEngine engine)
    {
        using var stop = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            // The first time it ends when nothing is half done. The second time it just ends.
            e.Cancel = !stop.IsCancellationRequested;
            stop.Cancel();
        };
        var host = new CommandHost
        {
            Version = Updates.Version,
            DataFolder = AppPaths.Data,
            Website = Updates.Website,
            Settings = () => SettingsOf(Settings.Load()),
            CanAsk = !Console.IsInputRedirected,
            Update = Updates.RunAsync,
            News = NewsAsync,
            Open = Open,
            Stop = stop.Token,
        };
        // Names of apps can be in any alphabet. The terminal gets its own way of writing back.
        var before = Console.OutputEncoding;
        try
        {
            if (OperatingSystem.IsWindows())
                Console.OutputEncoding = new System.Text.UTF8Encoding(false);
            return CommandLine.RunAsync(arguments, engine, Console.Out, Console.Error, Console.In, host).GetAwaiter().GetResult();
        }
        finally
        {
            Console.Out.Flush();
            if (OperatingSystem.IsWindows() && !Console.IsOutputRedirected)
                Console.OutputEncoding = before;
        }
    }

    /// <summary>Every setting of the window, by a short name. A test compares them.</summary>
    internal static IReadOnlyList<CommandSetting> SettingsOf(Settings settings)
    {
        CommandSetting Switch(string name, string about, Func<bool> read, Action<bool> write) => new(name, about, ["on", "off"], () => read() ? "on" : "off", value =>
        {
            if (value is not ("on" or "off"))
                return false;
            write(value == "on");
            settings.Save();
            return true;
        });

        string[] sizes = ["80", "90", "100", "110", "125", "140"], orders = ["name", "size", "installed", "used"];
        string[] languages = ["auto", "en", .. LocalizationService.Languages.Select(one => one.Code).Where(code => code != "en" && LocalizationService.HasInterfaceTranslations(code))];
        return
        [
            Switch("silent", "Ask uninstallers to work without questions", () => settings.QuietUninstallers, on => settings.QuietUninstallers = on),
            Switch("animations", "Move pages and menus", () => !settings.DisableAnimations, on => settings.DisableAnimations = !on),
            new("size", "Size of the interface in percent", sizes, () => (settings.UiScale * 100).ToString("0", CultureInfo.InvariantCulture), value =>
            {
                if (!sizes.Contains(value.TrimEnd('%')))
                    return false;
                settings.UiScale = int.Parse(value.TrimEnd('%'), CultureInfo.InvariantCulture) / 100.0;
                settings.Save();
                return true;
            }),
            new("language", "Language of the window", languages, () => settings.Language, value =>
            {
                if (languages.FirstOrDefault(one => one.Equals(value, StringComparison.OrdinalIgnoreCase)) is not { } known)
                    return false;
                settings.Language = known;
                settings.Save();
                return true;
            }),
            new("sort", "Order of the list in the window", orders, () => orders[(int)settings.Sort], value =>
            {
                if (Array.IndexOf(orders, value) is not (>= 0 and var at))
                    return false;
                settings.Sort = (SortBy)at;
                settings.Save();
                return true;
            }),
            Switch("updates", "Look for updates when the window opens", () => settings.CheckForUpdates, on => settings.CheckForUpdates = on),
            Switch("news", "Show what is new after an update", () => settings.ShowNewsAfterUpdate, on => settings.ShowNewsAfterUpdate = on),
            new("command", "Have odduninstaller in every terminal", ["on", "off"], () => TerminalCommand.IsOn ? "on" : "off", value =>
            {
                if (value is not ("on" or "off"))
                    return false;
                if (!TerminalCommand.IsPossible)
                    throw new IOException("This copy has no lasting place, so it can't be a command.");
                TerminalCommand.Set(value == "on");
                return true;
            }),
        ];
    }

    private static async Task<string?> NewsAsync(CancellationToken stop)
    {
        try { return await Updates.NotesAsync(stop); }
        catch (System.Net.Http.HttpRequestException) { return null; }
    }

    /// <summary>In a process of its own, so that the terminal is free again.</summary>
    private static void Open(string? path)
    {
        string program = Environment.GetEnvironmentVariable("APPIMAGE") is { Length: > 0 } image ? image : Environment.ProcessPath!;
        var start = new ProcessStartInfo(OperatingSystem.IsLinux() ? "setsid" : program) { UseShellExecute = false, CreateNoWindow = true };
        if (OperatingSystem.IsLinux())
            start.ArgumentList.Add(program);
        if (path is not null)
            start.ArgumentList.Add(path);
        using var started = Process.Start(start);
    }
}
