using System.Diagnostics;
using OddUninstaller.Engine.Linux;
using OddUninstaller.Engine.Mac;
using OddUninstaller.Engine.Windows;

namespace OddUninstaller.Engine;

/// <summary>
/// The whole job from the list to the undo. The window and the command line call this and nothing below it.
/// </summary>
public sealed class UninstallEngine
{
    private readonly Computer _computer;
    private readonly IStoreApps? _store;
    private readonly IElevation _elevation;
    private readonly IAppSource _source;
    private readonly MacApps? _mac;
    private readonly LinuxApps? _linux;

    public UninstallEngine(Computer computer, IStoreApps? store = null, IElevation? elevation = null)
    {
        _computer = computer;
        _store = store;
        _elevation = elevation ?? (computer.Kind switch { SystemKind.Windows => new WindowsElevation(), SystemKind.Mac => new MacElevation(computer), _ => new LinuxElevation(computer) });
        _source = computer.Kind switch
        {
            SystemKind.Windows => new WindowsApps(computer, store),
            SystemKind.Mac => _mac = new MacApps(computer),
            _ => _linux = new LinuxApps(computer),
        };
        History = new History(computer.Paths.Data);
    }

    public History History { get; }
    public Computer Computer => _computer;

    /// <summary>Everything that is installed, by name.</summary>
    public async Task<IReadOnlyList<InstalledApp>> ListAsync(CancellationToken stop = default)
    {
        var apps = await _source.ListAsync(stop).ConfigureAwait(false);
        return [.. apps.Select(NotItself).OrderBy(app => app.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(app => app.Version)];
    }

    private static InstalledApp NotItself(InstalledApp app) =>
        app.ProtectedBecause is null && Names.AppKey(app.Name) == "odduninstaller" ? app with { ProtectedBecause = "You are using it right now." } : app;

    /// <summary>The size of an app that the system does not know, by adding up its files.</summary>
    public Task<long?> MeasureAsync(InstalledApp app, CancellationToken stop) => app.Location is null ? Task.FromResult<long?>(null) : Task.Run(() => Files.Size(app.Location, stop), stop);

    /// <summary>
    /// An app that somebody dropped on the window: a .app, an AppImage, a program, or a folder with one in it. Null when
    /// it is not one.
    /// </summary>
    public InstalledApp? FromPath(string path, IReadOnlyList<InstalledApp> installed)
    {
        path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        if (_computer.Kind == SystemKind.Windows && path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
            path = ShortcutFile.Target(path) ?? path;
        // An app can be inside of the folder of another one, like a game in that of Steam. The innermost one is meant.
        if (installed.Where(app => app.Location is { } place && (_computer.Protection.IsSame(place, path) || app.Source != AppSource.AppImage && _computer.Protection.IsInside(path, place)))
            .MaxBy(app => Path.TrimEndingDirectorySeparator(app.Location!).Length) is { } known)
            return known;
        switch (_computer.Kind)
        {
            case SystemKind.Mac:
                return path.EndsWith(".app", StringComparison.OrdinalIgnoreCase) && Directory.Exists(path) && _computer.Protection.Refuse(path) is null ? _mac!.Read(path) : null;
            case SystemKind.Linux:
                return path.EndsWith(".AppImage", StringComparison.OrdinalIgnoreCase) && File.Exists(path) ? LinuxApps.ReadAppImage(path) : null;
        }

        string? folder = File.Exists(path) && path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? Path.GetDirectoryName(path) : Directory.Exists(path) ? path : null;
        if (folder is null || Files.IsLink(folder) || _computer.Protection.Refuse(folder) is not null || _computer.Protection.RefuseBecauseOf(folder, Others(new InstalledApp { Id = "", Name = Path.GetFileName(folder), Source = AppSource.Portable }, installed)) is not null)
            return null;
        var programs = WindowsApps.ProgramsIn(folder);
        if (programs.Count == 0)
            return null;
        string main = File.Exists(path) ? path : Files.FilesIn(folder).Where(file => file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)).MaxBy(file => new FileInfo(file).Length) ?? "";
        FileVersionInfo? info = null;
        try { info = main.Length > 0 ? FileVersionInfo.GetVersionInfo(main) : null; } catch (IOException) { }
        return new InstalledApp
        {
            Id = "portable:" + folder,
            // Without a name of its own, it has that of its file. The folder may be one for downloads.
            Name = info?.ProductName?.Trim() is { Length: > 0 } product ? product : main.Length == 0 || Names.Same(Path.GetFileNameWithoutExtension(main), Path.GetFileName(folder)) ? Path.GetFileName(folder) : Path.GetFileNameWithoutExtension(main),
            Version = info?.ProductVersion?.Split('+')[0].Trim() is { Length: > 0 } version ? version : null,
            Publisher = info?.CompanyName?.Trim() is { Length: > 0 } company ? company : null,
            Source = AppSource.Portable,
            Location = folder,
            IconPath = main.Length > 0 ? main : null,
            InstalledOn = Directory.GetCreationTime(folder),
            Programs = programs,
        };
    }

    // Apps that are gone

    /// <summary>
    /// What apps left behind that are not there any more, though nobody removed them with this one. Each app is there with
    /// what was found of it.
    /// </summary>
    public async Task<IReadOnlyList<(InstalledApp App, IReadOnlyList<Leftover> Leftovers)>> FindGoneAsync(IReadOnlyList<InstalledApp> installed, CancellationToken stop = default)
    {
        var all = new List<(InstalledApp, IReadOnlyList<Leftover>)>();
        var apps = await Task.Run(() => new GoneApps(_computer, installed).FindAsync(stop), stop).ConfigureAwait(false);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var memory = new SearchMemory(_computer);
        foreach (var app in apps)
            // Two that are called the same find the same folders.
            if ((await FindLeftoversAsync(Footprint.Of(app), installed, stop, memory).ConfigureAwait(false)).Where(one => seen.Add(one.Kind + one.Path)).ToList() is { Count: > 0 } found)
                all.Add((app, found));
        return all;
    }

    /// <summary>What is still there of an app that somebody knows the name of. Nothing when it is installed.</summary>
    public async Task<(InstalledApp App, IReadOnlyList<Leftover> Leftovers)?> FindGoneAsync(string name, IReadOnlyList<InstalledApp> installed, CancellationToken stop = default)
    {
        if (installed.Any(app => Names.AppKey(app.Name) == Names.AppKey(name)))
            return null;
        var app = GoneApps.Called(name.Trim());
        var found = (await FindLeftoversAsync(Footprint.Of(app), installed, stop).ConfigureAwait(false)).ToList();
        // On a Mac much of it is called by an identifier, and on Windows a shortcut knows the folder. Those are found without a name.
        foreach (var (other, more) in await FindGoneAsync(installed, stop).ConfigureAwait(false))
            if (Names.AppKey(other.Name) == Names.AppKey(name))
            {
                app = app with { Location = app.Location ?? other.Location };
                found = [.. found.Where(one => !more.Any(same => same.Kind == one.Kind && same.Path == one.Path)), .. more];
            }

        return (app, [.. found.OrderByDescending(one => one.Confidence).ThenBy(one => one.Kind)]);
    }

    // Before

    public Task<RemovalPlan> PlanAsync(InstalledApp app, CancellationToken stop = default)
    {
        if (app.ProtectedBecause is { } reason)
            return Task.FromResult(new RemovalPlan { Refused = reason });
        return app.Source switch
        {
            AppSource.Package => _linux!.PlanAsync(app, stop),
            AppSource.BrewFormula => BrewPlanAsync(app, stop),
            _ => Task.FromResult(new RemovalPlan()),
        };
    }

    private async Task<RemovalPlan> BrewPlanAsync(InstalledApp app, CancellationToken stop)
    {
        var answer = await _computer.Commands.RunAsync("brew", ["uses", "--installed", app.SystemName!], stop).ConfigureAwait(false);
        var users = answer.Lines.Split((char[])['\n', ' '], StringSplitOptions.RemoveEmptyEntries);
        return answer.Ok && users.Length > 0 ? new RemovalPlan { Refused = "Other packages need it: " + string.Join(", ", users.Take(8)) } : new RemovalPlan();
    }

    /// <summary>The programs of the app that are running and should be closed first.</summary>
    public IReadOnlyList<RunningProgram> Running(InstalledApp app) => app.Location is not { } place ? [] :
        [.. _computer.RunningPrograms().Where(program => program.ProcessId != Environment.ProcessId && (_computer.Protection.IsSame(program.Path, place) || _computer.Protection.IsInside(program.Path, place)))];

    /// <summary>Asks them to close, as the X of their window does. Only when they were told to be ended are they ended.</summary>
    public async Task<bool> CloseAsync(InstalledApp app, bool end, CancellationToken stop = default)
    {
        foreach (var program in Running(app))
            try
            {
                using var process = Process.GetProcessById(program.ProcessId);
                if (end)
                    process.Kill();
                else if (OperatingSystem.IsWindows())
                    process.CloseMainWindow();
                else
                    await _computer.Commands.RunAsync("kill", ["-TERM", program.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture)], stop).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }

        for (int i = 0; i < 25; i++)
        {
            if (Running(app).Count == 0)
                return true;
            await Task.Delay(200, stop).ConfigureAwait(false);
        }

        return false;
    }

    /// <summary>Notes what is only known while the app is still there.</summary>
    public async Task<Footprint> RememberAsync(InstalledApp app, CancellationToken stop = default)
    {
        IReadOnlyList<string> known = [], groups = [];
        if (app.Source == AppSource.BrewCask && app.UninstallCommand is { } cask)
            known = await _mac!.ZapAsync(cask, stop).ConfigureAwait(false);
        if (_computer.Kind == SystemKind.Mac && app.Location is { } bundle && bundle.EndsWith(".app", StringComparison.OrdinalIgnoreCase))
        {
            var answer = await _computer.Commands.RunAsync("codesign", ["-d", "--entitlements", "-", "--xml", bundle], stop, TimeSpan.FromSeconds(20)).ConfigureAwait(false);
            if (answer.Ok && PropertyList.Parse(System.Text.Encoding.UTF8.GetBytes(answer.Output)) is { } rights && rights.TryGetValue("com.apple.security.application-groups", out var value) && value is List<object> list)
                groups = [.. list.OfType<string>()];
        }

        return Footprint.Of(app, groups, known);
    }

    // Removing

    /// <summary>Removes the app the way it is meant to be removed: with its own uninstaller or its package manager.</summary>
    /// <param name="quiet">Without questions, when the uninstaller can do that.</param>
    public async Task<UninstallOutcome> RemoveAsync(InstalledApp app, bool quiet, CancellationToken stop = default)
    {
        if (app.ProtectedBecause is { } reason)
            return new UninstallOutcome(false, null, reason);
        switch (app.Source)
        {
            case AppSource.Program:
                return await RunUninstallerAsync(app, quiet, stop).ConfigureAwait(false);
            case AppSource.Store:
                return _store is null ? new UninstallOutcome(false, null, "This copy can't remove Store apps.") : await _store.RemoveAsync(app.Id["store:".Length..], stop).ConfigureAwait(false);
            case AppSource.Scoop:
                return Outcome(await _computer.Commands.RunAsync("scoop", ["uninstall", app.SystemName!], stop, TimeSpan.FromMinutes(10)).ConfigureAwait(false), () => Files.Exists(app.Location!));
            case AppSource.BrewCask or AppSource.BrewFormula:
                string name = app.Source == AppSource.BrewCask ? app.UninstallCommand! : app.SystemName!;
                return Outcome(await _computer.Commands.RunAsync("brew", ["uninstall", app.Source == AppSource.BrewCask ? "--cask" : "--formula", name], stop, TimeSpan.FromMinutes(10)).ConfigureAwait(false));
            case AppSource.Package or AppSource.Flatpak or AppSource.Snap:
                // Once more, because something may have been installed since it was asked.
                if ((await PlanAsync(app, stop).ConfigureAwait(false)).Refused is { } refused)
                    return new UninstallOutcome(false, null, refused);
                var (command, arguments, admin) = _linux!.RemoveCommand(app);
                return Outcome(admin ? await _elevation.RunAsync(command, arguments, stop).ConfigureAwait(false) : await _computer.Commands.RunAsync(command, arguments, stop, TimeSpan.FromMinutes(30)).ConfigureAwait(false));
            default:
                // An app of a Mac, an AppImage or a portable one is its folder or file. CleanAsync moves it to the Trash,
                // so that it is in the history and can be put back.
                return new UninstallOutcome(true, 0, null);
        }
    }

    /// <summary>Whether removing it is moving it to the Trash, so that undo brings the app itself back.</summary>
    public static bool IsItsFiles(InstalledApp app) => app.Source is AppSource.MacApp or AppSource.AppImage or AppSource.Portable;

    private static UninstallOutcome Outcome(CommandResult result, Func<bool>? stillThere = null)
    {
        if (result.ExitCode == 126)
            return new UninstallOutcome(false, 126, null, Cancelled: true);
        if (result.Ok && stillThere?.Invoke() != true)
            return new UninstallOutcome(true, 0, null);
        string text = result.Error.Trim() is { Length: > 0 } error ? error : result.Output.Trim();
        // The last lines say what went wrong.
        return new UninstallOutcome(false, result.ExitCode, string.Join('\n', text.Split('\n').TakeLast(4)));
    }

    private async Task<UninstallOutcome> RunUninstallerAsync(InstalledApp app, bool quiet, CancellationToken stop)
    {
        var command = UninstallCommand.For(app, quiet);
        if (command is null || !command.CanRun())
            return new UninstallOutcome(false, null, command is not null && Path.GetPathRoot(command.Program) is { Length: > 0 } drive && !Directory.Exists(drive) ? "The drive it was installed on is not connected." : "Its uninstaller is missing.");
        var outcome = await _computer.Runner.RunAsync(command.Program, command.Arguments, !quiet || command.Type == InstallerType.Unknown, stop).ConfigureAwait(false);
        if (outcome.Cancelled || outcome.ExitCode is 1602 or 1223)
            return outcome with { Removed = false, Cancelled = true };
        if (outcome is { Removed: false })
            return outcome;
        // Its entry is what says that it is gone. Some take it away a moment after they have closed.
        for (int i = 0; i < 20 && IsStillInstalled(app); i++)
            await Task.Delay(150, stop).ConfigureAwait(false);
        return IsStillInstalled(app) ? outcome with { Removed = false, Message = "Its uninstaller closed, but the app is still installed." } : outcome with { Removed = true };
    }

    /// <summary>Whether it says how it is removed, but the program for that is not there. Then only its files can be removed.</summary>
    /// <remarks>On a drive that is not connected, or could be another one now, nobody knows. Then somebody has to say it.</remarks>
    public static bool HasNoUninstaller(InstalledApp app)
    {
        if (app.Source != AppSource.Program)
            return false;
        if (UninstallCommand.For(app, quiet: false) is not { } command)
            return true;
        return !command.CanRun() && (app.Location is { } place && Files.Exists(place) || !Path.IsPathFullyQualified(command.Program)
            || Files.IsOnSystemDrive(command.Program) && (Files.IsGone(command.Program) || Files.GoneFolder(command.Program) is not null));
    }

    private static UninstallCommand? ChangeCommand(InstalledApp app) => UninstallCommand.Split(app.ChangeCommand, File.Exists) is { } found && new UninstallCommand(found.Program, found.Arguments, InstallerType.Unknown) is var command && command.CanRun() ? command : null;

    /// <summary>Whether its maker lets you choose other parts of it, or repair it.</summary>
    public static bool CanChange(InstalledApp app) => ChangeCommand(app) is not null;

    /// <summary>Opens the app's own window for that, and waits until it is closed.</summary>
    public async Task<UninstallOutcome> ChangeAsync(InstalledApp app, CancellationToken stop = default) =>
        ChangeCommand(app) is not { } command ? new UninstallOutcome(false, null, "Its maker offers no way to change or repair it.") : await _computer.Runner.RunAsync(command.Program, command.Arguments, true, stop).ConfigureAwait(false);

    public bool IsStillInstalled(InstalledApp app) => app.RegistryKey is { } key ? _computer.Registry.KeyExists(key) && _computer.Registry.Text(key, "DisplayName") is not null : app.Location is { } place && IsItsFiles(app) && Files.Exists(place);

    // After

    /// <summary>What it left behind. With an app whose uninstaller is broken, that is the app too.</summary>
    /// <param name="installed">The list from now, or from before. The app itself and its own entry are left out.</param>
    public Task<IReadOnlyList<Leftover>> FindLeftoversAsync(Footprint footprint, IReadOnlyList<InstalledApp> installed, CancellationToken stop = default, SearchMemory? memory = null)
    {
        memory ??= new SearchMemory(_computer);
        return new LeftoverFinder(_computer, footprint, Others(footprint.App, installed, memory), memory).FindAsync(stop);
    }

    /// <summary>
    /// What several apps left behind that go together. They do not protect each other's folders, but one that stays after
    /// all does. That can be one whose folder may have files of the person in it, or one that was taken out.
    /// </summary>
    /// <param name="goes">Whether the app itself goes, from what was found. Only asked about those that are their files.</param>
    public async Task<(List<IReadOnlyList<Leftover>> Found, List<InstalledApp> Others)> FindLeftoversAsync(IReadOnlyList<Footprint> going, IReadOnlyList<InstalledApp> installed, Func<int, IReadOnlyList<Leftover>, bool> goes, CancellationToken stop = default)
    {
        var staying = new HashSet<string>();
        var memory = new SearchMemory(_computer);
        while (true)
        {
            var others = installed.Where(app => staying.Contains(app.Id) || !going.Any(one => one.App.Id == app.Id)).ToList();
            var found = new List<IReadOnlyList<Leftover>>();
            foreach (var one in going)
                found.Add(await FindLeftoversAsync(one, others, stop, memory).ConfigureAwait(false));
            int before = staying.Count;
            for (int i = 0; i < going.Count; i++)
                if (!goes(i, found[i]))
                    staying.Add(going[i].App.Id);
            if (staying.Count == before || going.Count == 1)
                return (found, others);
        }
    }

    /// <summary>Everything whose files have to stay, also what is not in the list.</summary>
    private List<InstalledApp> Others(InstalledApp app, IReadOnlyList<InstalledApp> installed, SearchMemory? memory = null) => [.. installed.Where(other => other.Id != app.Id), .. WindowsApps.Beside(app, (memory ?? new SearchMemory(_computer)).Hidden)];

    /// <summary>
    /// What is chosen before anybody has looked: only what is certain. When the app itself goes with it, but that part is
    /// not certain, it is nothing: an app that stays keeps its settings.
    /// </summary>
    /// <param name="force">Its uninstaller was left out.</param>
    public static IReadOnlyList<Leftover> Ticked(InstalledApp app, bool force, IReadOnlyList<Leftover> found)
    {
        List<Leftover> sure = [.. found.Where(one => one.Confidence == Confidence.Sure)];
        if (app.Source == AppSource.Gone)
            return sure;
        return Goes(app, force, sure) ? sure : [];
    }

    /// <summary>
    /// Whether the app itself goes with what is chosen, and not only what belongs to it. After an uninstaller it is gone
    /// already. Ask before anything is removed.
    /// </summary>
    public static bool Goes(InstalledApp app, bool force, IReadOnlyList<Leftover> chosen)
    {
        if (app.Source == AppSource.Gone)
            return chosen.Count > 0;
        if (!force && !IsItsFiles(app))
            return true;
        string? itself = app.Location is { } place && Files.Exists(place) ? place : app.RegistryKey ?? app.Location;
        return chosen.Any(one => one.Path == itself);
    }

    /// <summary>
    /// Writes down that an app is gone, as soon as its uninstaller is done. What is cleaned up after that goes into the
    /// same entry. So the history is right even when somebody closes the window in between.
    /// </summary>
    public HistoryEntry Begin(InstalledApp app)
    {
        var entry = NewEntry(app, removed: true);
        History.Save(entry);
        return entry;
    }

    private HistoryEntry NewEntry(InstalledApp app, bool removed)
    {
        DateTime now = _computer.Now();
        return new HistoryEntry { Id = History.NewId(now), AppName = app.Name, Version = app.Version, Source = app.Source, When = now, AppRemoved = removed };
    }

    public async Task<HistoryEntry> CleanAsync(InstalledApp app, IReadOnlyList<Leftover> leftovers, bool appRemoved, IReadOnlyList<InstalledApp> installed, CancellationToken stop = default, Action<string>? progress = null) =>
        (await CleanAsync([new Cleaning(app, leftovers, appRemoved)], installed, stop, progress).ConfigureAwait(false))[0];

    /// <summary>
    /// Takes the leftovers of one or several apps away, keeps what is needed to put them back, and writes it in the
    /// history. An entry is written before anything is touched and after every part, so that it is right even when the
    /// power goes out. The question for an administrator comes once for all of them.
    /// </summary>
    public async Task<IReadOnlyList<HistoryEntry>> CleanAsync(IReadOnlyList<Cleaning> apps, IReadOnlyList<InstalledApp> installed, CancellationToken stop = default, Action<string>? progress = null)
    {
        bool admin = _computer.IsAdmin(), windows = _computer.Kind == SystemKind.Windows;
        var cleaner = new Cleaner(_computer);
        var works = new List<Work>();
        foreach (var app in apps)
        {
            var work = new Work(app, app.Begun ?? NewEntry(app.App, app.AppRemoved), History, itsFiles: IsItsFiles(app.App) || IsStillInstalled(app.App));
            works.Add(work);
            await PrepareAsync(work, Others(app.App, installed), windows, stop).ConfigureAwait(false);
            // First what needs no administrator. What Windows then refuses goes along to the question for one.
            foreach (var (leftover, item) in work.Items)
            {
                if (work.Entry.Problem is not null)
                    break;
                if (item.Kind == LeftoverKind.PackageSettings)
                {
                    progress?.Invoke(item.Path);
                    var answer = await _elevation.RunAsync("apt-get", ["purge", "-y", "--", item.Path], stop).ConfigureAwait(false);
                    work.Note(item, new JobResult(item.Path, item.Kind, answer.Ok, Error: answer.Ok ? null : answer.ExitCode == 126 ? "You said no to the question for the password." : answer.Error.Trim()));
                    continue;
                }

                if (!leftover.NeedsAdmin || admin)
                {
                    var result = (await cleaner.RunAsync(new Job { Remove = [item] }, stop, one => progress?.Invoke(one.Path)).ConfigureAwait(false))[0];
                    if (!result.Denied || admin)
                    {
                        work.Note(item, result);
                        continue;
                    }
                }

                work.Later.Add(windows ? item with { KeptAt = null, Place = item.Place ?? AdminBackups.NewPlace() } : item);
            }

            foreach (var item in work.Later.Where(item => item.Place is not null))
                work.Plan(item);
            work.Save();
        }

        var later = works.Where(work => work.Entry.Problem is null).SelectMany(work => work.Later).ToList();
        if (later.Count > 0)
        {
            progress?.Invoke("");
            List<JobResult>? results;
            string no = "You said no to the question for an administrator.";
            try { results = await _elevation.RunAsync(new Job { Remove = later, Known = windows ? Known() : null }, stop).ConfigureAwait(false); }
            catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception or System.Text.Json.JsonException) { (results, no) = (null, ex.Message); }
            foreach (var work in works.Where(work => work.Entry.Problem is null))
                foreach (var item in work.Later)
                    work.Note(item, results?.FirstOrDefault(result => result.Path == item.Path && result.Kind == item.Kind) ?? WithoutAnswer(item, no));
        }

        foreach (var work in works)
        {
            // When its own files were among these, it is only removed when they are gone.
            if (work.ItsFiles && work.Entry.AppRemoved)
                work.Entry.AppRemoved = !(work.App.App.Location is { } place && Files.Exists(place)) && !IsStillInstalled(work.App.App);
            work.Save();
        }

        return [.. works.Select(work => work.Entry)];
    }

    private async Task PrepareAsync(Work work, List<InstalledApp> others, bool windows, CancellationToken stop)
    {
        // It was gone when somebody looked. If it is there again by now, all of this belongs to it.
        bool isBack = work.App.App is { Source: AppSource.Gone, Location: { } lost } && Files.Exists(lost);
        foreach (var leftover in work.App.Leftovers)
        {
            if (isBack)
            {
                work.Entry.Items.Add(new RemovedItem { Kind = leftover.Kind, Path = leftover.Path, Error = "The app is there again." });
                continue;
            }

            // The list may be minutes old. Something could have been installed there since.
            if (leftover.Kind is LeftoverKind.Folder or LeftoverKind.File && _computer.Protection.RefuseBecauseOf(leftover.Path, others) is { } reason)
            {
                work.Entry.Items.Add(new RemovedItem { Kind = leftover.Kind, Path = leftover.Path, Error = reason });
                continue;
            }

            try
            {
                // What an administrator removes, an administrator also keeps. Where, is known before it begins.
                var item = windows && leftover.NeedsAdmin ? new JobItem(leftover.Kind, leftover.Path, Detail: leftover.Detail, Place: AdminBackups.NewPlace())
                    : new JobItem(leftover.Kind, leftover.Path, KeptAt: await BackupAsync(work.Entry.Id, leftover, stop).ConfigureAwait(false), Detail: leftover.Detail);
                work.Items.Add((leftover, item));
                work.Plan(item);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                work.Entry.Items.Add(new RemovedItem { Kind = leftover.Kind, Path = leftover.Path, Error = ex.Message });
            }
        }

        // All of it is written down first. If this ends in the middle, the history still knows every backup.
        work.Save();
    }

    /// <summary>One app while its leftovers go.</summary>
    private sealed class Work(Cleaning app, HistoryEntry entry, History history, bool itsFiles)
    {
        public Cleaning App { get; } = app;
        public HistoryEntry Entry { get; } = entry;
        public bool ItsFiles { get; } = itsFiles;
        public List<(Leftover Leftover, JobItem Item)> Items { get; } = [];
        public List<JobItem> Later { get; } = [];
        private readonly HashSet<JobItem> _done = [];

        private void Put(RemovedItem item)
        {
            int at = Entry.Items.FindIndex(one => one.Kind == item.Kind && one.Path == item.Path);
            if (at < 0)
                Entry.Items.Add(item);
            else
                Entry.Items[at] = item;
        }

        public void Plan(JobItem item) => Put(new RemovedItem { Kind = item.Kind, Path = item.Path, KeptAt = item.KeptAt ?? item.Place, Error = (item.KeptAt ?? item.Place) is null ? "It was interrupted." : null });

        public void Note(JobItem item, JobResult result)
        {
            _done.Add(item);
            Put(new RemovedItem { Kind = item.Kind, Path = item.Path, KeptAt = result.Done ? result.KeptAt ?? item.KeptAt : null, Error = result.Error });
            Save();
        }

        /// <summary>Without a history nothing could be put back, so then nothing more is removed.</summary>
        public void Save()
        {
            if (Entry.Problem is not null || !Entry.AppRemoved && Entry.Items.Count == 0)
                return;
            try
            {
                history.Save(Entry);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Entry.Problem = ex.Message;
                foreach (var (_, item) in Items.Where(one => !_done.Any(done => done.Kind == one.Item.Kind && done.Path == one.Item.Path)))
                    Put(new RemovedItem { Kind = item.Kind, Path = item.Path, Error = "The history can't be written, and without it nothing is removed." });
            }
        }
    }

    private List<string> Known() => [.. History.Load().SelectMany(entry => entry.Items).Where(CanUndo).SelectMany(item => new[] { item.KeptAt!, item.Path })];

    /// <summary>The part with administrator rights ended without a word. What it kept says what it did.</summary>
    private JobResult WithoutAnswer(JobItem item, string problem)
    {
        try
        {
            if (item.Place is { } place && new AdminBackups(_computer.Registry).Read(place) is var kept)
            {
                bool there = item.Kind switch
                {
                    LeftoverKind.RegistryKey => _computer.Registry.KeyExists(item.Path),
                    LeftoverKind.Service => _computer.Registry.KeyExists(Cleaner.ServicesKey + item.Path),
                    LeftoverKind.ScheduledTask => true,
                    _ when kept.Value is { } value => _computer.Registry.Value(value.Key, value.Value.Name) is not null,
                    _ => Files.Exists(item.Path),
                };
                // Of a task only Windows knows. Putting back one that is still there does nothing bad.
                if (!there || item.Kind == LeftoverKind.ScheduledTask)
                    return new JobResult(item.Path, item.Kind, true, KeptAt: kept.KeptAt ?? place);
            }
        }
        catch (IOException) { }
        return new JobResult(item.Path, item.Kind, false, Error: problem);
    }

    /// <summary>Keeps what can't go to the Recycle Bin.</summary>
    private async Task<string?> BackupAsync(string entryId, Leftover leftover, CancellationToken stop)
    {
        switch (leftover.Kind)
        {
            case LeftoverKind.RegistryKey:
                return History.Backup(entryId, _computer.Registry.Export(leftover.Path));
            case LeftoverKind.Service:
                return History.Backup(entryId, _computer.Registry.Export(Cleaner.ServicesKey + leftover.Path));
            case LeftoverKind.RegistryValue:
            case LeftoverKind.StartupEntry when leftover.Path.StartsWith("HK", StringComparison.Ordinal):
                return History.Backup(entryId, Cleaner.ValueOf(_computer, leftover.Path));
            case LeftoverKind.ScheduledTask:
                return History.Backup(entryId, await Cleaner.TaskAsync(_computer, leftover.Path, stop).ConfigureAwait(false));
            default:
                return null;
        }
    }

    // Undo

    /// <summary>Whether there is anything in it that can be put back.</summary>
    public static bool CanUndo(HistoryEntry entry) => entry.Items.Any(CanUndo);
    public static bool CanUndo(RemovedItem item) => item is { KeptAt: not null, Restored: false, Error: null };

    /// <summary>Puts everything of a removal back that can be. Returns what could not, with the reasons.</summary>
    public async Task<IReadOnlyList<JobResult>> UndoAsync(HistoryEntry entry, CancellationToken stop = default)
    {
        var jobs = new List<(RemovedItem Removed, JobItem Item)>();
        var failed = new List<JobResult>();
        // Backwards, so that a folder is there before what was inside of it.
        foreach (var removed in entry.Items.Where(CanUndo).Reverse())
            try
            {
                jobs.Add((removed, removed.Kind switch
                {
                    _ when AdminBackups.IsPlace(removed.KeptAt) => new JobItem(removed.Kind, removed.Path, KeptAt: removed.KeptAt),
                    LeftoverKind.RegistryKey or LeftoverKind.Service => new JobItem(removed.Kind, removed.Path, Tree: History.ReadBackup<RegistryTree>(removed.KeptAt!)),
                    LeftoverKind.RegistryValue => new JobItem(removed.Kind, removed.Path, Value: History.ReadBackup<ValueBackup>(removed.KeptAt!)),
                    LeftoverKind.StartupEntry when removed.Path.StartsWith("HK", StringComparison.Ordinal) => new JobItem(removed.Kind, removed.Path, Value: History.ReadBackup<ValueBackup>(removed.KeptAt!)),
                    LeftoverKind.ScheduledTask => new JobItem(removed.Kind, removed.Path, Task: History.ReadBackup<TaskBackup>(removed.KeptAt!)),
                    _ => new JobItem(removed.Kind, removed.Path, KeptAt: removed.KeptAt),
                }));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or ArgumentException or NotSupportedException)
            {
                failed.Add(new JobResult(removed.Path, removed.Kind, false, Error: "Its backup can't be read."));
            }

        var cleaner = new Cleaner(_computer);
        var denied = new List<(RemovedItem Removed, JobItem Item)>();
        foreach (var job in jobs)
        {
            var result = (await cleaner.RunAsync(new Job { Restore = [job.Item] }, stop).ConfigureAwait(false))[0];
            if (result.Denied && !_computer.IsAdmin())
                denied.Add(job);
            else if (!result.Done)
                failed.Add(result);
            else
            {
                // After each one, so that nothing is put back twice when this ends in the middle.
                job.Removed.Restored = true;
                History.Save(entry);
            }
        }

        if (denied.Count > 0 && !_computer.IsAdmin())
        {
            List<JobResult>? again = null;
            string no = "You said no to the question for an administrator.";
            try { again = await _elevation.RunAsync(new Job { Restore = [.. denied.Select(job => job.Item)] }, stop).ConfigureAwait(false); }
            catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception or System.Text.Json.JsonException) { no = ex.Message; }
            foreach (var (removed, item) in denied)
            {
                var result = again?.FirstOrDefault(one => one.Path == item.Path && one.Kind == item.Kind) ?? new JobResult(item.Path, item.Kind, false, Error: no);
                if (result.Done)
                    removed.Restored = true;
                else
                    failed.Add(result);
            }

            History.Save(entry);
        }

        return failed;
    }
}
