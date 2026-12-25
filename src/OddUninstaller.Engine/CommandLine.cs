using System.Globalization;
using System.Text.Json;

namespace OddUninstaller.Engine;

/// <summary>
/// The same engine without a window: list, remove, leftovers, history and undo. It asks before it changes anything, unless
/// it is told not to with --yes, and even then it only takes what is certain.
/// </summary>
public static class CommandLine
{
    private const string Help = """
        OddUninstaller                        open the window
        OddUninstaller list [--json]          every app that is installed
        OddUninstaller remove NAME            remove an app, and then what it leaves behind
        OddUninstaller leftovers NAME         only show what belongs to an app, and change nothing
        OddUninstaller history [--json]       what was removed
        OddUninstaller undo [ID]              put the last removal back, or another one
        OddUninstaller update                 install the newest version of OddUninstaller

        --yes     do not ask, and only take leftovers that are certain
        --quiet   ask the uninstaller to be quiet
        --force   leave out the app's own uninstaller, when it is broken
        --keep    leave the leftovers where they are
        """;

    private static readonly string[] Commands = ["list", "remove", "leftovers", "history", "undo", "help", "--help", "-h", "/?", "--version"];

    public static bool IsCommand(string[] arguments) => arguments.Length > 0 && Commands.Contains(arguments[0], StringComparer.OrdinalIgnoreCase);

    /// <returns>0 when it worked, 1 when it did not, 2 when the command is wrong, 3 when somebody said no.</returns>
    public static async Task<int> RunAsync(string[] arguments, UninstallEngine engine, TextWriter output, TextReader input)
    {
        var words = arguments.Where(word => !word.StartsWith("--", StringComparison.Ordinal)).ToList();
        var options = arguments.Where(word => word.StartsWith("--", StringComparison.Ordinal)).Select(word => word.ToLowerInvariant()).ToHashSet();
        string command = words.Count > 0 ? words[0].ToLowerInvariant() : arguments[0].ToLowerInvariant();
        string name = string.Join(' ', words.Skip(1));
        string[] known = ["--json", "--yes", "--quiet", "--force", "--keep", "--help", "--version"];
        if (options.FirstOrDefault(option => !known.Contains(option)) is { } unknown)
        {
            await output.WriteLineAsync($"There is no option {unknown}.\n\n{Help}");
            return 2;
        }

        try
        {
            switch (command)
            {
                case "list":
                    return await ListAsync(engine, output, options.Contains("--json"));
                case "leftovers" or "remove" when name.Length > 0:
                    if (await FindAsync(engine, name, options.Contains("--yes"), output) is not var (app, installed) || app is null)
                        return 1;
                    return command == "remove" ? await RemoveAsync(engine, app, installed, options, output, input) : await ShowLeftoversAsync(engine, app, installed, output);
                case "history":
                    return await HistoryAsync(engine, output, options.Contains("--json"));
                case "undo":
                    return await UndoAsync(engine, name, options, output, input);
                case "--version":
                    await output.WriteLineAsync(typeof(CommandLine).Assembly.GetName().Version?.ToString(3));
                    return 0;
                case "help" or "--help" or "-h" or "/?":
                    await output.WriteLineAsync(Help);
                    return 0;
                default:
                    await output.WriteLineAsync("Which app? Give its name after the command.\n\n" + Help);
                    return 2;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            await output.WriteLineAsync(ex.Message);
            return 1;
        }
    }

    private static async Task<int> ListAsync(UninstallEngine engine, TextWriter output, bool json)
    {
        var apps = await engine.ListAsync();
        if (json)
        {
            await output.WriteLineAsync(JsonSerializer.Serialize(apps.Select(app => new { app.Id, app.Name, app.Version, app.Publisher, Source = app.Source.ToString(), app.SizeBytes, app.InstalledOn, app.LastUsed, app.Location, CanBeRemoved = !app.IsProtected }), new JsonSerializerOptions { WriteIndented = true }));
            return 0;
        }

        int wide = Math.Clamp(apps.Select(app => app.Name.Length).DefaultIfEmpty(0).Max(), 10, 44);
        foreach (var app in apps)
            await output.WriteLineAsync($"{Cut(app.Name, wide)}  {Cut(app.Version ?? "", 16)}  {Size(app.SizeBytes),9}  {app.InstalledOn?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "",-10}  {app.Source}{(app.IsProtected ? ", stays" : "")}".TrimEnd());
        await output.WriteLineAsync($"\n{apps.Count} apps");
        return 0;
    }

    private static string Cut(string text, int length) => text.Length > length ? text[..(length - 1)] + "…" : text.PadRight(length);

    public static string Size(long? bytes) => bytes switch
    {
        null => "",
        < 1000 => bytes + " B",
        < 1000 * 1000 => (bytes.Value / 1024d).ToString("0", CultureInfo.InvariantCulture) + " KB",
        < 1000L * 1000 * 1000 => (bytes.Value / 1048576d).ToString("0.#", CultureInfo.InvariantCulture) + " MB",
        _ => (bytes.Value / 1073741824d).ToString("0.##", CultureInfo.InvariantCulture) + " GB",
    };

    /// <summary>The one with exactly this name or id, or the only one that begins with it. That is a guess, so somebody has to say yes to it.</summary>
    private static async Task<(InstalledApp? App, IReadOnlyList<InstalledApp> Installed)?> FindAsync(UninstallEngine engine, string name, bool exact, TextWriter output)
    {
        var installed = await engine.ListAsync();
        // A folder in front of somebody can have the name of an app. It is only meant when it is written as a path.
        if (name.IndexOfAny(['/', '\\']) >= 0 && Files.Exists(name) && engine.FromPath(name, installed) is { } dropped)
            return (dropped, installed);
        var found = installed.Where(app => app.Id.Equals(name, StringComparison.OrdinalIgnoreCase) || app.Name.Equals(name, StringComparison.OrdinalIgnoreCase) || app.SystemName?.Equals(name, StringComparison.OrdinalIgnoreCase) == true).ToList();
        bool guessed = found.Count == 0;
        if (guessed)
            found = [.. installed.Where(app => app.Name.StartsWith(name, StringComparison.CurrentCultureIgnoreCase))];
        if (found.Count == 1 && !(guessed && exact))
            return (found[0], installed);
        if (found.Count == 1)
        {
            await output.WriteLineAsync($"No app is called {name}. Did you mean {found[0].Name}?");
            return null;
        }

        await output.WriteLineAsync(found.Count == 0 ? $"No app is called {name}." : $"Several apps are called {name}. Use one of these instead:\n" + string.Join('\n', found.Select(app => $"  {app.Id}  ({app.Name} {app.Version})")));
        return null;
    }

    private static async Task ShowAsync(IReadOnlyList<Leftover> leftovers, TextWriter output)
    {
        foreach (var leftover in leftovers)
        {
            await output.WriteLineAsync($"[{(leftover.Confidence == Confidence.Sure ? "x" : " ")}] {leftover.Path}  {Size(leftover.SizeBytes)}".TrimEnd());
            await output.WriteLineAsync($"    {leftover.Reason}");
        }
    }

    private static async Task<int> ShowLeftoversAsync(UninstallEngine engine, InstalledApp app, IReadOnlyList<InstalledApp> installed, TextWriter output)
    {
        var leftovers = await engine.FindLeftoversAsync(await engine.RememberAsync(app), installed);
        await ShowAsync(leftovers, output);
        await output.WriteLineAsync($"\n{(leftovers.Count == 0 ? "Nothing was found that belongs" : leftovers.Count == 1 ? "1 thing belongs" : $"{leftovers.Count} things belong")} to {app.Name}. Nothing was changed.");
        return 0;
    }

    private static async Task<bool> AskAsync(string question, HashSet<string> options, TextWriter output, TextReader input)
    {
        if (options.Contains("--yes"))
            return true;
        await output.WriteAsync(question + " [y/N] ");
        await output.FlushAsync();
        return (await input.ReadLineAsync())?.Trim().ToLowerInvariant() is "y" or "yes";
    }

    private static async Task<int> RemoveAsync(UninstallEngine engine, InstalledApp app, IReadOnlyList<InstalledApp> installed, HashSet<string> options, TextWriter output, TextReader input)
    {
        var plan = await engine.PlanAsync(app);
        if (plan.Refused is { } refused)
        {
            await output.WriteLineAsync($"{app.Name} stays. {refused}");
            return 1;
        }

        if (plan.AlsoRemoved.Count > 0)
            await output.WriteLineAsync("These go too, because they need it: " + string.Join(", ", plan.AlsoRemoved));
        if (!await AskAsync($"Remove {app.Name} {app.Version}?", options, output, input))
            return 3;

        if (engine.Running(app).Count > 0)
        {
            if (!await AskAsync($"{app.Name} is open. Close it?", options, output, input))
                return 3;
            if (!await engine.CloseAsync(app, end: false))
            {
                await output.WriteLineAsync($"{app.Name} did not close. Close it yourself and try again.");
                return 1;
            }
        }

        var footprint = await engine.RememberAsync(app);
        bool force = options.Contains("--force") && app.Source == AppSource.Program;
        HistoryEntry? begun = null;
        if (!force)
        {
            var outcome = await engine.RemoveAsync(app, options.Contains("--quiet") || options.Contains("--yes"));
            if (!outcome.Removed)
            {
                await output.WriteLineAsync(outcome.Cancelled ? "It was canceled." : outcome.Message ?? $"It did not work (code {outcome.ExitCode}).");
                return outcome.Cancelled ? 3 : 1;
            }

            if (!UninstallEngine.IsItsFiles(app))
            {
                begun = engine.Begin(app);
                await output.WriteLineAsync($"{app.Name} is removed.");
            }
        }

        installed = await engine.ListAsync();
        var leftovers = await engine.FindLeftoversAsync(footprint, installed);
        var chosen = UninstallEngine.Ticked(app, force, leftovers).ToList();
        if (options.Contains("--keep"))
            chosen = UninstallEngine.IsItsFiles(app) ? [.. chosen.Where(one => one.Path == app.Location)] : [];
        await ShowAsync(leftovers, output);
        if (chosen.Count > 0 && !await AskAsync($"Move the {chosen.Count} with an x to the {TrashName(engine)}?", options, output, input))
            chosen = [];
        bool itself = !UninstallEngine.IsItsFiles(app) && !force || chosen.Any(one => one.Path == app.Location);
        if (!itself && chosen.Count == 0)
        {
            await output.WriteLineAsync($"{app.Name} stays. Nothing was changed.");
            return 3;
        }

        var entry = (await engine.CleanAsync([new Cleaning(app, chosen, itself, begun)], installed))[0];
        foreach (var item in entry.Items.Where(item => item.Error is not null))
            await output.WriteLineAsync($"Still there: {item.Path}\n    {item.Error}");
        if (itself && !entry.AppRemoved)
            await output.WriteLineAsync($"{app.Name} is still there.");
        await output.WriteLineAsync(entry.Items.Count(item => item.Error is null) is > 0 and var gone ? $"{Things(gone)} removed. To put back: OddUninstaller undo {entry.Id}" : "Nothing else was removed.");
        return entry.Items.Any(item => item.Error is not null) ? 1 : 0;
    }

    private static string Things(int count) => count == 1 ? "1 thing" : $"{count} things";

    public static string TrashName(UninstallEngine engine) => engine.Computer.Kind == SystemKind.Windows ? "Recycle Bin" : "Trash";

    private static async Task<int> HistoryAsync(UninstallEngine engine, TextWriter output, bool json)
    {
        var entries = engine.History.Load();
        if (json)
        {
            await output.WriteLineAsync(JsonSerializer.Serialize(entries, History.Json));
            return 0;
        }

        foreach (var entry in entries)
            await output.WriteLineAsync($"{entry.Id}  {entry.AppName} {entry.Version}  {Things(entry.Items.Count(item => item.Error is null))}{(UninstallEngine.CanUndo(entry) ? "" : ", nothing to put back")}");
        if (entries.Count == 0)
            await output.WriteLineAsync("Nothing was removed yet.");
        return 0;
    }

    private static async Task<int> UndoAsync(UninstallEngine engine, string id, HashSet<string> options, TextWriter output, TextReader input)
    {
        var entry = engine.History.Load().FirstOrDefault(entry => id.Length > 0 ? entry.Id == id : UninstallEngine.CanUndo(entry));
        if (entry is null || !UninstallEngine.CanUndo(entry))
        {
            await output.WriteLineAsync("There is nothing to put back.");
            return 1;
        }

        if (!await AskAsync($"Put back what was removed with {entry.AppName}?", options, output, input))
            return 3;
        var failed = await engine.UndoAsync(entry);
        foreach (var one in failed)
            await output.WriteLineAsync($"Not put back: {one.Path}\n    {one.Error}");
        await output.WriteLineAsync(entry.Items.Count(item => item.Restored) is 1 ? "1 thing is back." : $"{entry.Items.Count(item => item.Restored)} things are back.");
        return failed.Count > 0 ? 1 : 0;
    }
}
