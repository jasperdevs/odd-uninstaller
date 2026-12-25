using System.Diagnostics;
using System.Globalization;
using System.IO;
using OddSnap.Services;
using OddUninstaller.Engine;

namespace OddUninstaller.Services;

/// <summary>The commands with the settings, updates and windows of this program.</summary>
internal static class CommandPrompt
{
    /// <summary>"cli" is what odduninstaller puts in front, so that it never opens a window by itself.</summary>
    public static bool IsCommand(string[] typed) => typed is ["cli", ..] || Commands.Has(Program(() => throw new InvalidOperationException()), typed);

    public static int Run(string[] typed, Func<UninstallEngine> engine) => Program(engine).RunAsync(typed is ["cli", ..] ? typed[1..] : typed).GetAwaiter().GetResult();

    /// <summary>All commands, as the program has them.</summary>
    internal static Odd.Commands.CommandLine Program(Func<UninstallEngine> engine) => Commands.For(engine, new CommandHost
    {
        Version = Updates.Version,
        DataFolder = AppPaths.Data,
        Website = Updates.Website,
        Settings = () => SettingsOf(Settings.Load()),
        Update = Updates.RunAsync,
        News = NewsAsync,
        Open = Open,
    });

    /// <summary>Every setting of the window, by a short name. A test compares them.</summary>
    internal static IReadOnlyList<CommandSetting> SettingsOf(Settings settings)
    {
        CommandSetting Switch(string name, string about, Func<bool> read, Action<bool> write) => new(name, about, ["on", "off"], () => read() ? "on" : "off", value =>
        {
            if (value is not ("on" or "off"))
                return false;
            write(value == "on");
            settings.Write();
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
                settings.Write();
                return true;
            }),
            new("language", "Language of the window", languages, () => settings.Language, value =>
            {
                if (languages.FirstOrDefault(one => one.Equals(value, StringComparison.OrdinalIgnoreCase)) is not { } known)
                    return false;
                settings.Language = known;
                settings.Write();
                return true;
            }),
            new("sort", "Order of the list in the window", orders, () => orders[(int)settings.Sort], value =>
            {
                if (Array.IndexOf(orders, value) is not (>= 0 and var at))
                    return false;
                settings.Sort = (SortBy)at;
                settings.Write();
                return true;
            }),
            Switch("updates", "Look for updates when the window opens", () => settings.CheckForUpdates, on => settings.CheckForUpdates = on),
            Switch("news", "Show what is new after an update", () => settings.ShowNewsAfterUpdate, on => settings.ShowNewsAfterUpdate = on),
#if WINDOWS
            new("menu", "Show Remove with OddUninstaller for programs and shortcuts", ["on", "off"], () => FileMenu.IsOn ? "on" : "off", value =>
            {
                if (value is not ("on" or "off"))
                    return false;
                FileMenu.Set(value == "on");
                return true;
            }),
#endif
            new("terminal", "Have odduninstaller in every terminal", ["on", "off"], () => TerminalCommand.IsOn ? "on" : "off", value =>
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
