using System.Globalization;
using System.IO.Enumeration;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Odd.Commands;

namespace OddUninstaller.Engine;

/// <summary>
/// Everything the window does, without a window. It shows what it would do and asks before it changes anything. With
/// --yes it doesn't ask, and then it only takes what is certain. How a command looks and answers is the same in every Odd
/// app and comes from cli/Odd.Commands. docs/FEATURES.md has every part of the window beside its command.
/// </summary>
public static class Commands
{
    public const string Program = "odduninstaller";

    private static readonly Option DryRun = Option.DryRun, Yes = new("--yes", "don't ask. Only what is certain is removed");

    /// <param name="engine">Only made when a command needs it, so that the help doesn't wait for it.</param>
    public static CommandLine For(Func<UninstallEngine> engine, CommandHost host)
    {
        Func<Run, Task> With(Func<CommandWork, Task> work) => run => work(new CommandWork(engine, host, run));
        string sources = string.Join('|', Enum.GetNames<AppSource>().Select(name => name.ToLowerInvariant()));
        return new CommandLine(Program, "removes apps, and what they leave behind.",
            new Command("list [TEXT...]", "Lists what is installed, or the apps and makers with this text in their name.", With(job => job.ListAsync()))
            {
                Options = [new("--sort name|size|installed|used", "in which order"), new($"--from {sources}", "only apps from there"), new("--sizes", "measure apps that don't say how large they are"), Option.Json, Option.Quiet],
                Examples = ["list", "list mail", "list --sizes --sort size", "list --json"],
            },
            new Command("leftovers NAME...", "Shows what belongs to an app, and why. Changes nothing.", With(job => job.LeftoversAsync()))
            {
                Options = [Option.FilesFrom, Option.Json, Option.Quiet],
                Examples = ["leftovers Inkwell", "leftovers Inkwell --json"],
            },
            new Command("remove NAME...", "Removes apps with their own uninstallers, and then what they leave behind.", With(job => job.RemoveAsync()))
            {
                Options =
                [
                    DryRun, Yes,
                    new("--silent", "ask the uninstallers to work without questions"),
                    new("--force", "leave out the app's own uninstaller, when it is broken"),
                    new("--end", "end an app that is open and doesn't close"),
                    new("--keep", "leave the leftovers where they are"),
                    new("--with PATH...", "also remove this leftover, though it isn't certain"),
                    new("--without PATH...", "keep this leftover"),
                    Option.FilesFrom, Option.Json, Option.Quiet,
                ],
                Examples = ["remove Inkwell --dry-run", "remove Inkwell 'Kiln Editor'", "remove 'Contoso *' --yes", $"cat names.txt | {Program} remove - --yes"],
            },
            new Command("history [ID...]", "Lists what was removed, or shows one removal in full.", With(job => job.ShowHistory()))
            {
                Options = [Option.Json, Option.Quiet],
                Examples = ["history", "history --json"],
            },
            new Command("undo [ID]", "Puts back what was removed last, or what an earlier removal took.", With(job => job.UndoAsync()))
            {
                Options = [Option.Yes, Option.Json, Option.Quiet],
                Examples = ["undo", "undo 20261224-153000-ab12"],
            },
            new Command("forget ID...", "Takes removals out of the history. What they moved stays in the Recycle Bin or Trash.", With(job => job.Forget()))
            {
                Options = [Option.Yes, Option.Quiet],
                Examples = ["forget 20261224-153000-ab12"],
            },
            new Command("settings [NAME] [VALUE]", "Shows the settings, or changes one.", With(job => job.Settings()))
            {
                Options = [Option.Json],
                Examples = ["settings", "settings animations off"],
            },
            new Command("open [PATH]", "Opens the window. With a path, it starts removing that app.", With(job => job.Open())) { Examples = ["open"] },
            new Command("update", "Gets the newest version of OddUninstaller.", With(job => job.UpdateAsync()))
            {
                Options = [new("--check", "only say if there is a newer version")],
                Examples = ["update", "update --check"],
            },
            new Command("news", "Shows what is new in this version.", With(job => job.NewsAsync())) { Examples = ["news"] },
            new Command("about", "Shows the version, the data folder, and where to get help.", With(job => job.About())) { Options = [Option.Json], Examples = ["about"] })
        {
            Version = host.Version,
            Explain = problem => problem is System.ComponentModel.Win32Exception or InvalidOperationException or System.Net.Http.HttpRequestException or TimeoutException ? problem.Message : null,
        };
    }

    /// <summary>Whether this is for the terminal and not for the window.</summary>
    public static bool Has(CommandLine program, string[] typed) => typed.Length > 0 && (typed[0] is "help" or "--help" or "-h" or "/?" or "version" or "--version" || program.Commands.Any(command => command.Name == typed[0]));

    public static string Size(long? bytes) => bytes switch
    {
        null => "",
        < 1000 => bytes + " B",
        < 1000 * 1000 => (bytes.Value / 1024d).ToString("0", CultureInfo.InvariantCulture) + " KB",
        < 1000L * 1000 * 1000 => (bytes.Value / 1048576d).ToString("0.#", CultureInfo.InvariantCulture) + " MB",
        _ => (bytes.Value / 1073741824d).ToString("0.##", CultureInfo.InvariantCulture) + " GB",
    };

    public static string TrashName(UninstallEngine engine) => engine.Computer.Kind == SystemKind.Windows ? "Recycle Bin" : "Trash";
}

/// <summary>One command while it works.</summary>
internal sealed class CommandWork(Func<UninstallEngine> make, CommandHost host, Run run)
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
        TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
    };

    private readonly Lazy<UninstallEngine> _made = new(make);
    private UninstallEngine Engine => _made.Value;

    private void Result<T>(T json, string text) => run.Result(json, (JsonTypeInfo<T>)Json.GetTypeInfo(typeof(T)), _ => text);

    /// <summary>What a person reads, and nothing for --json: there everything is in the object at the end.</summary>
    private void Say(string text)
    {
        if (!run.Has(Option.Json))
            run.Out.WriteLine(text);
    }

    private static string Cut(string text, int length) => text.Length > length ? text[..(length - 1)] + "…" : text.PadRight(length);

    private static string Day(DateTime? when) => when?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "";

    private static object Shown(InstalledApp app) => new { app.Id, app.Name, app.Version, app.Publisher, app.Source, app.SizeBytes, app.InstalledOn, app.LastUsed, app.Location, CanBeRemoved = !app.IsProtected, app.ProtectedBecause };

    private static object Shown(Leftover leftover, bool selected) => new { leftover.Path, leftover.Kind, leftover.SizeBytes, Certainty = leftover.Confidence, leftover.Reason, leftover.NeedsAdmin, Selected = selected };

    private static object Shown(RemovedItem item) => new { item.Path, item.Kind, Removed = item.Error is null, item.Error, item.Restored, CanBePutBack = UninstallEngine.CanUndo(item) };

    private static object Shown(HistoryEntry entry) => new { entry.Id, App = entry.AppName, entry.Version, entry.Source, RemovedAt = entry.When, entry.AppRemoved, CanBePutBack = UninstallEngine.CanUndo(entry), Items = entry.Items.Select(Shown) };

    private static string Things(int count) => count == 1 ? "1 thing" : $"{count} things";

    // Which apps

    public async Task ListAsync()
    {
        string text = string.Join(' ', run.Words);
        string? from = run.Value("--from");
        IEnumerable<InstalledApp> found = (await Engine.ListAsync(run.Stop)).Where(app =>
            (from is null || app.Source.ToString().Equals(from, StringComparison.OrdinalIgnoreCase)) &&
            (text.Length == 0 || app.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase) || app.Publisher?.Contains(text, StringComparison.CurrentCultureIgnoreCase) == true));
        if (run.Has("--sizes"))
        {
            var measured = found.ToArray();
            int done = 0;
            await Parallel.ForEachAsync(Enumerable.Range(0, measured.Length).Where(i => measured[i].SizeBytes is null), new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = run.Stop }, async (i, stop) =>
            {
                run.Progress(Interlocked.Increment(ref done), measured.Length, measured[i].Name);
                measured[i] = measured[i] with { SizeBytes = await Engine.MeasureAsync(measured[i], stop) };
            });
            found = measured;
        }

        var apps = (run.Value("--sort") switch
        {
            "size" => found.OrderByDescending(app => app.SizeBytes ?? -1),
            "installed" => found.OrderByDescending(app => app.InstalledOn ?? DateTime.MinValue),
            "used" => found.OrderByDescending(app => app.LastUsed ?? DateTime.MinValue),
            _ => found,
        }).ToList();
        int wide = Math.Clamp(apps.Select(app => app.Name.Length).DefaultIfEmpty(0).Max(), 10, 44);
        foreach (var app in apps)
            Result(Shown(app), $"{Cut(app.Name, wide)}  {Cut(app.Version ?? "", 16)}  {Commands.Size(app.SizeBytes),9}  {Day(app.InstalledOn),-10}  {app.Source.ToString().ToLowerInvariant()}{(app.IsProtected ? ", stays" : "")}".TrimEnd());
        if (apps.Count == 0 && text.Length > 0)
            run.Fail(text, "No app or maker has that in its name.");
        else
            run.Note(apps.Count == 1 ? "1 app" : $"{apps.Count} apps");
    }

    /// <summary>
    /// The apps that are meant: by name or id, by path, or by a pattern. A name that is only the beginning of one app is a
    /// guess, so it isn't enough for --yes. When one of them isn't there or isn't clear, nothing happens to any.
    /// </summary>
    private async Task<(List<InstalledApp> Apps, IReadOnlyList<InstalledApp> Installed)?> FindAsync()
    {
        var names = run.Words.Where(name => name != "-").ToList();
        foreach (var file in run.Words.Where(name => name == "-").Concat(run.Values("--files-from")))
        {
            using var reader = new StreamReader(run.OpenRead(file));
            while (await reader.ReadLineAsync(run.Stop) is { } line)
                if (line.Trim() is { Length: > 0 } name)
                    names.Add(name);
        }

        if (names.Count == 0)
            throw new Mistake("NAME is missing.");
        var installed = await Engine.ListAsync(run.Stop);
        List<InstalledApp> Called(string name) => [.. installed.Where(app => app.Id.Equals(name, StringComparison.OrdinalIgnoreCase) || app.Name.Equals(name, StringComparison.OrdinalIgnoreCase) || app.SystemName?.Equals(name, StringComparison.OrdinalIgnoreCase) == true)];
        // Somebody who leaves out the quotes: remove Kiln Editor.
        if (names.Count > 1 && Called(string.Join(' ', names)).Count == 1 && !names.All(name => Called(name).Count > 0))
            names = [string.Join(' ', names)];

        var apps = new List<InstalledApp>();
        bool all = true;
        foreach (var name in names)
        {
            var found = Matching(name);
            all &= found.Count > 0;
            apps.AddRange(found);
        }

        return all ? ([.. apps.DistinctBy(app => app.Id)], installed) : null;

        List<InstalledApp> Matching(string name)
        {
            // A folder in front of somebody can have the name of an app. It is only meant when it is written as a path.
            if (name.IndexOfAny(['/', '\\']) >= 0 && Files.Exists(name) && Engine.FromPath(Path.GetFullPath(name), installed) is { } dropped)
                return [dropped];
            var found = Called(name);
            if (found.Count == 0 && name.IndexOfAny(['*', '?']) >= 0)
            {
                if (name.Count(char.IsLetterOrDigit) < 3)
                    throw new Mistake($"{name} could be too many apps. Write at least 3 letters of the name.");
                found = [.. installed.Where(app => !app.IsProtected && FileSystemName.MatchesSimpleExpression(name, app.Name))];
                if (found.Count == 0)
                    run.Fail(name, "No app is called like that.");
                return found;
            }

            // "PuTTY" is what everybody calls "PuTTY release 0.83 (64-bit)", so that is no guess.
            if (found.Count == 0)
                found = [.. installed.Where(app => Names.WithoutVersion(app.Name).Equals(name, StringComparison.OrdinalIgnoreCase))];
            bool guessed = found.Count == 0;
            if (guessed)
                found = [.. installed.Where(app => app.Name.StartsWith(name, StringComparison.CurrentCultureIgnoreCase))];
            if (found.Count == 1 && (!guessed || !run.Has(Option.Yes)))
                return found;
            run.Fail(name, found.Count switch
            {
                0 => "No app is called that.",
                1 => $"No app is called that. Did you mean {found[0].Name}?",
                _ => "Several apps are called that. Use one of these instead:\n" + string.Join('\n', found.Select(app => $"  {app.Id}  ({app.Name} {app.Version})")),
            });
            return [];
        }
    }

    // What belongs to them

    private static void Show(IReadOnlyList<Leftover> leftovers, IReadOnlyList<Leftover> chosen, Action<string> say)
    {
        foreach (var leftover in leftovers)
        {
            say($"[{(chosen.Contains(leftover) ? "x" : " ")}] {leftover.Path}  {Commands.Size(leftover.SizeBytes)}".TrimEnd());
            say($"    {leftover.Reason}");
        }
    }

    public async Task LeftoversAsync()
    {
        if (await FindAsync() is not var (apps, installed))
            return;
        foreach (var app in apps)
        {
            var leftovers = await Engine.FindLeftoversAsync(await Engine.RememberAsync(app, run.Stop), installed, run.Stop);
            var sure = leftovers.Where(one => one.Confidence == Confidence.Sure).ToList();
            Show(leftovers, sure, Say);
            if (run.Has(Option.Json))
                Result(new { App = Shown(app), Leftovers = leftovers.Select(one => Shown(one, sure.Contains(one))) }, "");
            run.Note($"{(leftovers.Count == 0 ? "Nothing was found that belongs" : leftovers.Count == 1 ? "1 thing belongs" : $"{leftovers.Count} things belong")} to {app.Name}. Nothing was changed.");
        }
    }

    /// <summary>What goes: what is certain, and what was named. What was taken out by name stays.</summary>
    private List<Leftover> Choose(InstalledApp app, bool force, IReadOnlyList<Leftover> found)
    {
        var ticked = UninstallEngine.Ticked(app, force, found);
        bool itsFiles = UninstallEngine.IsItsFiles(app);
        return [.. found.Where(one => !run.Values("--without").Any(path => Is(one, path)) && (run.Values("--with").Any(path => Is(one, path)) || ticked.Contains(one) && (!run.Has("--keep") || itsFiles && one.Path == app.Location)))];
    }

    private static bool Is(Leftover one, string path) => one.Path.Equals(path, StringComparison.OrdinalIgnoreCase) || one.Path.Equals(Path.TrimEndingDirectorySeparator(path), StringComparison.OrdinalIgnoreCase);

    /// <summary>For a question in the middle: no only means that this part is left out.</summary>
    private bool Agrees(string question)
    {
        try
        {
            run.Confirm(question);
            return true;
        }
        catch (Refused)
        {
            return false;
        }
    }

    private sealed class Going(InstalledApp app, bool force)
    {
        public InstalledApp App { get; } = app;
        public bool Force { get; } = force;
        public RemovalPlan? Plan { get; set; }
        public Footprint? Footprint { get; set; }
        public HistoryEntry? Entry { get; set; }
        public IReadOnlyList<Leftover> Leftovers { get; set; } = [];
        public List<Leftover> Chosen { get; set; } = [];
        public string? Problem { get; set; }
        /// <summary>Whether the app itself goes, and not only what belongs to it.</summary>
        public bool Itself => !UninstallEngine.IsItsFiles(App) && !Force || Chosen.Exists(one => one.Path == App.Location) || App.Location is null && Chosen.Exists(one => one.Path == App.RegistryKey);
    }

    private void Trouble(Going one, string problem)
    {
        one.Problem = problem;
        run.Fail(one.App.Name, problem);
    }

    public async Task RemoveAsync()
    {
        if (await FindAsync() is not var (apps, installed))
            return;
        var all = apps.Select(app => new Going(app, run.Has("--force") && app.Source == AppSource.Program)).ToList();
        foreach (var one in all)
        {
            one.Plan = await Engine.PlanAsync(one.App, run.Stop);
            if (one.Plan.Refused is { } refused)
                Trouble(one, $"It stays. {refused}");
        }

        var going = all.Where(one => one.Problem is null).ToList();
        if (run.Has(Option.DryRun))
        {
            await ShowPlanAsync(all, installed);
            return;
        }

        if (going.Count > 0)
        {
            foreach (var one in going.Where(one => one.Plan!.AlsoRemoved.Count > 0))
                run.Note($"These go with {one.App.Name}, because they need it: {string.Join(", ", one.Plan!.AlsoRemoved)}");
            run.Confirm(going.Count == 1 ? $"Remove {$"{going[0].App.Name} {going[0].App.Version}".TrimEnd()}?" : $"Remove these {going.Count} apps: {string.Join(", ", going.Select(one => one.App.Name))}?");
            foreach (var one in going)
            {
                // An uninstaller that is ended in the middle leaves half an app. So Ctrl+C is only for the ones after it.
                if (run.Stop.IsCancellationRequested)
                    Trouble(one, "It was stopped before this one.");
                else
                    await UninstallAsync(one);
            }

            going.RemoveAll(one => one.Problem is not null);
        }

        if (going.Count > 0)
            await CleanAsync(going);
        if (run.Has(Option.Json))
            foreach (var one in all)
                Result(new { App = Shown(one.App), Removed = one.Entry?.AppRemoved ?? false, one.Problem, HistoryId = one.Entry?.Id, Items = one.Entry?.Items.Select(Shown) ?? [], NotSelected = one.Leftovers.Except(one.Chosen).Select(left => Shown(left, false)) }, "");
    }

    private async Task ShowPlanAsync(List<Going> all, IReadOnlyList<InstalledApp> installed)
    {
        foreach (var one in all)
        {
            if (one.Problem is null)
            {
                one.Leftovers = await Engine.FindLeftoversAsync(await Engine.RememberAsync(one.App, run.Stop), installed, run.Stop);
                one.Chosen = Choose(one.App, one.Force, one.Leftovers);
                Say(one.Itself ? $"{one.App.Name} would be removed{(UninstallEngine.IsItsFiles(one.App) || one.Force ? "" : " with its own uninstaller")}." : $"{one.App.Name} would stay.");
                if (one.Plan!.AlsoRemoved.Count > 0)
                    Say($"These would go too, because they need it: {string.Join(", ", one.Plan.AlsoRemoved)}");
                if (one.Leftovers.Count > 0)
                    Say("Then this, as far as the uninstaller leaves it. What has an x would be removed:");
                Show(one.Leftovers, one.Chosen, Say);
            }

            if (run.Has(Option.Json))
                Result(new { App = Shown(one.App), WouldBeRemoved = one.Problem is null && one.Itself, one.Problem, AlsoRemoved = one.Plan?.AlsoRemoved ?? [], Leftovers = one.Leftovers.Select(left => Shown(left, one.Chosen.Contains(left))) }, "");
        }

        run.Note("Nothing was changed.");
    }

    private async Task UninstallAsync(Going one)
    {
        var app = one.App;
        if (Engine.Running(app).Count > 0)
        {
            if (!Agrees($"{app.Name} is open. Close it?"))
            {
                Trouble(one, "It is still open.");
                return;
            }

            if (!await Engine.CloseAsync(app, end: false) && !(run.Has("--end") && await Engine.CloseAsync(app, end: true)))
            {
                Trouble(one, "It did not close. Close it yourself and try again, or end it with --end.");
                return;
            }
        }

        one.Footprint = await Engine.RememberAsync(app);
        if (one.Force)
            return;
        if (!UninstallEngine.IsItsFiles(app))
            run.Note($"Removing {app.Name}...");
        var outcome = await Engine.RemoveAsync(app, run.Has("--silent") || run.Has(Option.Yes));
        if (!outcome.Removed)
        {
            Trouble(one, outcome.Cancelled ? "It was canceled." : outcome.Message ?? $"It was not removed. Its uninstaller ended with code {outcome.ExitCode}.");
            return;
        }

        if (UninstallEngine.IsItsFiles(app))
            return;
        one.Entry = Engine.Begin(app);
        Say($"{app.Name} is removed.");
    }

    private async Task CleanAsync(List<Going> going)
    {
        var installed = await Engine.ListAsync();
        foreach (var one in going)
        {
            one.Leftovers = await Engine.FindLeftoversAsync(one.Footprint!, [.. installed.Where(app => going.TrueForAll(other => other.App.Id != app.Id) || app.Id == one.App.Id)]);
            one.Chosen = Choose(one.App, one.Force, one.Leftovers);
            if (going.Count > 1 && one.Leftovers.Count > 0)
                run.Note($"\n{one.App.Name}");
            Show(one.Leftovers, one.Chosen, run.Note);
        }

        foreach (var path in run.Values("--with").Concat(run.Values("--without")).Where(path => !going.Exists(one => one.Leftovers.Any(left => Is(left, path)))))
            run.Fail(path, "It is not among what belongs to the app.");
        int count = going.Sum(one => one.Chosen.Count);
        if (count > 0 && !Agrees($"Move the {(count == 1 ? "one" : count)} with an x to the {Commands.TrashName(Engine)}?"))
            going.ForEach(one => one.Chosen = []);

        foreach (var one in going.Where(one => !one.Itself && one.Chosen.Count == 0))
            Trouble(one, "It stays. Nothing was changed.");
        going.RemoveAll(one => one.Problem is not null);
        if (going.Count == 0)
            return;
        var entries = await Engine.CleanAsync([.. going.Select(one => new Cleaning(one.App, one.Chosen, one.Itself, one.Entry))], installed);
        for (int i = 0; i < going.Count; i++)
        {
            var (one, entry) = (going[i], entries[i]);
            one.Entry = entry;
            foreach (var item in entry.Items.Where(item => item.Error is not null))
                run.Fail(item.Path, "It is still there. " + item.Error);
            if (one.Chosen.Count > 0 && one.Itself && !entry.AppRemoved)
                Trouble(one, "It is still there.");
            else if (entry.Problem is { } problem)
                Trouble(one, "The history can't be written. " + problem);
            else if (entry.Items.Exists(item => item.Error is not null))
                one.Problem = "Not everything could be removed.";
            int gone = entry.Items.Count(item => item.Error is null);
            if (gone > 0)
                Say($"{Things(gone)} removed. To put back: {Commands.Program} undo {entry.Id}");
            else
                run.Note("Nothing else was removed.");
        }
    }

    // The history

    private List<HistoryEntry> Entries(IReadOnlyList<string> ids)
    {
        var entries = Engine.History.Load();
        return ids.Count == 0 ? [.. entries] : [.. ids.Select(id => entries.FirstOrDefault(entry => entry.Id == id) ?? throw new InvalidOperationException($"{id}: The history has no such removal."))];
    }

    public Task ShowHistory()
    {
        var entries = Entries(run.Words);
        foreach (var entry in entries)
        {
            var lines = new List<string> { $"{entry.Id}  {entry.AppName} {entry.Version}  {Things(entry.Items.Count(item => item.Error is null))}{(UninstallEngine.CanUndo(entry) ? "" : ", nothing to put back")}" };
            if (run.Words.Count > 0)
                lines.AddRange(entry.Items.Select(item => $"    {item.Path}  {(item.Error is { } error ? "Still there: " + error : item.Restored ? "put back" : UninstallEngine.CanUndo(item) ? "" : "can't be put back")}".TrimEnd()));
            Result(Shown(entry), string.Join(Environment.NewLine, lines));
        }

        if (entries.Count == 0)
            run.Note("Nothing was removed yet.");
        return Task.CompletedTask;
    }

    public async Task UndoAsync()
    {
        var entry = run.Words.Count > 0 ? Entries(run.Words)[0] : Entries([]).Find(UninstallEngine.CanUndo);
        if (entry is null || !UninstallEngine.CanUndo(entry))
            throw new InvalidOperationException("There is nothing to put back.");
        run.Confirm($"Put back what was removed with {entry.AppName}?");
        foreach (var one in await Engine.UndoAsync(entry))
            run.Fail(one.Path, "It was not put back. " + one.Error);
        int back = entry.Items.Count(item => item.Restored);
        Result(Shown(entry), back == 1 ? "1 thing is back." : $"{back} things are back.");
    }

    public Task Forget()
    {
        var entries = Entries(run.Words);
        run.Confirm($"Forget {string.Join(", ", entries.Select(entry => entry.AppName))}? OddUninstaller can't put it back after that.");
        entries.ForEach(Engine.History.Forget);
        run.Note(entries.Count == 1 ? "1 removal is forgotten." : $"{entries.Count} removals are forgotten.");
        return Task.CompletedTask;
    }

    // Everything else

    public Task Settings()
    {
        var settings = host.Settings();
        if (run.Words.Count == 0)
        {
            foreach (var one in settings)
                Result(Shown(one), $"{one.Name,-12}{one.Read(),-8}{one.About} ({string.Join(", ", one.Values)})");
            return Task.CompletedTask;
        }

        var setting = settings.FirstOrDefault(one => one.Name.Equals(run.Words[0], StringComparison.OrdinalIgnoreCase))
            ?? throw new Mistake($"There is no setting \"{run.Words[0]}\". There are {string.Join(", ", settings.Select(one => one.Name))}.");
        if (run.Words.Count > 1 && !setting.Write(run.Words[1].ToLowerInvariant()))
            throw new Mistake($"{setting.Name} can be {string.Join(", ", setting.Values.SkipLast(1))} or {setting.Values[^1]}, not \"{run.Words[1]}\".");
        Result(Shown(setting), setting.Read());
        return Task.CompletedTask;
    }

    private static object Shown(CommandSetting setting) => new { setting.Name, Value = setting.Read(), setting.Values, setting.About };

    public async Task UpdateAsync()
    {
        if (host.Update is null)
            throw new InvalidOperationException("This copy can't update itself.");
        run.Out.WriteLine(await host.Update(run.Has("--check"), run.Stop));
    }

    public async Task NewsAsync() => run.Out.WriteLine(host.News is not null && await host.News(run.Stop) is { Length: > 0 } news ? news
        : throw new InvalidOperationException($"There is no news of version {host.Version}. All versions are at {host.Website}downloads/"));

    public Task Open()
    {
        string? path = run.Words.Count > 0 ? run.Words[0] : null;
        if (path is not null && !Files.Exists(path))
            throw new InvalidOperationException($"{path}: There is no such file or folder.");
        if (host.Open is null)
            throw new InvalidOperationException("This copy has no window.");
        host.Open(path is null ? null : Path.GetFullPath(path));
        return Task.CompletedTask;
    }

    public Task About()
    {
        const string source = "https://github.com/jasperdevs/odd-uninstaller", discord = "https://discord.gg/SbqR2C2wBC", license = "GPL-3.0";
        Result(new { host.Version, host.DataFolder, host.Website, Source = source, Discord = discord, License = license },
            $"OddUninstaller {host.Version}\nFree and open source uninstaller\n\nData folder  {host.DataFolder}\nWebsite      {host.Website}\nGitHub       {source}\nDiscord      {discord}\nLicense      {license}");
        return Task.CompletedTask;
    }
}
