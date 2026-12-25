using OddUninstaller.Engine.Linux;
using OddUninstaller.Engine.Mac;
using OddUninstaller.Engine.Windows;

namespace OddUninstaller.Engine;

/// <summary>What takes long to read and is the same for every app of one search.</summary>
public sealed class SearchMemory(Computer computer)
{
    private Task<IReadOnlyList<ScheduledTask>>? _tasks;
    private List<(string Key, bool IsProgram, IReadOnlyList<string> Programs)>? _openers;
    private IReadOnlyList<HiddenProgram>? _hidden;

    public IReadOnlyList<HiddenProgram> Hidden => _hidden ??= computer.Kind == SystemKind.Windows ? new WindowsApps(computer, null).Hidden() : [];

    public Task<IReadOnlyList<ScheduledTask>> TasksAsync(CancellationToken stop) => _tasks ??= ScheduledTasks.ListAsync(computer.Commands, stop);

    /// <summary>Every entry that says with which programs files or links of a kind are opened, printed, and so on.</summary>
    public IReadOnlyList<(string Key, bool IsProgram, IReadOnlyList<string> Programs)> Openers()
    {
        if (_openers is not null)
            return _openers;
        var all = new List<(string, bool, IReadOnlyList<string>)>();
        foreach (var hive in (string[])["HKCU", "HKLM"])
        {
            string classes = hive + @"\Software\Classes";
            foreach (var name in computer.Registry.SubKeys(classes + @"\Applications"))
                Add($@"{classes}\Applications\{name}", true);
            foreach (var name in computer.Registry.SubKeys(classes))
                if (!name.StartsWith('.'))
                    Add($@"{classes}\{name}", false);
        }

        return _openers = all;

        void Add(string key, bool isProgram)
        {
            // One without a program is done by Windows or by another app, and stays an empty one here.
            var programs = computer.Registry.SubKeys(key + @"\shell").Where(verb => computer.Registry.KeyExists($@"{key}\shell\{verb}\command"))
                .Select(verb => UninstallCommand.Split(computer.Registry.Text($@"{key}\shell\{verb}\command", ""), File.Exists)?.Program ?? "").ToList();
            if (programs.Count > 0)
                all.Add((key, isProgram, programs));
        }
    }
}

/// <summary>
/// Looks for what an app left behind. It only looks in the places where apps keep things, compares whole names, and
/// passes over everything that could also belong to an app that is still there.
/// </summary>
public sealed class LeftoverFinder(Computer computer, Footprint footprint, IReadOnlyList<InstalledApp> others, SearchMemory? memory = null)
{
    private readonly SearchMemory _memory = memory ?? new SearchMemory(computer);
    private readonly SystemPaths _paths = computer.Paths;
    private readonly Protection _protection = computer.Protection;
    private readonly InstalledApp _app = footprint.App;
    private readonly List<Leftover> _found = [];
    /// <summary>
    /// How much it says that something opens a program from the folder of the app. A folder like D:\Games may have had
    /// other things in it that nobody registered.
    /// </summary>
    private Confidence _inFolder = Confidence.Sure;

    /// <summary>What people make themselves. A folder with these in it is never ticked.</summary>
    private static readonly HashSet<string> Documents = new(StringComparer.OrdinalIgnoreCase)
    {
        ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".odt", ".ods", ".odp", ".pages", ".numbers", ".key", ".rtf", ".psd", ".ai", ".indd", ".xcf", ".kra", ".blend", ".dwg", ".sketch", ".fig", ".prproj", ".aep", ".als", ".flp", ".raw", ".cr2", ".nef", ".heic", ".mov", ".kdbx",
    };

    private static readonly HashSet<string> OwnFolders = new(StringComparer.OrdinalIgnoreCase) { "saves", "savegames", "savedgames", "saved games", "worlds", "projects", "my projects", "documents", "my documents", "backups", "vaults", "recordings", "screenshots", "exports" };

    public async Task<IReadOnlyList<Leftover>> FindAsync(CancellationToken stop)
    {
        await Task.Run(async () =>
        {
            switch (computer.Kind)
            {
                case SystemKind.Windows: await WindowsAsync(stop).ConfigureAwait(false); break;
                case SystemKind.Mac: await MacAsync(stop).ConfigureAwait(false); break;
                default: await LinuxAsync(stop).ConfigureAwait(false); break;
            }
        }, stop).ConfigureAwait(false);

        // What is inside of something else that is listed goes with it.
        var folders = _found.Where(one => one.Kind == LeftoverKind.Folder).ToList();
        var list = _found.Where(one => !(one.Kind is LeftoverKind.Folder or LeftoverKind.File or LeftoverKind.Shortcut && folders.Any(folder => folder.Confidence >= one.Confidence && _protection.IsInside(one.Path, folder.Path)))).ToList();
        for (int i = 0; i < list.Count; i++)
            if (list[i].Kind is LeftoverKind.Folder or LeftoverKind.File)
                list[i] = list[i] with { SizeBytes = Files.Size(list[i].Path, stop) };
        return [.. list.OrderByDescending(one => one.Confidence).ThenBy(one => one.Kind).ThenByDescending(one => one.SizeBytes ?? 0).ThenBy(one => one.Path, StringComparer.OrdinalIgnoreCase)];
    }

    private void Add(LeftoverKind kind, string path, Confidence confidence, string reason, bool admin = false, string? detail = null)
    {
        if (kind is LeftoverKind.Folder or LeftoverKind.File or LeftoverKind.Shortcut or LeftoverKind.StartupEntry && !path.StartsWith("HK", StringComparison.Ordinal))
        {
            if (!Files.Exists(path) || _protection.Refuse(path) is not null || _protection.RefuseBecauseOf(path, others) is not null)
                return;
            // What is inside of a .app came with it.
            if (kind == LeftoverKind.Folder && confidence == Confidence.Sure && !Files.IsLink(path) && !(computer.Kind == SystemKind.Mac && path.EndsWith(".app", StringComparison.OrdinalIgnoreCase)) && HasOwnFiles(path))
                (confidence, reason) = (Confidence.Likely, reason + " There may be files of yours in it.");
        }

        int same = _found.FindIndex(one => _protection.IsSame(one.Path, path) && one.Kind == kind);
        var leftover = new Leftover { Kind = kind, Path = path, Confidence = confidence, Reason = reason, NeedsAdmin = admin, Detail = detail };
        if (same < 0)
            _found.Add(leftover);
        else if (_found[same].Confidence < confidence)
            _found[same] = leftover;
    }

    private static bool HasOwnFiles(string folder)
    {
        foreach (var child in Files.Folders(folder))
            if (OwnFolders.Contains(Path.GetFileName(child)) && !Files.IsEmptyFolder(child))
                return true;
        return Files.AllFiles(folder, limit: 20_000).Any(file => Documents.Contains(file.Extension));
    }

    private Dictionary<string, string>? _claims;

    /// <summary>The other app that has this name. Hundreds of folders are asked about, so the names of all are put in order once.</summary>
    private string? ClaimedBy(string name)
    {
        if (_claims is null)
        {
            _claims = new(StringComparer.Ordinal);
            foreach (var other in others)
                foreach (var key in Footprint.ClaimsOf(other))
                    _claims.TryAdd(key, other.Name);
        }

        return _claims.GetValueOrDefault(Names.AppKey(name));
    }

    /// <summary>Firefox, Firefox ESR and Firefox Developer Edition are three apps with one folder for their settings.</summary>
    private bool HasSister => others.Any(other => Names.PublisherKey(other.Publisher) is { Length: > 0 } publisher && publisher == Names.PublisherKey(_app.Publisher)
        && Names.ContainsWords(Names.WithoutVersion(other.Name), footprint.NameInsidePublisher ?? footprint.Names[0]));

    /// <summary>Linux: the packages that are installed. Those without an entry in the menu are not in the list of apps.</summary>
    private IReadOnlyList<string> _packages = [];

    private static readonly string[] Passive = ["data", "common", "doc", "docs", "l10n", "i18n", "locale", "lang", "langpack", "help", "icons", "icon", "theme", "themes", "dev", "devel", "dbg", "debuginfo", "examples", "libs", "assets", "fonts"];

    /// <summary>"deluged" and "deluge-web" could use the folder "deluge". "deluge-common" and "gimp-data" only wait to be used.</summary>
    private string? PackageThatUses(string name)
    {
        string key = name.ToLowerInvariant();
        return _packages.FirstOrDefault(package => package != _app.SystemName && (package == key || package == key + "d" || package.StartsWith(key + "-", StringComparison.Ordinal) && !Passive.Contains(package[(key.Length + 1)..].Split('-')[0])));
    }

    private bool OthersOfPublisher => Names.PublisherKey(_app.Publisher) is { Length: > 0 } publisher && others.Any(other => Names.PublisherKey(other.Publisher) == publisher);

    /// <summary>How sure it is that something of this name is the app's, or null when it is not.</summary>
    internal (Confidence Confidence, string Reason)? Rate(string name) => Named(name) is not { } rated ? null : (Most(rated.Confidence), rated.Reason);

    /// <summary>
    /// An app that is gone may only have been moved to another folder, and then its settings are still used. So its name
    /// alone is never enough to be sure.
    /// </summary>
    private Confidence Most(Confidence found) => _app.Source == AppSource.Gone && found == Confidence.Sure ? Confidence.Likely : found;

    private (Confidence Confidence, string Reason)? Named(string name)
    {
        string key = Names.AppKey(name);
        if (key.Length == 0 || ClaimedBy(name) is not null)
            return null;
        bool shared = Protection.IsSharedName(name);
        if (footprint.Names.Any(one => Names.AppKey(one) == key))
        {
            if (shared || !Names.IsDistinctive(name))
                return (Confidence.Unsure, "It has the name of the app, but other apps could use that name too.");
            if (key == Names.PublisherKey(_app.Publisher) && OthersOfPublisher)
                return (Confidence.Unsure, "It has the name of the app and of its publisher, who has other apps here.");
            if (HasSister || others.Any(other => Names.BeginsWithWords(Names.WithoutVersion(other.Name), footprint.Names[0])))
                return (Confidence.Likely, "It has the name of the app, but another app here is called almost the same.");
            if (PackageThatUses(name) is not null)
                return (Confidence.Likely, "It has the name of the app, but a package that is still here could use it too.");
            return (Confidence.Sure, _app.Source == AppSource.Gone ? "It has exactly the name of the app. A copy of the app somewhere else could still use it." : "It has exactly the name of the app, and no other app here is called that.");
        }

        if (shared || IsPublisher(name))
            return null;
        if (footprint.Aliases.Any(one => Names.AppKey(one) == key))
        {
            if (!Names.IsDistinctive(name))
                return (Confidence.Unsure, "It is called like a part of the app, but other apps could use that name too.");
            if (PackageThatUses(name) is not null)
                return (Confidence.Likely, "It has the name of the app, but a package that is still here could use it too.");
            // On Linux the package and the program are what settings are named after.
            return computer.Kind == SystemKind.Linux ? (Confidence.Sure, "It has the name of the app's package or program, and no other app here is called that.") : (Confidence.Likely, "It is called like a part of the app.");
        }

        if (Names.IsDistinctive(footprint.Names[0]) && Names.BeginsWithWords(name, footprint.Names[0]))
            return (Confidence.Unsure, "Its name begins with the name of the app. It could be another app.");
        return null;
    }

    /// <summary>Folders in a place where every app has one: by its name, or in the folder of its publisher.</summary>
    private void Shelf(string shelf, bool admin = false, bool publishers = true, Confidence most = Confidence.Sure)
    {
        foreach (var folder in Files.Folders(shelf))
        {
            string name = Path.GetFileName(folder);
            if (Rate(name) is { } rated)
                Add(LeftoverKind.Folder, folder, rated.Confidence < most ? rated.Confidence : most, rated.Confidence > most ? "It has the name of the app. Another program could use it too." : rated.Reason, admin);
            if (publishers && IsPublisher(name) && !Files.IsLink(folder))
                foreach (var inner in Files.Folders(folder))
                    if (RateInsidePublisher(Path.GetFileName(inner)) is { } inside)
                        Add(LeftoverKind.Folder, inner, inside.Confidence, inside.Reason, admin);
        }
    }

    private readonly string _publisher = Names.PublisherKey(footprint.App.Publisher);

    private bool IsPublisher(string name) => _publisher is { Length: > 1 } publisher && (Names.PublisherKey(name) == publisher || Names.Key(name) == publisher);

    private (Confidence Confidence, string Reason)? RateInsidePublisher(string name)
    {
        string key = Names.AppKey(name);
        if (key.Length == 0 || ClaimedBy(name) is not null)
            return null;
        if (others.Any(other => Names.PublisherKey(other.Publisher) == Names.PublisherKey(_app.Publisher) && Footprint.Of(other).NameInsidePublisher is { } theirs && Names.AppKey(theirs) == key))
            return null;
        if (footprint.Names.Any(one => Names.AppKey(one) == key) || footprint.NameInsidePublisher is { } short_ && Names.AppKey(short_) == key)
            return HasSister ? (Confidence.Likely, "It has the name of the app, but another app here is called almost the same.") : (Most(Confidence.Sure), "It has the name of the app, in the folder of its publisher.");
        return footprint.Aliases.Any(one => Names.AppKey(one) == key) ? (Confidence.Likely, "It is called like a part of the app, in the folder of its publisher.") : null;
    }

    // Windows

    private async Task WindowsAsync(CancellationToken stop)
    {
        string? folder = _app.Location;
        bool IsInApp(string? path) => folder is not null && path is not null && _app.Source != AppSource.Store && InFolder(path, folder);
        string local = _paths.LocalAppData;

        if (_app.Source == AppSource.Store)
        {
            if (_app.SystemName is { } family)
                Add(LeftoverKind.Folder, Path.Combine(local, "Packages", family), Confidence.Sure, "Windows keeps the data of this app in it.");
        }
        else
        {
            InstallFolder(folder, folder is not null && (_protection.IsInside(folder, _paths.ProgramFiles) || _protection.IsInside(folder, _paths.ProgramFilesX86) || _protection.IsInside(folder, _paths.ProgramData)));
            if (_app.Source == AppSource.Scoop && _app.SystemName is { } scoop && folder is not null)
                Add(LeftoverKind.Folder, Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(folder))!, "persist", scoop), Confidence.Sure, "Scoop keeps the data of this app in it.");
            Shelf(_paths.RoamingAppData);
            Shelf(local);
            Shelf(_paths.LocalLowAppData);
            Shelf(Path.Combine(local, "Programs"), publishers: false);
            Shelf(_paths.ProgramData, admin: true);
            Shelf(_paths.ProgramFiles, admin: true);
            Shelf(_paths.ProgramFilesX86, admin: true);
        }

        // What leads to a folder that is gone does nothing any more, whatever that folder was called.
        if (_app.Source == AppSource.Gone)
            _inFolder = _app.Location is { } lost && !Files.IsOnSystemDrive(lost) ? Confidence.Likely : Confidence.Sure;
        stop.ThrowIfCancellationRequested();
        Shortcuts(IsInApp);
        if (_app.Source == AppSource.Store)
            return;
        RegistryKeys(IsInApp);
        stop.ThrowIfCancellationRequested();
        Services(IsInApp);
        if (folder is not null)
            foreach (var task in await _memory.TasksAsync(stop).ConfigureAwait(false))
                if (task.Programs.Any(IsInApp))
                    Add(LeftoverKind.ScheduledTask, task.Name, _inFolder, "It starts a program from the folder of the app.", admin: true);
    }

    /// <summary>Whether a path as Windows writes it is in the folder of the app. Shared folders never count as one.</summary>
    private bool InFolder(string path, string folder)
    {
        try
        {
            path = Environment.ExpandEnvironmentVariables(path);
            return Path.IsPathFullyQualified(path) && _protection.IsInside(Path.GetFullPath(path), folder) && _protection.RefuseBecauseOf(folder, others) is null;
        }
        catch (ArgumentException) { return false; }
    }

    private void InstallFolder(string? folder, bool admin)
    {
        if (folder is null)
            return;
        string name = Path.GetFileName(folder);
        // Only the first word of its name is enough where installers make the folders. D:\Music is not the Music Collector's.
        bool fits = WindowsApps.IsNamed(name, _app.Name, _app.Publisher) || footprint.Aliases.Any(alias => Names.Same(alias, name) && Names.IsDistinctive(alias))
            || WindowsApps.NameFits(name, _app.Name, _app.Publisher) && ((string[])[_paths.ProgramFiles, _paths.ProgramFilesX86, _paths.LocalAppData, _paths.RoamingAppData, _paths.ProgramData]).Any(place => _protection.IsInside(folder, place));
        // Nothing installed a portable one, so nobody says that the folder is its own. One of its programs has to.
        if (_app.Source == AppSource.Portable)
        {
            var programs = Files.FilesIn(folder).Where(file => file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)).Select(file => Path.GetFileNameWithoutExtension(file)!).ToList();
            fits = fits && Names.IsDistinctive(name) && programs.Any(program => Names.AppKey(program) == Names.AppKey(name) || Names.AppKey(program) == Names.AppKey(_app.Name));
        }

        fits |= _app.Source == AppSource.Scoop;
        _inFolder = fits ? Confidence.Sure : Confidence.Likely;
        Add(LeftoverKind.Folder, folder, _inFolder, fits ? "The app was installed in it." : "The app was installed in it, but the folder has another name.", admin);
    }

    private void Shortcuts(Func<string?, bool> isInApp)
    {
        foreach (var (root, admin, deep) in new[]
                 {
                     (Path.Combine(_paths.StartMenu, "Programs"), false, true), (Path.Combine(_paths.CommonStartMenu, "Programs"), true, true),
                     (_paths.Desktop, false, false), (_paths.CommonDesktop, true, false),
                     (Path.Combine(_paths.RoamingAppData, "Microsoft", "Internet Explorer", "Quick Launch", "User Pinned", "TaskBar"), false, false),
                 })
        {
            if (root.Length == 0)
                continue;
            foreach (var file in deep ? Files.AllFiles(root, limit: 5000).Select(file => file.FullName) : Files.FilesIn(root))
                if (file.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) && isInApp(ShortcutFile.Target(file)))
                {
                    bool starts = Path.GetFileName(Path.GetDirectoryName(file)) == "Startup";
                    Add(starts ? LeftoverKind.StartupEntry : LeftoverKind.Shortcut, file, _inFolder, starts ? "It opens the app when you sign in." : "It opens a program from the folder of the app.", admin);
                }

            if (deep)
                foreach (var folder in Files.Folders(root))
                    if (Named(Path.GetFileName(folder)) is { Confidence: Confidence.Sure } && Files.AllFiles(folder).All(file => _found.Any(one => _protection.IsSame(one.Path, file.FullName))))
                        Add(LeftoverKind.Folder, folder, Confidence.Sure, "It is the folder of the app in the Start menu.", admin);
        }
    }

    private void RegistryKeys(Func<string?, bool> isInApp)
    {
        var registry = computer.Registry;
        void Key(string key, Confidence confidence, string reason)
        {
            if (registry.KeyExists(key) && _protection.RefuseKey(key) is null)
                Add(LeftoverKind.RegistryKey, key, confidence, reason, admin: !key.StartsWith("HKCU", StringComparison.Ordinal));
        }

        string? Program(string? command) => UninstallCommand.Split(command, File.Exists)?.Program;

        // Its entry in the list of installed apps, when the uninstaller did not take it along.
        if (_app.RegistryKey is { } own)
            Key(own, _app.Source == AppSource.Gone ? _inFolder : Confidence.Sure, "It is what shows the app in the list of installed apps.");

        foreach (var (root, publishers) in new[] { (@"HKCU\Software", true), (@"HKLM\Software", true), (@"HKLM32\Software", true) })
            foreach (var name in registry.SubKeys(root))
            {
                if (Rate(name) is { } rated)
                    Key($@"{root}\{name}", rated.Confidence, rated.Reason);
                if (publishers && IsPublisher(name))
                    foreach (var inner in registry.SubKeys($@"{root}\{name}"))
                        if (RateInsidePublisher(inner) is { } inside)
                            Key($@"{root}\{name}\{inner}", inside.Confidence, inside.Reason);
            }

        foreach (var hive in (string[])["HKCU", "HKLM", "HKLM32"])
        {
            string current = hive + @"\Software\Microsoft\Windows\CurrentVersion\";
            // Both sides of HKLM show the same App Paths.
            foreach (var name in hive == "HKLM32" ? [] : registry.SubKeys(current + "App Paths"))
                if (isInApp(registry.Text($@"{current}App Paths\{name}", "")?.Trim('"')))
                    Key($@"{current}App Paths\{name}", _inFolder, "It leads to a program from the folder of the app.");
            foreach (var run in (string[])["Run", "RunOnce"])
                foreach (var value in registry.Values(current + run))
                    if (value.Name.Length > 0 && value.Data is string command && isInApp(Program(command)))
                        Add(LeftoverKind.StartupEntry, $"{current}{run}::{value.Name}", _inFolder, "It starts a program from the folder of the app when you sign in.", admin: hive != "HKCU");
        }

        if (_app.Location is not null)
            foreach (var (key, isProgram, programs) in _memory.Openers())
                // Another app may have added its own way to open them.
                if (programs.All(isInApp))
                    Key(key, _inFolder, isProgram ? "It opens files with a program from the folder of the app." : "It opens files or links with a program from the folder of the app.");

        const string firewall = @"HKLM\SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\FirewallRules";
        if (_app.Location is not null)
            foreach (var rule in registry.Values(firewall))
                if (rule.Data is string text && text.Split('|').FirstOrDefault(part => part.StartsWith("App=", StringComparison.OrdinalIgnoreCase)) is { } program && isInApp(program[4..]))
                    Add(LeftoverKind.RegistryValue, $"{firewall}::{rule.Name}", _inFolder, "It is a firewall rule for a program from the folder of the app.", admin: true);
    }

    private void Services(Func<string?, bool> isInApp)
    {
        const string services = @"HKLM\SYSTEM\CurrentControlSet\Services";
        if (_app.Location is null)
            return;
        foreach (var name in computer.Registry.SubKeys(services))
            if (computer.Registry.Text($@"{services}\{name}", "ImagePath") is { Length: > 0 } image)
            {
                string path = image.StartsWith(@"\??\", StringComparison.Ordinal) ? image[4..] : image;
                if (isInApp(UninstallCommand.Split(path, File.Exists)?.Program))
                    Add(LeftoverKind.Service, name, _inFolder, "It runs a program from the folder of the app in the background.", admin: true);
            }
    }

    // macOS

    private async Task MacAsync(CancellationToken stop)
    {
        string library = _paths.Library, shared = _paths.InRoot("/Library");
        string? id = _app.SystemName;
        if (_app.Source == AppSource.BrewFormula)
        {
            // Tools for the terminal keep things where Linux does. macOS can have one of the same name, which stays: never sure.
            foreach (var place in (string[])[".config", ".cache", ".local/share", ".local/state"])
                Shelf(Path.Combine(_paths.Home, place), publishers: false, most: Confidence.Likely);
            return;
        }

        // With force, the app itself.
        if (_app.Location is { } bundle && bundle.EndsWith(".app", StringComparison.OrdinalIgnoreCase))
            Add(LeftoverKind.Folder, bundle, Confidence.Sure, "It is the app itself.");

        foreach (var pattern in footprint.Known)
            foreach (var path in Expand(pattern))
                if (ClaimedBy(Path.GetFileName(path)) is null && !others.Any(other => other.SystemName is { Length: > 5 } theirs && Path.GetFileName(path).Contains(theirs, StringComparison.OrdinalIgnoreCase)) && (Rated(Path.GetFileName(path)) is not null || pattern.IndexOf('*') < 0))
                    Add(Directory.Exists(path) ? LeftoverKind.Folder : LeftoverKind.File, path, Confidence.Sure, "Homebrew lists it as left behind by this app.", admin: _protection.IsInside(path, shared));

        if (id is { Length: > 3 } && id.Contains('.') && !others.Any(other => string.Equals(other.SystemName, id, StringComparison.OrdinalIgnoreCase)))
        {
            foreach (var place in (string[])["Application Support", "Caches", "Preferences", "Preferences/ByHost", "Containers", "Application Scripts", "HTTPStorages", "WebKit", "Saved Application State", "LaunchAgents", "Logs", "Cookies"])
                ById(Path.Combine(library, place), id, admin: false);
            ById(Path.Combine(library, "Group Containers"), id, admin: false, group: true);
            foreach (var place in (string[])["Application Support", "Caches", "Preferences", "LaunchAgents", "LaunchDaemons", "PrivilegedHelperTools", "Logs"])
                ById(Path.Combine(shared, place), id, admin: true);
        }

        foreach (var group in footprint.Groups)
            if (group.Length > 3)
                Add(LeftoverKind.Folder, Path.Combine(library, "Group Containers", group), Confidence.Likely, "The app shares data with other apps of its maker in it.");

        foreach (var place in (string[])["Application Support", "Caches", "Logs"])
        {
            Shelf(Path.Combine(library, place), publishers: false);
            Shelf(Path.Combine(shared, place), admin: true, publishers: false);
        }

        stop.ThrowIfCancellationRequested();
        if (_app.Location is { } app)
            foreach (var (folder, admin) in new[] { (Path.Combine(library, "LaunchAgents"), false), (Path.Combine(shared, "LaunchAgents"), true), (Path.Combine(shared, "LaunchDaemons"), true) })
                foreach (var file in Files.FilesIn(folder))
                    if (file.EndsWith(".plist", StringComparison.OrdinalIgnoreCase) && PropertyList.Read(file) is { } job
                        && (job.Text("Program") ?? (job.TryGetValue("ProgramArguments", out var words) && words is List<object> { Count: > 0 } list ? list[0] as string : null)) is { } program && _protection.IsInside(program, app))
                        Add(LeftoverKind.StartupEntry, file, Confidence.Sure, "It starts a program from inside of the app.", admin);
        await Task.CompletedTask.ConfigureAwait(false);
    }

    private object? Rated(string name) => _app.SystemName is { } id && name.Contains(id, StringComparison.OrdinalIgnoreCase) ? this : Rate(name) is { Confidence: Confidence.Sure } sure ? sure : null;

    /// <summary>What is named by the identifier of the app, which no two apps have.</summary>
    private void ById(string place, string id, bool admin, bool group = false)
    {
        // com.foo.app and com.foo.app.helper, but not com.foo.application or another app that is com.foo.app.beta.
        bool Mine(string name)
        {
            if (group)
            {
                // TEAM123456.com.foo.app or group.com.foo.app
                int dot = name.IndexOf('.');
                if (dot > 0 && (name[..dot] == "group" || name[..dot].Length == 10 && name[..dot].All(char.IsLetterOrDigit)))
                    name = name[(dot + 1)..];
            }

            if (!name.StartsWith(id, StringComparison.OrdinalIgnoreCase) || name.Length > id.Length && name[id.Length] != '.')
                return false;
            return !others.Any(other => other.SystemName is { } theirs && theirs.Length > id.Length && theirs.StartsWith(id + ".", StringComparison.OrdinalIgnoreCase) && (name.Equals(theirs, StringComparison.OrdinalIgnoreCase) || name.StartsWith(theirs + ".", StringComparison.OrdinalIgnoreCase)));
        }

        bool starts = Path.GetFileName(place) is "LaunchAgents" or "LaunchDaemons";
        foreach (var folder in Files.Folders(place))
            if (Mine(Path.GetFileName(folder)))
                Add(LeftoverKind.Folder, folder, Most(Confidence.Sure), "It has the identifier of the app, which no other app has.", admin);
        foreach (var file in Files.FilesIn(place))
            if (Mine(Path.GetFileName(file)))
                Add(starts ? LeftoverKind.StartupEntry : LeftoverKind.File, file, Most(Confidence.Sure), "It has the identifier of the app, which no other app has.", admin);
    }

    /// <summary>"~/Library/Caches/com.foo.*" as the paths that are there. Only the last part may have a star.</summary>
    internal IEnumerable<string> Expand(string pattern)
    {
        if (pattern.StartsWith("~/", StringComparison.Ordinal))
            pattern = Path.Combine(_paths.Home, pattern[2..]);
        else if (pattern.StartsWith('/'))
            pattern = _paths.InRoot(pattern);
        else
            yield break;
        pattern = Path.GetFullPath(pattern);
        string folder = Path.GetDirectoryName(pattern)!, name = Path.GetFileName(pattern);
        if (folder.Contains('*') || name.Trim('*').Length < 4)
            yield break;
        if (!name.Contains('*'))
        {
            yield return pattern;
            yield break;
        }

        foreach (var item in Files.Folders(folder).Concat(Files.FilesIn(folder)))
            if (System.IO.Enumeration.FileSystemName.MatchesSimpleExpression(name, Path.GetFileName(item), ignoreCase: false))
                yield return item;
    }

    // Linux

    private async Task LinuxAsync(CancellationToken stop)
    {
        string home = _paths.Home;
        switch (_app.Source)
        {
            case AppSource.Gone when _app.Location is { } lost:
                foreach (var (folder, starts) in new[] { (Path.Combine(_paths.DataHome, "applications"), false), (Path.Combine(_paths.ConfigHome, "autostart"), true) })
                    foreach (var file in Files.FilesIn(folder))
                        if (file.EndsWith(".desktop", StringComparison.Ordinal) && DesktopEntry.Read(file)?.ProgramPath == lost)
                            // An empty folder can also be the place of a stick that is not connected.
                            Add(starts ? LeftoverKind.StartupEntry : LeftoverKind.Shortcut, file, Files.IsEmptyFolder(Path.GetDirectoryName(lost)!) ? Confidence.Likely : Confidence.Sure, "It opens an app that is gone.");
                break;
            case AppSource.Gone when _app.SystemName is { } id:
                Add(LeftoverKind.Folder, Path.Combine(home, ".var", "app", id), Confidence.Likely, "Flatpak kept the data of this app in it, and the app is not installed.");
                Add(LeftoverKind.Folder, Path.Combine(home, "snap", id), Confidence.Likely, "Snap kept the data of this app in it, and the app is not installed.");
                return;
            case AppSource.Flatpak:
                if (!others.Any(other => other.Source == AppSource.Flatpak && other.SystemName == _app.SystemName))
                    Add(LeftoverKind.Folder, Path.Combine(home, ".var", "app", _app.SystemName!), Confidence.Sure, "Flatpak keeps the data of this app in it.");
                break;
            case AppSource.Snap:
                Add(LeftoverKind.Folder, Path.Combine(home, "snap", _app.SystemName!), Confidence.Sure, "Snap keeps the data of this app in it.");
                break;
            case AppSource.AppImage:
                Add(LeftoverKind.File, _app.Location!, Confidence.Sure, "It is the app itself.");
                foreach (var file in Files.FilesIn(Path.Combine(_paths.DataHome, "applications")))
                    if (file.EndsWith(".desktop", StringComparison.Ordinal) && DesktopEntry.Read(file)?.ProgramPath == _app.Location)
                        Add(LeftoverKind.Shortcut, file, Confidence.Sure, "It opens the app from the menu.");
                break;
            case AppSource.Package when _app.Manager == "apt":
                // "rc" is removed with its settings still there.
                var state = await computer.Commands.RunAsync("dpkg-query", ["-W", "-f", "${db:Status-Status}", _app.SystemName!], stop).ConfigureAwait(false);
                if (state.Output.Trim() == "config-files")
                    Add(LeftoverKind.PackageSettings, _app.SystemName!, Confidence.Likely, "The package manager kept the settings of the app for the whole computer. It deletes them for good, so they can't be put back.", admin: true, detail: "apt");
                break;
        }

        // Flatpak and Snap keep everything of an app in one place.
        if (_app.Source is AppSource.Flatpak or AppSource.Snap)
            return;
        _packages = await new LinuxApps(computer).PackageNamesAsync(stop).ConfigureAwait(false);
        Shelf(_paths.ConfigHome, publishers: false);
        Shelf(_paths.DataHome, publishers: false);
        Shelf(_paths.CacheHome, publishers: false);
        Shelf(Path.Combine(home, ".local", "state"), publishers: false);
        foreach (var file in Files.FilesIn(_paths.ConfigHome))
            if (Path.GetFileName(file) is var name && (name.EndsWith("rc", StringComparison.Ordinal) || name.EndsWith(".conf", StringComparison.Ordinal)) && Rate(name.EndsWith(".conf", StringComparison.Ordinal) ? name[..^5] : name[..^2]) is { Confidence: Confidence.Sure } rated)
                Add(LeftoverKind.File, file, rated.Confidence, rated.Reason);
        foreach (var folder in Files.Folders(home))
            if (Path.GetFileName(folder) is ['.', _, _, _, ..] name && Rate(name[1..]) is { } rated)
                Add(LeftoverKind.Folder, folder, rated.Confidence == Confidence.Sure ? Confidence.Likely : rated.Confidence, rated.Reason);

        foreach (var file in Files.FilesIn(Path.Combine(_paths.ConfigHome, "autostart")))
            if (file.EndsWith(".desktop", StringComparison.Ordinal) && DesktopEntry.Read(file)?.Program is { } program && IsProgram(program))
                Add(LeftoverKind.StartupEntry, file, Confidence.Sure, "It starts the app when you sign in.");
        foreach (var file in Files.FilesIn(Path.Combine(_paths.ConfigHome, "systemd", "user")))
            if (file.EndsWith(".service", StringComparison.Ordinal) && ServiceProgram(file) is { } program && IsProgram(program))
                Add(LeftoverKind.StartupEntry, file, Confidence.Sure, "It runs the app in the background.");
    }

    /// <summary>Whether this command is the app's: only when it no longer exists, or it is the AppImage itself.</summary>
    private bool IsProgram(string program)
    {
        if (_app.Source == AppSource.AppImage)
            return program == _app.Location;
        string name = Path.GetFileName(program);
        return footprint.Aliases.Contains(name, StringComparer.Ordinal) && ClaimedBy(name) is null && !File.Exists(_paths.InRoot(program.StartsWith('/') ? program : "/usr/bin/" + program));
    }

    private static string? ServiceProgram(string file)
    {
        try
        {
            return File.ReadLines(file).Where(line => line.StartsWith("ExecStart=", StringComparison.Ordinal)).Select(line => DesktopEntry.Words(line[10..].TrimStart('-', '@', '+', '!', ':')).FirstOrDefault()).FirstOrDefault();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }
}
