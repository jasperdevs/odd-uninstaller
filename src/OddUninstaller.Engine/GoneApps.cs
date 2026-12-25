using OddUninstaller.Engine.Linux;
using OddUninstaller.Engine.Mac;
using OddUninstaller.Engine.Windows;

namespace OddUninstaller.Engine;

/// <summary>
/// Apps that are not there any more, but left something behind: they were removed without this app, or their folder was
/// just deleted. Something counts as a trace of one only when it leads to a program whose whole folder is gone, or has the
/// identifier of an app that is not installed. Folders that nobody seems to own are not traces: they could be anything.
/// </summary>
internal sealed class GoneApps(Computer computer, IReadOnlyList<InstalledApp> installed)
{
    private readonly SystemPaths _paths = computer.Paths;
    private readonly Protection _protection = computer.Protection;
    private readonly Dictionary<string, InstalledApp> _gone = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>One that somebody knows the name of. What is found by it is only likely, because nothing leads to the app.</summary>
    public static InstalledApp Called(string name) => new() { Id = "gone:" + name, Name = name, Source = AppSource.Gone };

    public async Task<IReadOnlyList<InstalledApp>> FindAsync(CancellationToken stop)
    {
        switch (computer.Kind)
        {
            case SystemKind.Windows: Windows(stop); break;
            case SystemKind.Mac: await MacAsync(stop).ConfigureAwait(false); break;
            default: Linux(); break;
        }

        return [.. _gone.Values.OrderBy(app => app.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    /// <summary>The app whose folder is gone. The first one who tells its name is right: entries come before shortcuts.</summary>
    private void Dead(string? program, string name, InstalledApp? entry = null)
    {
        if (program is null || name.Trim().Length == 0)
            return;
        string? folder;
        try
        {
            program = Environment.ExpandEnvironmentVariables(program.Trim('"', ' '));
            if (!Path.IsPathFullyQualified(program) || File.Exists(program) || !Files.StaysConnected(program))
                return;
            folder = Files.GoneFolder(Path.GetFullPath(program));
            if (folder is not null && entry is not null && !WasIn(folder, Path.GetFullPath(program), entry))
                return;
        }
        catch (ArgumentException) { return; }
        if (folder is null || _protection.Refuse(folder) is not null || _gone.ContainsKey(folder))
            return;
        _gone[folder] = entry is null ? Called(Names.WithoutVersion(name)) with { Id = "gone:" + folder, Location = folder } : entry with { Source = AppSource.Gone, Location = folder };
    }

    /// <summary>
    /// Whether the folder that is gone was that of the app. Many uninstallers are kept somewhere else, like in Package Cache,
    /// and when something cleans that up, the app is still there.
    /// </summary>
    private bool WasIn(string gone, string program, InstalledApp entry)
    {
        if (entry.Places.Any(File.Exists) || entry.IconPath is { } icon && File.Exists(WindowsApps.IconFile(icon)))
            return false;
        if (computer.Registry.Text(entry.RegistryKey!, "InstallLocation")?.Trim(' ', '"') is { Length: > 3 } said)
            return Path.IsPathFullyQualified(said) && !Files.Exists(said) && (_protection.IsInside(program, said) || Files.GoneFolder(Path.Combine(said, "x")) is not null);
        for (var folder = Path.GetDirectoryName(program); folder is not null && folder.Length >= gone.Length; folder = Path.GetDirectoryName(folder))
            if (WindowsApps.NameFits(Path.GetFileName(folder), entry.Name, entry.Publisher))
                return true;
        return false;
    }

    private static string? Program(string? command) => UninstallCommand.Split(command, File.Exists)?.Program;

    private void Windows(CancellationToken stop)
    {
        var registry = computer.Registry;
        foreach (var app in installed)
            // Windows itself removes one of its own installer, also when its files are gone.
            if (app is { Source: AppSource.Program, MsiProductCode: null, Location: null, IsProtected: false })
                Dead(Program(app.UninstallCommand), app.Name, app);
        foreach (var hive in (string[])["HKCU", "HKLM", "HKLM32"])
        {
            string current = hive + @"\Software\Microsoft\Windows\CurrentVersion\";
            foreach (var value in registry.Values(current + "Run"))
                if (value is { Name.Length: > 0, Data: string command })
                    Dead(Program(command), value.Name);
            foreach (var name in registry.SubKeys(current + "App Paths"))
                Dead(registry.Text($@"{current}App Paths\{name}", ""), Path.GetFileNameWithoutExtension(name));
        }

        stop.ThrowIfCancellationRequested();
        foreach (var (root, deep) in new[] { (Path.Combine(_paths.StartMenu, "Programs"), true), (Path.Combine(_paths.CommonStartMenu, "Programs"), true), (_paths.Desktop, false), (_paths.CommonDesktop, false) })
            foreach (var file in root.Length == 0 ? [] : deep ? Files.AllFiles(root, stop, limit: 5000).Select(file => file.FullName) : Files.FilesIn(root))
                if (file.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) && ShortcutFile.Target(file) is { } target && target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    // "Uninstall Inkwell" is not what it is called.
                    Dead(target, Path.GetFileNameWithoutExtension(file) is var name && name.Contains("uninstall", StringComparison.OrdinalIgnoreCase) ? Path.GetFileNameWithoutExtension(target) : name);
        const string services = @"HKLM\SYSTEM\CurrentControlSet\Services";
        foreach (var name in registry.SubKeys(services))
            if (registry.Text($@"{services}\{name}", "ImagePath") is { Length: > 0 } image && image.Contains(".exe", StringComparison.OrdinalIgnoreCase))
                Dead(Program(image.StartsWith(@"\??\", StringComparison.Ordinal) ? image[4..] : image), registry.Text($@"{services}\{name}", "DisplayName") is { Length: > 0 } shown && shown[0] != '@' ? shown : name);
    }

    /// <summary>Where macOS keeps a folder or file for each app, called by its identifier.</summary>
    private static readonly string[] ByIdentifier = ["Containers", "Saved Application State", "HTTPStorages", "WebKit", "Application Scripts"];

    private async Task MacAsync(CancellationToken stop)
    {
        foreach (var folder in new[] { Path.Combine(_paths.Library, "LaunchAgents"), _paths.InRoot("/Library/LaunchAgents"), _paths.InRoot("/Library/LaunchDaemons") })
            foreach (var file in Files.FilesIn(folder))
                if (file.EndsWith(".plist", StringComparison.OrdinalIgnoreCase) && PropertyList.Read(file) is { } job
                    && (job.Text("Program") ?? (job.TryGetValue("ProgramArguments", out var words) && words is List<object> { Count: > 0 } list ? list[0] as string : null)) is { } program
                    // Only an app: a tool in /usr/local can be gone for a moment while it is updated.
                    && program.IndexOf(".app/", StringComparison.OrdinalIgnoreCase) is > 0 and var end && _paths.InRoot(program[..(end + 4)]) is var bundle && Files.IsGone(bundle))
                    _gone.TryAdd(bundle, Called(Path.GetFileNameWithoutExtension(bundle)) with { Id = "gone:" + bundle, Location = bundle });

        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var place in ByIdentifier)
            foreach (var item in Files.Folders(Path.Combine(_paths.Library, place)))
                if (Identifier(Path.GetFileName(item)) is { } id)
                    ids.Add(id);
        // Only when it knows one that is here for sure, it can be believed about the others.
        if (ids.Count == 0 || installed.FirstOrDefault(app => app is { Source: AppSource.MacApp, SystemName: not null }) is not { } here || await AskAsync(here.SystemName!).ConfigureAwait(false) is not { Length: > 0 })
            return;
        // com.foo.app.helper goes with com.foo.app.
        foreach (var id in ids.Where(id => !ids.Any(other => id.Length > other.Length && id.StartsWith(other + ".", StringComparison.OrdinalIgnoreCase))).Take(300))
        {
            stop.ThrowIfCancellationRequested();
            // An app can be anywhere on a Mac. Spotlight knows them all, and when it does not answer nothing is said.
            if (await AskAsync(id).ConfigureAwait(false) is "")
                _gone.TryAdd(id, Called(Said(id)) with { Id = "gone:" + id, SystemName = id });
        }

        async Task<string?> AskAsync(string id) =>
            await computer.Commands.RunAsync("mdfind", [$"kMDItemCFBundleIdentifier == '{id}'c"], stop, TimeSpan.FromSeconds(10)).ConfigureAwait(false) is { Ok: true } known ? known.Output.Trim() : null;
    }

    /// <summary>The identifier in a name like com.foo.app.savedState, when it can only be that of an app that is not here.</summary>
    private string? Identifier(string name)
    {
        if (name.EndsWith(".savedState", StringComparison.OrdinalIgnoreCase))
            name = name[..^11];
        var parts = name.Split('.');
        if (parts.Length < 3 || !name.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_') || parts.Any(part => part.Length == 0) || parts[0].Length is < 2 or > 6 || parts[1].Equals("apple", StringComparison.OrdinalIgnoreCase))
            return null;
        // Parts of an app have identifiers of their own that begin like its own. So the whole maker has to be gone.
        string maker = parts[0] + "." + parts[1] + ".";
        return installed.Any(app => app.SystemName?.StartsWith(maker, StringComparison.OrdinalIgnoreCase) == true) ? null : name;
    }

    /// <summary>com.foo.inkwell-mac is Inkwell. The last part is the name, unless it says nothing.</summary>
    private static string Said(string id)
    {
        var parts = id.Split('.');
        string name = parts[^1].Length > 2 && Names.IsDistinctive(parts[^1]) ? parts[^1] : parts[^2];
        return char.ToUpperInvariant(name[0]) + name[1..];
    }

    private void Linux()
    {
        // When Flatpak or Snap don't answer, their apps are not in the list, and all of them would look gone.
        if (computer.Commands.Has("flatpak") && installed.Any(app => app.Source == AppSource.Flatpak))
            foreach (var folder in Files.Folders(Path.Combine(_paths.Home, ".var", "app")))
                if (Path.GetFileName(folder) is var id && id.Count(c => c == '.') >= 2 && !installed.Any(app => app.Source == AppSource.Flatpak && app.SystemName == id))
                    _gone.TryAdd(folder, Called(Said(id)) with { Id = "gone:" + folder, SystemName = id });
        if (computer.Commands.Has("snap") && installed.Any(app => app.Source == AppSource.Snap))
            foreach (var folder in Files.Folders(Path.Combine(_paths.Home, "snap")))
                if (Path.GetFileName(folder) is var name && Files.Exists(Path.Combine(folder, "common")) && !installed.Any(app => app.Source == AppSource.Snap && app.SystemName == name) && !Files.Exists(_paths.InRoot("/snap/" + name)))
                    _gone.TryAdd(folder, Called(name) with { Id = "gone:" + folder, SystemName = name });
        foreach (var folder in new[] { Path.Combine(_paths.DataHome, "applications"), Path.Combine(_paths.ConfigHome, "autostart") })
            foreach (var file in Files.FilesIn(folder))
                if (file.EndsWith(".desktop", StringComparison.Ordinal) && DesktopEntry.Read(file) is { ProgramPath: { } program } entry && program.StartsWith(_paths.Home + Path.DirectorySeparatorChar, StringComparison.Ordinal) && Files.IsGone(program))
                    _gone.TryAdd(program, Called(Names.WithoutVersion(entry.Name)) with { Id = "gone:" + program, Location = program });
    }
}
