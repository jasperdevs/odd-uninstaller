using System.Globalization;

namespace OddUninstaller.Engine.Linux;

/// <summary>
/// Apps from the package manager of the distribution, Flatpak, Snap and AppImages. Of the packages only those are shown
/// that have an app in the menu: the thousand others are parts of the system.
/// </summary>
public sealed class LinuxApps(Computer computer) : IAppSource
{
    private readonly ICommands _commands = computer.Commands;

    public async Task<IReadOnlyList<InstalledApp>> ListAsync(CancellationToken stop)
    {
        var parts = await Task.WhenAll(PackagesAsync(stop), FlatpaksAsync(stop), SnapsAsync(stop), Task.Run(() => AppImages().ToList(), stop)).ConfigureAwait(false);
        return [.. parts.SelectMany(part => part)];
    }

    /// <summary>Which package manager this distribution has.</summary>
    public string? PackageManager => _manager ??= _commands.Has("dpkg-query") && _commands.Has("apt-get") ? "apt" : _commands.Has("pacman") ? "pacman" : _commands.Has("rpm") ? _commands.Has("dnf") ? "dnf" : _commands.Has("zypper") ? "zypper" : null : null;
    private string? _manager;

    private async Task<List<InstalledApp>> PackagesAsync(CancellationToken stop)
    {
        var apps = new List<InstalledApp>();
        if (PackageManager is not { } manager)
            return apps;
        var entries = Files.FilesIn(computer.Paths.InRoot("/usr/share/applications")).Where(file => file.EndsWith(".desktop", StringComparison.Ordinal)).Select(DesktopEntry.Read).OfType<DesktopEntry>().Where(entry => !entry.Hidden).ToList();
        if (entries.Count == 0)
            return apps;

        var owners = await OwnersAsync(manager, entries, stop).ConfigureAwait(false);
        var details = await DetailsAsync(manager, [.. owners.Values.Distinct()], stop).ConfigureAwait(false);
        foreach (var package in entries.Where(entry => owners.ContainsKey(entry.Path)).GroupBy(entry => owners[entry.Path]))
        {
            if (!details.TryGetValue(package.Key, out var known))
                continue;
            // A package with several apps, like LibreOffice's parts, is called what its main one is.
            var main = package.OrderByDescending(entry => Names.Key(entry.Name) == Names.Key(package.Key)).ThenBy(entry => entry.Name.Length).First();
            apps.Add(known with
            {
                Name = main.Name,
                IconPath = main.Icon,
                Location = null,
                Programs = [.. package.Select(entry => entry.Program).OfType<string>().Select(program => Path.GetFileName(program)!).Append(Path.GetFileNameWithoutExtension(main.Path)).Distinct()],
            });
        }

        return apps;
    }

    private async Task<Dictionary<string, string>> OwnersAsync(string manager, List<DesktopEntry> entries, CancellationToken stop)
    {
        var owners = new Dictionary<string, string>(StringComparer.Ordinal);
        string Real(DesktopEntry entry) => "/usr/share/applications/" + Path.GetFileName(entry.Path);
        var byPath = entries.ToDictionary(Real, entry => entry.Path);
        foreach (var some in entries.Chunk(200))
        {
            string[] files = [.. some.Select(Real)];
            switch (manager)
            {
                case "apt":
                    // "firefox:amd64: /usr/share/applications/firefox.desktop"
                    foreach (var line in (await _commands.RunAsync("dpkg-query", ["-S", .. files], stop).ConfigureAwait(false)).Lines.Split('\n'))
                        if (line.LastIndexOf(": /", StringComparison.Ordinal) is > 0 and var at && !line.StartsWith("diversion", StringComparison.Ordinal) && byPath.TryGetValue(line[(at + 2)..], out var file))
                            owners[file] = line[..at].Split(',')[0].Split(':')[0].Trim();
                    break;
                case "pacman":
                    // One name for each file, and the ones nobody owns are only in the errors. So each is asked with its name.
                    foreach (var line in (await _commands.RunAsync("pacman", ["-Qo", .. files], stop).ConfigureAwait(false)).Lines.Split('\n'))
                        if (line.IndexOf(" is owned by ", StringComparison.Ordinal) is > 0 and var owned && byPath.TryGetValue(line[..owned], out var file))
                            owners[file] = line[(owned + 13)..].Split(' ')[0];
                    break;
                default:
                    foreach (var line in (await _commands.RunAsync("rpm", ["-qf", "--qf", @"[%{=NAME}\t%{FILENAMES}\n]", .. files], stop).ConfigureAwait(false)).Lines.Split('\n'))
                        if (line.Split('\t') is [var name, var path] && byPath.TryGetValue(path, out var file))
                            owners[file] = name;
                    break;
            }
        }

        return owners;
    }

    private async Task<Dictionary<string, InstalledApp>> DetailsAsync(string manager, string[] packages, CancellationToken stop)
    {
        var all = new Dictionary<string, InstalledApp>(StringComparer.Ordinal);
        InstalledApp Make(string name, string? version, long? size, DateTime? date, string? publisher, bool essential) => new()
        {
            Id = "package:" + name,
            Name = name,
            Source = AppSource.Package,
            Manager = manager,
            SystemName = name,
            Version = version,
            SizeBytes = size,
            InstalledOn = date,
            Publisher = publisher,
            NeedsAdmin = true,
            ProtectedBecause = essential || Protection.IsSystemPackage(name) ? "Your system needs it." : null,
        };

        if (packages.Length == 0)
            return all;
        if (manager == "apt")
        {
            foreach (var line in (await _commands.RunAsync("dpkg-query", ["-W", "-f", @"${Package}\t${Version}\t${Installed-Size}\t${Essential}\t${Priority}\t${db:Status-Status}\n", .. packages], stop).ConfigureAwait(false)).Lines.Split('\n'))
                if (line.Split('\t') is [var name, var version, var size, var essential, var priority, "installed", ..])
                {
                    string list = new[] { name + ".list", name + ":amd64.list", name + ":arm64.list" }.Select(file => computer.Paths.InRoot("/var/lib/dpkg/info/" + file)).FirstOrDefault(File.Exists) ?? "";
                    all[name] = Make(name, version, long.TryParse(size, out var kilobytes) ? kilobytes * 1024 : null, list.Length > 0 ? File.GetLastWriteTime(list) : null, null, essential == "yes" || priority is "required" or "important");
                }
        }
        else if (manager == "pacman")
        {
            string? name = null, version = null, date = null, size = null;
            foreach (var line in (await _commands.RunAsync("pacman", ["-Qi", .. packages], stop).ConfigureAwait(false)).Lines.Split('\n').Append(""))
            {
                if (line.Length == 0 && name is not null)
                {
                    all[name] = Make(name, version, ParseSize(size), DateTime.TryParse(date, CultureInfo.InvariantCulture, DateTimeStyles.None, out var when) || DateTime.TryParseExact(date?.Length > 24 ? date[..19] + date[^5..] : date, "ddd MMM d HH:mm:ss yyyy", CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out when) ? when : null, null, false);
                    name = null;
                }

                int at = line.IndexOf(" : ", StringComparison.Ordinal);
                if (at < 0)
                    continue;
                string value = line[(at + 3)..].Trim();
                switch (line[..at].Trim())
                {
                    case "Name": name = value; break;
                    case "Version": version = value; break;
                    case "Installed Size": size = value; break;
                    case "Install Date": date = value; break;
                }
            }
        }
        else
        {
            var guarded = ProtectedByDnf();
            foreach (var line in (await _commands.RunAsync("rpm", ["-q", "--qf", @"%{NAME}\t%{VERSION}-%{RELEASE}\t%{SIZE}\t%{INSTALLTIME}\t%{VENDOR}\n", .. packages], stop).ConfigureAwait(false)).Lines.Split('\n'))
                if (line.Split('\t') is [var name, var version, var size, var time, var vendor])
                    all[name] = Make(name, version, long.TryParse(size, out var bytes) ? bytes : null, long.TryParse(time, out var seconds) ? DateTimeOffset.FromUnixTimeSeconds(seconds).LocalDateTime : null, vendor is "(none)" or "" ? null : vendor, guarded.Contains(name));
        }

        return all;
    }

    /// <summary>The names of all packages, also of those that are not apps.</summary>
    public async Task<IReadOnlyList<string>> PackageNamesAsync(CancellationToken stop)
    {
        if (PackageManager is not { } manager)
            return [];
        var answer = await (manager switch
        {
            "apt" => _commands.RunAsync("dpkg-query", ["-W", "-f", @"${Package}\t${db:Status-Status}\n"], stop),
            "pacman" => _commands.RunAsync("pacman", ["-Qq"], stop),
            _ => _commands.RunAsync("rpm", ["-qa", "--qf", @"%{NAME}\n"], stop),
        }).ConfigureAwait(false);
        return [.. answer.Lines.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => line.Split('\t')).Where(parts => parts.Length == 1 || parts[^1] == "installed").Select(parts => parts[0])];
    }

    private HashSet<string> ProtectedByDnf()
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var file in Files.FilesIn(computer.Paths.InRoot("/etc/dnf/protected.d")))
            try { names.UnionWith(File.ReadLines(file).Select(line => line.Trim()).Where(line => line.Length > 0 && line[0] != '#')); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return names;
    }

    /// <summary>"12.5 MiB", "1.2 GB", "843.1 MB" with the odd space Flatpak puts in it.</summary>
    internal static long? ParseSize(string? text)
    {
        if (text?.Replace('\u00A0', ' ').Replace('\u202F', ' ').Split(' ', StringSplitOptions.RemoveEmptyEntries) is not [var number, var unit, ..] || !double.TryParse(number.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
            return null;
        double step = unit.Contains('i') ? 1024 : 1000;
        int power = char.ToUpperInvariant(unit[0]) switch { 'K' => 1, 'M' => 2, 'G' => 3, 'T' => 4, _ => 0 };
        return (long)(value * Math.Pow(step, power));
    }

    private async Task<List<InstalledApp>> FlatpaksAsync(CancellationToken stop)
    {
        var apps = new List<InstalledApp>();
        if (!_commands.Has("flatpak"))
            return apps;
        foreach (var line in (await _commands.RunAsync("flatpak", ["list", "--app", "--columns=application,name,version,size,installation,origin"], stop).ConfigureAwait(false)).Lines.Split('\n'))
        {
            if (line.Split('\t') is not [var id, var name, var version, var size, var installation, var origin] || !id.Contains('.'))
                continue;
            string root = installation == "user" ? Path.Combine(computer.Paths.DataHome, "flatpak") : computer.Paths.InRoot("/var/lib/flatpak");
            string folder = Path.Combine(root, "app", id);
            apps.Add(new InstalledApp
            {
                Id = $"flatpak:{installation}:{id}",
                Name = name.Length > 0 ? name : id,
                Source = AppSource.Flatpak,
                Manager = installation,
                SystemName = id,
                Version = version.Length > 0 ? version : null,
                Publisher = origin.Length > 0 ? origin : null,
                SizeBytes = ParseSize(size),
                InstalledOn = Directory.Exists(folder) ? Directory.GetLastWriteTime(folder) : null,
                IconPath = Path.Combine(root, "exports", "share", "icons", "hicolor", "128x128", "apps", id + ".png"),
                NeedsAdmin = installation != "user",
            });
        }

        return apps;
    }

    private async Task<List<InstalledApp>> SnapsAsync(CancellationToken stop)
    {
        var apps = new List<InstalledApp>();
        if (!_commands.Has("snap"))
            return apps;
        // Name  Version  Rev  Tracking  Publisher  Notes
        foreach (var line in (await _commands.RunAsync("snap", ["list"], stop).ConfigureAwait(false)).Lines.Split('\n').Skip(1))
        {
            if (line.Split(' ', StringSplitOptions.RemoveEmptyEntries) is not [var name, var version, var revision, _, var publisher, var notes, ..])
                continue;
            var kinds = notes.Split(',');
            if (kinds.Any(kind => kind is "base" or "core" or "snapd" or "kernel" or "gadget" or "os") || name is "snapd" or "bare" || name.EndsWith("-themes", StringComparison.Ordinal) || name.StartsWith("gnome-", StringComparison.Ordinal) && name.Any(char.IsDigit) || name.StartsWith("kf5-", StringComparison.Ordinal) || name.StartsWith("mesa-", StringComparison.Ordinal))
                continue;
            string file = computer.Paths.InRoot($"/var/lib/snapd/snaps/{name}_{revision}.snap");
            var entry = Files.FilesIn(computer.Paths.InRoot("/var/lib/snapd/desktop/applications")).Where(path => Path.GetFileName(path).StartsWith(name + "_", StringComparison.Ordinal)).Select(DesktopEntry.Read).FirstOrDefault(found => found is { Hidden: false });
            apps.Add(new InstalledApp
            {
                Id = "snap:" + name,
                Name = entry?.Name ?? name,
                Source = AppSource.Snap,
                Manager = "snap",
                SystemName = name,
                Version = version,
                Publisher = publisher.TrimEnd('*', '\u2713') is { Length: > 0 } who and not "-" ? who : null,
                SizeBytes = File.Exists(file) ? new FileInfo(file).Length : null,
                InstalledOn = File.Exists(file) ? File.GetLastWriteTime(file) : null,
                IconPath = entry?.Icon,
                NeedsAdmin = true,
            });
        }

        return apps;
    }

    private IEnumerable<InstalledApp> AppImages()
    {
        string home = computer.Paths.Home;
        var entries = Files.FilesIn(Path.Combine(computer.Paths.DataHome, "applications")).Where(file => file.EndsWith(".desktop", StringComparison.Ordinal)).Select(DesktopEntry.Read).OfType<DesktopEntry>().ToList();
        foreach (var folder in new[] { Path.Combine(home, "Applications"), Path.Combine(home, "AppImages"), Path.Combine(home, ".local", "bin"), Path.Combine(home, "bin"), Path.Combine(home, "Downloads"), Path.Combine(home, "Desktop"), computer.Paths.InRoot("/opt") })
            foreach (var file in Files.FilesIn(folder))
                if (file.EndsWith(".AppImage", StringComparison.OrdinalIgnoreCase) && !Files.IsLink(file))
                    yield return ReadAppImage(file, entries);
    }

    public static InstalledApp ReadAppImage(string file, IReadOnlyList<DesktopEntry>? entries = null)
    {
        var info = new FileInfo(file);
        var entry = entries?.FirstOrDefault(one => one.Program == file);
        string stem = Path.GetFileNameWithoutExtension(file);
        // Foo-1.2.3-x86_64.AppImage
        var words = stem.Split('-', '_', ' ').ToList();
        int cut = words.FindIndex(1, word => word.Length > 0 && (char.IsDigit(word[0]) || word is "x86" or "x64" or "amd64" or "arm64" or "aarch64" or "linux" or "Linux" or "latest" or "stable" || word.Length > 1 && word[0] == 'v' && char.IsDigit(word[1])));
        string name = entry?.Name ?? string.Join(' ', cut > 0 ? words.Take(cut) : words);
        return new InstalledApp
        {
            Id = "appimage:" + file,
            Name = name,
            Source = AppSource.AppImage,
            Version = cut > 0 && words[cut].TrimStart('v') is { Length: > 0 } version && char.IsDigit(version[0]) ? version : null,
            SizeBytes = info.Exists ? info.Length : null,
            InstalledOn = info.Exists ? info.LastWriteTime : null,
            Location = file,
            IconPath = entry?.Icon,
            SystemName = name,
        };
    }

    // Removing

    /// <summary>Asks the package manager what would go, without changing anything.</summary>
    public async Task<RemovalPlan> PlanAsync(InstalledApp app, CancellationToken stop)
    {
        string name = app.SystemName!;
        if (app.Source != AppSource.Package)
            return new RemovalPlan();
        List<string> also;
        switch (app.Manager)
        {
            case "apt":
                var test = await _commands.RunAsync("apt-get", ["-s", "remove", name], stop).ConfigureAwait(false);
                if (!test.Ok)
                    return new RemovalPlan { Refused = "The package manager can't remove it right now." };
                also = [.. test.Lines.Split('\n').Where(line => line.StartsWith("Remv ", StringComparison.Ordinal)).Select(line => line.Split(' ')[1])];
                break;
            case "pacman":
                var targets = await _commands.RunAsync("pacman", ["-Rp", "--print-format", "%n", name], stop).ConfigureAwait(false);
                if (!targets.Ok)
                    return new RemovalPlan { Refused = "Other packages need it: " + Join((targets.Error + "\n" + targets.Lines).Split('\n').Where(line => line.Contains("required by", StringComparison.Ordinal)).Select(line => line[(line.LastIndexOf("required by", StringComparison.Ordinal) + 11)..].Trim())) };
                also = [.. targets.Lines.Split('\n', StringSplitOptions.RemoveEmptyEntries)];
                break;
            default:
                var needed = await _commands.RunAsync("rpm", ["-e", "--test", name], stop).ConfigureAwait(false);
                if (!needed.Ok)
                    return new RemovalPlan { Refused = "Other packages need it: " + Join((needed.Error + "\n" + needed.Lines).Split('\n').Where(line => line.Contains("(installed)", StringComparison.Ordinal)).Select(line => line[(line.LastIndexOf("(installed)", StringComparison.Ordinal) + 11)..].Trim())) };
                also = [];
                break;
        }

        also.Remove(name);
        if (also.Where(Protection.IsSystemPackage).ToList() is { Count: > 0 } system)
            return new RemovalPlan { Refused = "Your system would lose parts it needs: " + Join(system), AlsoRemoved = also };
        if (app.Manager == "apt" && also.Count > 0)
            foreach (var line in (await _commands.RunAsync("dpkg-query", ["-W", "-f", @"${Package}\t${Essential}\t${Priority}\n", .. also], stop).ConfigureAwait(false)).Lines.Split('\n'))
                if (line.Split('\t') is [var other, var essential, var priority] && (essential == "yes" || priority is "required" or "important"))
                    return new RemovalPlan { Refused = "Your system would lose parts it needs: " + other, AlsoRemoved = also };
        return new RemovalPlan { AlsoRemoved = also };
    }

    private static string Join(IEnumerable<string> names) => string.Join(", ", names.Where(name => name.Length > 0).Distinct().Take(8));

    /// <summary>The command that removes it, and whether it needs an administrator.</summary>
    public (string Command, string[] Arguments, bool Admin) RemoveCommand(InstalledApp app) => (app.Source, app.Manager) switch
    {
        // "--" so that a name can never be read as an option.
        (AppSource.Package, "apt") => ("apt-get", ["remove", "-y", "--", app.SystemName!], true),
        (AppSource.Package, "pacman") => ("pacman", ["-R", "--noconfirm", "--", app.SystemName!], true),
        (AppSource.Package, "dnf") => ("dnf", ["remove", "-y", "--setopt=clean_requirements_on_remove=False", app.SystemName!], true),
        (AppSource.Package, "zypper") => ("zypper", ["--non-interactive", "remove", "--no-clean-deps", app.SystemName!], true),
        // These two ask for the password by themselves.
        (AppSource.Flatpak, var where) => ("flatpak", where is "user" or "system" ? ["uninstall", "-y", "--" + where, app.SystemName!] : ["uninstall", "-y", "--installation=" + where, app.SystemName!], false),
        (AppSource.Snap, _) => ("snap", ["remove", app.SystemName!], true),
        _ => throw new NotSupportedException("Not a package: " + app.Id),
    };
}
