using System.Globalization;
using System.IO.Enumeration;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OddUninstaller.Engine;

/// <summary>
/// Everything the window does, without a window. It shows what it would do and asks before it changes anything. With
/// --yes it doesn't ask, and then it only takes what is certain. A script is never made to wait for an answer.
/// docs-internal/COMMANDS.md lists what each part of the window is called here.
/// </summary>
public sealed class CommandLine
{
    private const int Done = 0, Problem = 1, Wrong = 2, SaidNo = 3, Stopped = 130;

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping, Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) } };
    private static readonly string[] AlsoCommands = ["--help", "-h", "/?", "--version", "-v"];

    private readonly UninstallEngine _engine;
    private readonly TextWriter _output, _problems;
    private readonly TextReader _input;
    private readonly CommandHost _host;
    private readonly HashSet<string> _options = new(StringComparer.Ordinal);
    private readonly List<string> _with = [], _without = [];
    private string? _sort, _from;

    private CommandLine(UninstallEngine engine, TextWriter output, TextWriter problems, TextReader input, CommandHost host) =>
        (_engine, _output, _problems, _input, _host) = (engine, output, problems, input, host);

    public static bool IsCommand(string[] arguments) => arguments.Length > 0 && (CommandHelp.Find(arguments[0]) is not null || AlsoCommands.Contains(arguments[0], StringComparer.OrdinalIgnoreCase));

    /// <returns>0 when it worked, 1 when something did not, 2 when the command is wrong, 3 when somebody said no, 130 after Ctrl+C.</returns>
    public static Task<int> RunAsync(string[] arguments, UninstallEngine engine, TextWriter output, TextWriter problems, TextReader input, CommandHost? host = null) =>
        new CommandLine(engine, output, problems, input, host ?? new CommandHost()).RunAsync(arguments);

    private bool Has(string option) => _options.Contains(option);

    private void Say(string text)
    {
        if (!Has("--quiet") && !Has("--json"))
            _output.WriteLine(text);
    }

    private void Write(object value) => _output.WriteLine(JsonSerializer.Serialize(value, Json));

    private int Fail(string text, int code = Problem)
    {
        _problems.WriteLine(text);
        return code;
    }

    private async Task<int> RunAsync(string[] arguments)
    {
        string first = arguments.Length > 0 ? arguments[0].ToLowerInvariant() : "help";
        if (first is "--version" or "-v")
        {
            _output.WriteLine(_host.Version);
            return Done;
        }

        if (first is "--help" or "-h" or "/?")
            first = "help";
        if (CommandHelp.Find(first) is not { } command)
            return Fail($"There is no command {arguments[0]}. {CommandHelp.Program} help lists them all.", Wrong);
        var words = new List<string>();
        if (Read(command, arguments.Skip(1).ToList(), words) is { } wrong)
            return Fail($"{wrong} {CommandHelp.Program} help {command.Name} shows how it works.", Wrong);
        if (Has("--help"))
        {
            _output.WriteLine(CommandHelp.One(command));
            return Done;
        }

        try
        {
            return command.Name switch
            {
                "list" => await ListAsync(string.Join(' ', words)),
                "leftovers" => await LeftoversAsync(words),
                "remove" => await RemoveAsync(words),
                "history" => ShowHistory(words),
                "undo" => await UndoAsync(words),
                "forget" => Forget(words),
                "settings" => Settings(words),
                "update" => _host.Update is { } update ? await update(Has("--check"), _output) : Fail("This copy can't update itself."),
                "news" => await NewsAsync(),
                "open" => Open(words),
                "about" => About(),
                "completions" => Completions(words),
                _ => Help(words),
            };
        }
        catch (OperationCanceledException) when (_host.Stop.IsCancellationRequested)
        {
            return Fail("Stopped.", Stopped);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return Fail(ex.Message);
        }
    }

    /// <summary>Sorts out what was typed. Says what is wrong with it, or nothing.</summary>
    private string? Read(Command command, List<string> typed, List<string> words)
    {
        bool onlyWords = false;
        for (int i = 0; i < typed.Count; i++)
        {
            string word = typed[i];
            if (onlyWords || !word.StartsWith("--", StringComparison.Ordinal))
            {
                if (word is "-h")
                    _options.Add("--help");
                else if (word is "-y" && command.Options.Contains("--yes"))
                    _options.Add("--yes");
                else
                    words.Add(word);
                continue;
            }

            if (word == "--")
            {
                onlyWords = true;
                continue;
            }

            string? value = null;
            if (word.IndexOf('=') is > 0 and var at)
                (word, value) = (word[..at], word[(at + 1)..]);
            word = word.ToLowerInvariant();
            if (command.Options.Append("--help").FirstOrDefault(option => option.Split(' ')[0] == word) is not { } known)
                return $"{command.Name} has no option {word}.";
            if (!known.Contains(' '))
            {
                if (value is not null)
                    return $"{word} takes no value.";
                _options.Add(word);
                continue;
            }

            if (value is null && ++i < typed.Count)
                value = typed[i];
            if (string.IsNullOrWhiteSpace(value))
                return $"{word} needs a value behind it.";
            switch (word)
            {
                case "--with": _with.Add(value); break;
                case "--without": _without.Add(value); break;
                case "--sort": _sort = value.ToLowerInvariant(); break;
                case "--from": _from = value; break;
            }
        }

        return null;
    }

    // Which apps

    public static string Size(long? bytes) => bytes switch
    {
        null => "",
        < 1000 => bytes + " B",
        < 1000 * 1000 => (bytes.Value / 1024d).ToString("0", CultureInfo.InvariantCulture) + " KB",
        < 1000L * 1000 * 1000 => (bytes.Value / 1048576d).ToString("0.#", CultureInfo.InvariantCulture) + " MB",
        _ => (bytes.Value / 1073741824d).ToString("0.##", CultureInfo.InvariantCulture) + " GB",
    };

    private static string Cut(string text, int length) => text.Length > length ? text[..(length - 1)] + "…" : text.PadRight(length);

    private static string Day(DateTime? when) => when?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "";

    private static object Shown(InstalledApp app) => new { app.Id, app.Name, app.Version, app.Publisher, app.Source, app.SizeBytes, app.InstalledOn, app.LastUsed, app.Location, CanBeRemoved = !app.IsProtected, app.ProtectedBecause };

    private static object Shown(Leftover leftover, bool selected) => new { leftover.Path, leftover.Kind, leftover.SizeBytes, Certainty = leftover.Confidence, leftover.Reason, leftover.NeedsAdmin, Selected = selected };

    private static object Shown(RemovedItem item) => new { item.Path, item.Kind, Removed = item.Error is null, item.Error, item.Restored, CanBePutBack = UninstallEngine.CanUndo(item) };

    private static object Shown(HistoryEntry entry) => new { entry.Id, App = entry.AppName, entry.Version, entry.Source, RemovedAt = entry.When, entry.AppRemoved, CanBePutBack = UninstallEngine.CanUndo(entry), Items = entry.Items.Select(Shown) };

    private async Task<int> ListAsync(string text)
    {
        string[] orders = ["name", "size", "installed", "used"];
        if (_sort is not null && !orders.Contains(_sort))
            return Fail($"--sort is one of {string.Join(", ", orders)}.", Wrong);
        AppSource source = default;
        if (_from is not null && (int.TryParse(_from, out _) || !Enum.TryParse(_from.Replace("-", ""), ignoreCase: true, out source)))
            return Fail($"--from is one of {string.Join(", ", Enum.GetNames<AppSource>().Select(name => name.ToLowerInvariant()))}.", Wrong);
        IEnumerable<InstalledApp> found = (await _engine.ListAsync(_host.Stop)).Where(app =>
            (_from is null || app.Source == source) &&
            (text.Length == 0 || app.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase) || app.Publisher?.Contains(text, StringComparison.CurrentCultureIgnoreCase) == true));
        if (Has("--sizes"))
        {
            var measured = found.ToArray();
            await Parallel.ForEachAsync(Enumerable.Range(0, measured.Length).Where(i => measured[i].SizeBytes is null), new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = _host.Stop },
                async (i, stop) => measured[i] = measured[i] with { SizeBytes = await _engine.MeasureAsync(measured[i], stop) });
            found = measured;
        }

        var apps = (_sort switch
        {
            "size" => found.OrderByDescending(app => app.SizeBytes ?? -1),
            "installed" => found.OrderByDescending(app => app.InstalledOn ?? DateTime.MinValue),
            "used" => found.OrderByDescending(app => app.LastUsed ?? DateTime.MinValue),
            _ => found,
        }).ToList();
        if (Has("--json"))
        {
            Write(apps.Select(Shown));
            return Done;
        }

        int wide = Math.Clamp(apps.Select(app => app.Name.Length).DefaultIfEmpty(0).Max(), 10, 44);
        foreach (var app in apps)
            _output.WriteLine($"{Cut(app.Name, wide)}  {Cut(app.Version ?? "", 16)}  {Size(app.SizeBytes),9}  {Day(app.InstalledOn),-10}  {app.Source.ToString().ToLowerInvariant()}{(app.IsProtected ? ", stays" : "")}".TrimEnd());
        if (_host.CanAsk)
            _problems.WriteLine(apps.Count == 1 ? "1 app" : $"{apps.Count} apps"); // for a person, not for what reads the list
        return Done;
    }

    /// <summary>
    /// The apps that are meant: by name or id, by path, or by a pattern. A name that is only the beginning of one app is a
    /// guess, so somebody has to say yes to it. Null when one of them isn't there or isn't clear.
    /// </summary>
    private async Task<(List<InstalledApp> Apps, IReadOnlyList<InstalledApp> Installed, int Code)> FindAsync(IReadOnlyList<string> names)
    {
        if (names.Contains("-"))
        {
            var piped = new List<string>();
            while (await _input.ReadLineAsync(_host.Stop) is { } line)
                if (line.Trim() is { Length: > 0 } name)
                    piped.Add(name);
            names = [.. names.Where(name => name != "-"), .. piped];
        }

        if (names.Count == 0)
            return ([], [], Fail("Which app? Give its name behind the command.", Wrong));
        var installed = await _engine.ListAsync(_host.Stop);
        List<InstalledApp> Called(string name) => [.. installed.Where(app => app.Id.Equals(name, StringComparison.OrdinalIgnoreCase) || app.Name.Equals(name, StringComparison.OrdinalIgnoreCase) || app.SystemName?.Equals(name, StringComparison.OrdinalIgnoreCase) == true)];
        // Somebody who leaves out the quotes: remove Kiln Editor.
        if (names.Count > 1 && Called(string.Join(' ', names)).Count == 1 && !names.All(name => Called(name).Count > 0))
            names = [string.Join(' ', names)];

        var apps = new List<InstalledApp>();
        foreach (var name in names)
        {
            // A folder in front of somebody can have the name of an app. It is only meant when it is written as a path.
            if (name.IndexOfAny(['/', '\\']) >= 0 && Files.Exists(name) && _engine.FromPath(Path.GetFullPath(name), installed) is { } dropped)
            {
                apps.Add(dropped);
                continue;
            }

            var found = Called(name);
            if (found.Count == 0 && name.IndexOfAny(['*', '?']) >= 0)
            {
                if (name.Count(char.IsLetterOrDigit) < 3)
                    return ([], installed, Fail($"{name} could be too many apps. Write at least 3 letters of the name.", Wrong));
                found = [.. installed.Where(app => !app.IsProtected && FileSystemName.MatchesSimpleExpression(name, app.Name))];
                if (found.Count == 0)
                    return ([], installed, Fail($"No app is called like {name}."));
                apps.AddRange(found);
                continue;
            }

            // "PuTTY" is what everybody calls "PuTTY release 0.83 (64-bit)", so that is no guess.
            if (found.Count == 0)
                found = [.. installed.Where(app => Names.WithoutVersion(app.Name).Equals(name, StringComparison.OrdinalIgnoreCase))];
            bool guessed = found.Count == 0;
            if (guessed)
                found = [.. installed.Where(app => app.Name.StartsWith(name, StringComparison.CurrentCultureIgnoreCase))];
            if (found.Count == 1 && guessed && (Has("--yes") || !_host.CanAsk))
                return ([], installed, Fail($"No app is called {name}. Did you mean {found[0].Name}?"));
            if (found.Count != 1)
                return ([], installed, Fail(found.Count == 0 ? $"No app is called {name}." : $"Several apps are called {name}. Use one of these instead:\n" + string.Join('\n', found.Select(app => $"  {app.Id}  ({app.Name} {app.Version})"))));
            apps.Add(found[0]);
        }

        return ([.. apps.DistinctBy(app => app.Id)], installed, Done);
    }

    // What belongs to them

    private void Show(IReadOnlyList<Leftover> leftovers, IReadOnlyList<Leftover> chosen)
    {
        foreach (var leftover in leftovers)
        {
            Say($"[{(chosen.Contains(leftover) ? "x" : " ")}] {leftover.Path}  {Size(leftover.SizeBytes)}".TrimEnd());
            Say($"    {leftover.Reason}");
        }
    }

    private static string Belongs(InstalledApp app, int count) => $"{(count == 0 ? "Nothing was found that belongs" : count == 1 ? "1 thing belongs" : $"{count} things belong")} to {app.Name}.";

    private async Task<int> LeftoversAsync(IReadOnlyList<string> names)
    {
        var (apps, installed, code) = await FindAsync(names);
        var all = new List<object>();
        foreach (var app in apps)
        {
            var leftovers = await _engine.FindLeftoversAsync(await _engine.RememberAsync(app, _host.Stop), installed, _host.Stop);
            var sure = leftovers.Where(one => one.Confidence == Confidence.Sure).ToList();
            Show(leftovers, sure);
            Say($"\n{Belongs(app, leftovers.Count)} Nothing was changed.");
            all.Add(new { App = Shown(app), Leftovers = leftovers.Select(one => Shown(one, sure.Contains(one))) });
        }

        if (code == Done && Has("--json"))
            Write(all);
        return code;
    }

    /// <summary>What goes: what is certain, and what was named. Says which of the named ones are not there.</summary>
    private List<Leftover> Choose(InstalledApp app, bool force, IReadOnlyList<Leftover> found)
    {
        static bool Is(Leftover one, string path) => one.Path.Equals(path, StringComparison.OrdinalIgnoreCase) || one.Path.Equals(Path.TrimEndingDirectorySeparator(path), StringComparison.OrdinalIgnoreCase);
        var ticked = UninstallEngine.Ticked(app, force, found);
        bool itsFiles = UninstallEngine.IsItsFiles(app);
        return [.. found.Where(one => !_without.Exists(path => Is(one, path)) && (_with.Exists(path => Is(one, path)) || ticked.Contains(one) && (!Has("--keep") || itsFiles && one.Path == app.Location)))];
    }

    /// <summary>Null when nobody can answer.</summary>
    private async Task<bool?> AskAsync(string question)
    {
        if (Has("--yes"))
            return true;
        if (!_host.CanAsk || Has("--json"))
        {
            _problems.WriteLine(question + " Nobody can answer here. Add --yes if you are sure, or --dry-run to see what would happen.");
            return null;
        }

        await _problems.WriteAsync(question + " [y/N] ");
        await _problems.FlushAsync();
        return (await _input.ReadLineAsync(_host.Stop))?.Trim().ToLowerInvariant() is "y" or "yes";
    }

    private sealed class Going(InstalledApp app)
    {
        public InstalledApp App { get; } = app;
        public RemovalPlan? Plan { get; set; }
        public Footprint? Footprint { get; set; }
        public bool Force { get; set; }
        public bool Uninstalled { get; set; }
        public HistoryEntry? Entry { get; set; }
        public IReadOnlyList<Leftover> Leftovers { get; set; } = [];
        public List<Leftover> Chosen { get; set; } = [];
        public string? Problem { get; set; }
        /// <summary>Whether the app itself goes, and not only what belongs to it.</summary>
        public bool Itself => !UninstallEngine.IsItsFiles(App) && !Force || Chosen.Exists(one => one.Path == App.Location) || App.Location is null && Chosen.Exists(one => one.Path == App.RegistryKey);
    }

    private async Task<int> RemoveAsync(IReadOnlyList<string> names)
    {
        var (apps, installed, code) = await FindAsync(names);
        if (code != Done)
            return code;
        var all = apps.Select(app => new Going(app) { Force = Has("--force") && app.Source == AppSource.Program }).ToList();
        foreach (var one in all)
        {
            one.Plan = await _engine.PlanAsync(one.App, _host.Stop);
            if (one.Plan.Refused is { } refused)
                Trouble(one, $"{one.App.Name} stays. {refused}");
        }

        var going = all.Where(one => one.Problem is null).ToList();
        if (Has("--dry-run"))
            return await ShowPlanAsync(all, installed);
        if (going.Count > 0)
        {
            foreach (var one in going.Where(one => one.Plan!.AlsoRemoved.Count > 0))
                _problems.WriteLine($"These go with {one.App.Name}, because they need it: {string.Join(", ", one.Plan!.AlsoRemoved)}");
            var answer = await AskAsync(going.Count == 1 ? $"Remove {going[0].App.Name} {going[0].App.Version}?".Replace(" ?", "?", StringComparison.Ordinal) : $"Remove these {going.Count} apps: {string.Join(", ", going.Select(one => one.App.Name))}?");
            if (answer is not true)
                return answer is null ? Wrong : SaidNo;
            foreach (var one in going)
            {
                // An uninstaller that is ended in the middle leaves half an app. So Ctrl+C is only for the ones after it.
                if (_host.Stop.IsCancellationRequested)
                    one.Problem = "It was stopped before.";
                else
                    await UninstallAsync(one);
            }

            going.RemoveAll(one => one.Problem is not null);
        }

        if (going.Count > 0)
            await CleanAsync(going);
        if (Has("--json"))
            Write(all.Select(one => new { App = Shown(one.App), Removed = one.Entry?.AppRemoved ?? false, one.Problem, HistoryId = one.Entry?.Id, Items = one.Entry?.Items.Select(Shown) ?? [], NotSelected = one.Leftovers.Except(one.Chosen).Select(left => Shown(left, false)) }));
        return _host.Stop.IsCancellationRequested ? Stopped : all.All(one => one.Problem is null) ? Done : all.Count == 1 && all[0].Problem == Cancelled ? SaidNo : Problem;
    }

    private const string Cancelled = "It was canceled.";

    private void Trouble(Going one, string problem)
    {
        one.Problem = problem;
        _problems.WriteLine(problem);
    }

    private async Task<int> ShowPlanAsync(List<Going> all, IReadOnlyList<InstalledApp> installed)
    {
        foreach (var one in all.Where(one => one.Problem is null))
        {
            one.Leftovers = await _engine.FindLeftoversAsync(await _engine.RememberAsync(one.App, _host.Stop), installed, _host.Stop);
            one.Chosen = Choose(one.App, one.Force, one.Leftovers);
            Say(one.Itself ? $"{one.App.Name} would be removed{(UninstallEngine.IsItsFiles(one.App) || one.Force ? "" : " with its own uninstaller")}." : $"{one.App.Name} would stay.");
            if (one.Plan!.AlsoRemoved.Count > 0)
                Say($"These would go too, because they need it: {string.Join(", ", one.Plan.AlsoRemoved)}");
            if (one.Leftovers.Count > 0)
                Say("Then this, as far as the uninstaller leaves it. What has an x would be removed:");
            Show(one.Leftovers, one.Chosen);
            Say("");
        }

        Say("Nothing was changed.");
        if (Has("--json"))
            Write(all.Select(one => new { App = Shown(one.App), WouldBeRemoved = one.Problem is null && one.Itself, one.Problem, AlsoRemoved = one.Plan?.AlsoRemoved ?? [], Leftovers = one.Leftovers.Select(left => Shown(left, one.Chosen.Contains(left))) }));
        return all.All(one => one.Problem is null) ? Done : Problem;
    }

    private async Task UninstallAsync(Going one)
    {
        var app = one.App;
        if (_engine.Running(app).Count > 0)
        {
            if (await AskAsync($"{app.Name} is open. Close it?") is not true)
            {
                Trouble(one, $"{app.Name} is still open.");
                return;
            }

            if (!await _engine.CloseAsync(app, end: false) && !(Has("--end") && await _engine.CloseAsync(app, end: true)))
            {
                Trouble(one, $"{app.Name} did not close. Close it yourself and try again, or end it with --end.");
                return;
            }
        }

        one.Footprint = await _engine.RememberAsync(app);
        if (one.Force)
            return;
        if (!UninstallEngine.IsItsFiles(app) && !Has("--quiet"))
            _problems.WriteLine($"Removing {app.Name}...");
        var outcome = await _engine.RemoveAsync(app, Has("--silent") || Has("--yes"));
        if (!outcome.Removed)
        {
            Trouble(one, outcome.Cancelled ? Cancelled : outcome.Message ?? $"{app.Name} was not removed. Its uninstaller ended with code {outcome.ExitCode}.");
            return;
        }

        one.Uninstalled = true;
        if (UninstallEngine.IsItsFiles(app))
            return;
        one.Entry = _engine.Begin(app);
        Say($"{app.Name} is removed.");
    }

    private async Task CleanAsync(List<Going> going)
    {
        var installed = await _engine.ListAsync();
        foreach (var one in going)
        {
            one.Leftovers = await _engine.FindLeftoversAsync(one.Footprint!, [.. installed.Where(app => going.TrueForAll(other => other.App.Id != app.Id) || app.Id == one.App.Id)]);
            one.Chosen = Choose(one.App, one.Force, one.Leftovers);
            if (going.Count > 1 && one.Leftovers.Count > 0)
                Say($"\n{one.App.Name}");
            Show(one.Leftovers, one.Chosen);
        }

        foreach (var path in _with.Concat(_without).Where(path => !going.Exists(one => one.Leftovers.Any(left => left.Path.Equals(Path.TrimEndingDirectorySeparator(path), StringComparison.OrdinalIgnoreCase)))))
            _problems.WriteLine($"Not found among them: {path}");
        int count = going.Sum(one => one.Chosen.Count);
        if (count > 0 && await AskAsync($"Move the {(count == 1 ? "one" : count)} with an x to the {TrashName(_engine)}?") is not true)
            going.ForEach(one => one.Chosen = []);

        foreach (var one in going.Where(one => !one.Itself && one.Chosen.Count == 0))
            Trouble(one, $"{one.App.Name} stays. Nothing was changed.");
        going.RemoveAll(one => one.Problem is not null);
        if (going.Count == 0)
            return;
        var entries = await _engine.CleanAsync([.. going.Select(one => new Cleaning(one.App, one.Chosen, one.Itself, one.Entry))], installed);
        for (int i = 0; i < going.Count; i++)
        {
            var (one, entry) = (going[i], entries[i]);
            one.Entry = entry;
            foreach (var item in entry.Items.Where(item => item.Error is not null))
                _problems.WriteLine($"Still there: {item.Path}\n    {item.Error}");
            if (one.Chosen.Count > 0 && one.Itself && !entry.AppRemoved)
                Trouble(one, $"{one.App.Name} is still there.");
            else if (entry.Items.Exists(item => item.Error is not null))
                one.Problem = "Not everything could be removed.";
            else if (entry.Problem is { } problem)
                Trouble(one, "The history can't be written. " + problem);
            int gone = entry.Items.Count(item => item.Error is null);
            Say(gone > 0 ? $"{Things(gone)} removed. To put back: {CommandHelp.Program} undo {entry.Id}" : "Nothing else was removed.");
        }
    }

    private static string Things(int count) => count == 1 ? "1 thing" : $"{count} things";

    public static string TrashName(UninstallEngine engine) => engine.Computer.Kind == SystemKind.Windows ? "Recycle Bin" : "Trash";

    // The history

    private int ShowHistory(IReadOnlyList<string> ids)
    {
        var entries = _engine.History.Load();
        if (ids.Count > 0)
        {
            if (ids.FirstOrDefault(id => entries.All(entry => entry.Id != id)) is { } missing)
                return Fail($"The history has no {missing}.");
            entries = [.. entries.Where(entry => ids.Contains(entry.Id))];
        }

        if (Has("--json"))
        {
            Write(entries.Select(Shown));
            return Done;
        }

        foreach (var entry in entries)
        {
            _output.WriteLine($"{entry.Id}  {entry.AppName} {entry.Version}  {Things(entry.Items.Count(item => item.Error is null))}{(UninstallEngine.CanUndo(entry) ? "" : ", nothing to put back")}");
            if (ids.Count > 0)
                foreach (var item in entry.Items)
                    _output.WriteLine($"    {item.Path}  {(item.Error is { } error ? "Still there: " + error : item.Restored ? "put back" : UninstallEngine.CanUndo(item) ? "" : "can't be put back")}".TrimEnd());
        }

        if (entries.Count == 0)
            _problems.WriteLine("Nothing was removed yet.");
        return Done;
    }

    private async Task<int> UndoAsync(IReadOnlyList<string> ids)
    {
        if (ids.Count > 1)
            return Fail("Give one id at a time.", Wrong);
        var entry = _engine.History.Load().FirstOrDefault(entry => ids.Count > 0 ? entry.Id == ids[0] : UninstallEngine.CanUndo(entry));
        if (entry is null || !UninstallEngine.CanUndo(entry))
            return Fail("There is nothing to put back.");
        if (await AskAsync($"Put back what was removed with {entry.AppName}?") is var answer && answer is not true)
            return answer is null ? Wrong : SaidNo;
        var failed = await _engine.UndoAsync(entry);
        foreach (var one in failed)
            _problems.WriteLine($"Not put back: {one.Path}\n    {one.Error}");
        int back = entry.Items.Count(item => item.Restored);
        Say(back == 1 ? "1 thing is back." : $"{back} things are back.");
        if (Has("--json"))
            Write(Shown(entry));
        return failed.Count > 0 ? Problem : Done;
    }

    private int Forget(IReadOnlyList<string> ids)
    {
        if (ids.Count == 0)
            return Fail($"Which one? {CommandHelp.Program} history shows the ids.", Wrong);
        var entries = _engine.History.Load();
        if (ids.FirstOrDefault(id => entries.All(entry => entry.Id != id)) is { } missing)
            return Fail($"The history has no {missing}.");
        var chosen = entries.Where(entry => ids.Contains(entry.Id)).ToList();
        if (AskAsync($"Forget {string.Join(", ", chosen.Select(entry => entry.AppName))}? {CommandHelp.Program} can't put it back after that.").GetAwaiter().GetResult() is var answer && answer is not true)
            return answer is null ? Wrong : SaidNo;
        chosen.ForEach(_engine.History.Forget);
        Say(chosen.Count == 1 ? "1 removal is forgotten." : $"{chosen.Count} removals are forgotten.");
        return Done;
    }

    // Everything else

    private int Settings(IReadOnlyList<string> words)
    {
        var settings = _host.Settings();
        if (words.Count == 0)
        {
            if (Has("--json"))
                Write(settings.ToDictionary(one => one.Name, one => one.Read()));
            else
                foreach (var one in settings)
                    _output.WriteLine($"{one.Name.PadRight(12)}{one.Read().PadRight(12)}{one.About}{(one.Values.Count > 0 ? $" ({string.Join(", ", one.Values)})" : "")}");
            return Done;
        }

        if (settings.FirstOrDefault(one => one.Name.Equals(words[0], StringComparison.OrdinalIgnoreCase)) is not { } setting)
            return Fail($"There is no setting {words[0]}. There are {string.Join(", ", settings.Select(one => one.Name))}.", Wrong);
        if (words.Count > 2 || words.Count == 2 && !setting.Write(words[1].ToLowerInvariant()))
            return Fail($"{setting.Name} is one of {string.Join(", ", setting.Values)}.", Wrong);
        if (Has("--json"))
            Write(new Dictionary<string, string> { [setting.Name] = setting.Read() });
        else
            _output.WriteLine(setting.Read());
        return Done;
    }

    private async Task<int> NewsAsync()
    {
        if (_host.News is null || await _host.News(_host.Stop) is not { Length: > 0 } news)
            return Fail($"There is no news of version {_host.Version}. All versions are at {_host.Website}downloads/");
        _output.WriteLine(news);
        return Done;
    }

    private int Open(IReadOnlyList<string> words)
    {
        if (words.Count > 1)
            return Fail("Give one path at a time.", Wrong);
        if (words.Count == 1 && !Files.Exists(words[0]))
            return Fail($"There is nothing at {words[0]}.");
        if (_host.Open is null)
            return Fail("This copy has no window.");
        _host.Open(words.Count == 1 ? Path.GetFullPath(words[0]) : null);
        return Done;
    }

    private int About()
    {
        const string source = "https://github.com/jasperdevs/odd-uninstaller", discord = "https://discord.gg/SbqR2C2wBC", license = "GPL-3.0";
        if (Has("--json"))
            Write(new { _host.Version, _host.DataFolder, _host.Website, Source = source, Discord = discord, License = license });
        else
            _output.WriteLine($"OddUninstaller {_host.Version}\nFree and open source uninstaller\n\nData folder  {_host.DataFolder}\nWebsite      {_host.Website}\nGitHub       {source}\nDiscord      {discord}\nLicense      {license}");
        return Done;
    }

    private int Completions(IReadOnlyList<string> words)
    {
        if (words.Count != 1 || CommandHelp.Completions(words[0]) is not { } script)
            return Fail("For which shell? There are powershell, bash, zsh, and fish.", Wrong);
        _output.WriteLine(script);
        return Done;
    }

    private int Help(IReadOnlyList<string> words)
    {
        if (words.Count == 0)
            _output.WriteLine(CommandHelp.All());
        else if (CommandHelp.Find(words[0]) is { } command)
            _output.WriteLine(CommandHelp.One(command));
        else
            return Fail($"There is no command {words[0]}. {CommandHelp.Program} help lists them all.", Wrong);
        return Done;
    }
}
