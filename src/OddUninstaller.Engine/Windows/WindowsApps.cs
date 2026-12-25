using System.Globalization;
using System.Text.Json;

namespace OddUninstaller.Engine.Windows;

/// <summary>Apps from the Store. Windows answers this through its own interface, which only the Windows build has.</summary>
public interface IStoreApps
{
    IReadOnlyList<InstalledApp> List();
    Task<UninstallOutcome> RemoveAsync(string packageFullName, CancellationToken stop);
}

/// <summary>A program that Windows does not list, with the name and the key of the one it is a part of.</summary>
public sealed record HiddenProgram(InstalledApp App, string? ParentName, string? ParentKey);

/// <summary>The list of what is installed on Windows.</summary>
public sealed class WindowsApps(Computer computer, IStoreApps? store) : IAppSource
{
    private const string Uninstall = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";
    private static readonly string[] Roots = [@"HKLM\" + Uninstall, @"HKLM32\" + Uninstall, @"HKCU\" + Uninstall];
    private readonly IRegistry _registry = computer.Registry;

    public Task<IReadOnlyList<InstalledApp>> ListAsync(CancellationToken stop) => Task.Run<IReadOnlyList<InstalledApp>>(() =>
    {
        var fromStore = store is null ? null : Task.Run(store.List, stop);
        var apps = Programs(LastUsed());
        apps.AddRange(fromStore?.GetAwaiter().GetResult() ?? []);
        stop.ThrowIfCancellationRequested();
        apps.AddRange(Scoop());
        return apps;
    }, stop);

    private List<InstalledApp> Programs(Dictionary<string, DateTime> used)
    {
        var apps = new List<InstalledApp>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var root in Roots)
            foreach (var name in _registry.SubKeys(root))
                if (Read(root + "\\" + name, name, used) is { } app && seen.Add($"{app.Name}|{app.Version}|{app.UninstallCommand}|{(root.StartsWith("HKCU", StringComparison.Ordinal) ? "me" : "all")}"))
                    apps.Add(app);
        return apps;
    }

    /// <summary>
    /// What Windows does not show in its list either: parts of other programs, and what its maker hides. They are never
    /// offered, but their folders are not the leftovers of another app.
    /// </summary>
    public IReadOnlyList<HiddenProgram> Hidden()
    {
        var hidden = new List<HiddenProgram>();
        foreach (var root in Roots)
            foreach (var name in _registry.SubKeys(root))
            {
                string key = root + "\\" + name;
                if (_registry.Text(key, "DisplayName")?.Trim() is not { Length: > 0 } || !IsHidden(key, name, _registry.Text(key, "UninstallString"), _registry.Text(key, "QuietUninstallString")))
                    continue;
                if (Read(key, name, [], alsoHidden: true) is { } found)
                    hidden.Add(new HiddenProgram(found, _registry.Text(key, "ParentDisplayName"), _registry.Text(key, "ParentKeyName")));
            }

        return hidden;
    }

    /// <summary>All of them but the app itself and its own parts.</summary>
    public static IEnumerable<InstalledApp> Beside(InstalledApp app, IReadOnlyList<HiddenProgram> hidden)
    {
        string own = Names.AppKey(app.Name);
        return hidden.Where(one => !(app.RegistryKey is not null && app.RegistryKey.Equals(one.App.RegistryKey, StringComparison.OrdinalIgnoreCase)) && Names.AppKey(one.App.Name) != own
            && !(one.ParentName is not null && Names.Same(one.ParentName, app.Name)) && !(app.SystemName is not null && app.SystemName.Equals(one.ParentKey, StringComparison.OrdinalIgnoreCase))).Select(one => one.App);
    }

    private InstalledApp? Read(string key, string keyName, Dictionary<string, DateTime> used, bool alsoHidden = false)
    {
        string? name = _registry.Text(key, "DisplayName")?.Trim();
        string? command = _registry.Text(key, "UninstallString"), quiet = _registry.Text(key, "QuietUninstallString");
        if (string.IsNullOrEmpty(name) || !alsoHidden && IsHidden(key, keyName, command, quiet))
            return null;
        string? code = ProductCode(key, keyName, command);

        string? icon = _registry.Text(key, "DisplayIcon")?.Trim('"', ' ');
        string? location = Location(key, command, icon, name, _registry.Text(key, "Publisher"));
        var programs = ProgramsIn(location);
        bool noRemove = _registry.Number(key, "NoRemove") == 1;
        return new InstalledApp
        {
            Id = "win:" + key,
            Name = name,
            Source = AppSource.Program,
            Publisher = Trimmed(_registry.Text(key, "Publisher")),
            Version = Trimmed(_registry.Text(key, "DisplayVersion")),
            SizeBytes = _registry.Number(key, "EstimatedSize") is { } kilobytes and > 0 ? kilobytes * 1024 : null,
            InstalledOn = Date(_registry.Text(key, "InstallDate")) ?? _registry.LastWrite(key),
            LastUsed = location is null ? null : used.Where(one => computer.Protection.IsInside(one.Key, location)).Select(one => (DateTime?)one.Value).Max(),
            Location = location,
            RealLocation = Behind(location),
            Places = [.. new[] { UninstallCommand.Split(command, File.Exists)?.Program, icon is null ? null : IconFile(icon) }.OfType<string>().Where(Path.IsPathFullyQualified)],
            IconPath = icon,
            SystemName = keyName,
            RegistryKey = key,
            UninstallCommand = command,
            QuietUninstallCommand = quiet,
            ChangeCommand = Change(key, code),
            Website = new[] { "URLInfoAbout", "HelpLink", "URLUpdateInfo" }.Select(value => _registry.Text(key, value)?.Trim()).FirstOrDefault(IsPage),
            MsiProductCode = code,
            NeedsAdmin = key.StartsWith("HKLM", StringComparison.OrdinalIgnoreCase),
            Programs = programs,
            ProtectedBecause = Protected(name, _registry.Text(key, "Publisher"), noRemove),
        };
    }

    private static bool IsPage(string? text) => Uri.TryCreate(text, UriKind.Absolute, out var page) && page.Scheme is "https" or "http" && page.Host.Contains('.');

    /// <summary>What Windows runs for Modify. An installer of Windows itself can repair, too.</summary>
    private string? Change(string key, string? code)
    {
        if (code is not null)
            return _registry.Number(key, "NoModify") == 1 && _registry.Number(key, "NoRepair") == 1 ? null : "msiexec.exe /i " + code;
        return _registry.Number(key, "NoModify") == 1 || string.IsNullOrWhiteSpace(_registry.Text(key, "ModifyPath")) ? null : _registry.Text(key, "ModifyPath");
    }

    private string? ProductCode(string key, string keyName, string? command) =>
        _registry.Number(key, "WindowsInstaller") == 1 || command?.Contains("msiexec", StringComparison.OrdinalIgnoreCase) == true ? UninstallCommand.FindProductCode(keyName) ?? UninstallCommand.FindProductCode(command) : null;

    /// <summary>Parts of other programs, updates, what its maker hides, and what nothing can remove.</summary>
    private bool IsHidden(string key, string keyName, string? command, string? quiet) =>
        _registry.Number(key, "SystemComponent") == 1 || !string.IsNullOrEmpty(_registry.Text(key, "ParentKeyName")) || !string.IsNullOrEmpty(_registry.Text(key, "ParentDisplayName"))
        || _registry.Text(key, "ReleaseType") is { } release && (release.Contains("Update", StringComparison.OrdinalIgnoreCase) || release.Contains("Hotfix", StringComparison.OrdinalIgnoreCase))
        || ProductCode(key, keyName, command) is null && string.IsNullOrWhiteSpace(command) && string.IsNullOrWhiteSpace(quiet);

    private string? Behind(string? location)
    {
        try { return location is not null && Files.Real(location) is var real && !computer.Protection.IsSame(real, location) ? real : null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    private static string? Trimmed(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static string? Protected(string name, string? publisher, bool noRemove)
    {
        if (noRemove)
            return "Its maker does not allow removing it.";
        if (Names.Key(publisher).Contains("microsoft", StringComparison.Ordinal))
        {
            if (Names.WithoutVersion(name) is "Microsoft Edge" or "Microsoft Edge WebView2 Runtime" or "Microsoft Edge Update")
                return "Windows and other apps use it.";
        }

        return null;
    }

    /// <summary>
    /// The folder of the program. Half of them do not say, and then it is where the uninstaller or the icon is, but
    /// only when that folder is named like the program or its publisher.
    /// </summary>
    private string? Location(string key, string? command, string? icon, string name, string? publisher)
    {
        if (_registry.Text(key, "InstallLocation")?.Trim().Trim('"') is { Length: > 3 } said && Usable(Environment.ExpandEnvironmentVariables(said)) is { } folder)
            return folder;
        foreach (var file in new[] { UninstallCommand.Split(command, File.Exists)?.Program, icon is null ? null : IconFile(icon) })
        {
            if (file is null || !Path.IsPathFullyQualified(file) || Usable(Path.GetDirectoryName(file)) is not { } beside)
                continue;
            // The uninstaller is often in a folder of its own inside of the program's. The higher it goes, the more others
            // are in it too, so there only the whole name counts: the Android folder is not Android Studio's.
            string? up = beside;
            for (int step = 0; step < 4 && up is not null; step++, up = Path.GetDirectoryName(up))
                if (Usable(up) is not null && (step == 0 ? NameFits(Path.GetFileName(up), name, publisher) : IsNamed(Path.GetFileName(up), name, publisher)))
                    return up;
        }

        return null;
    }

    /// <summary>Whether a folder has the whole name of an app, with or without its publisher in front.</summary>
    internal static bool IsNamed(string folder, string app, string? publisher)
    {
        string key = Names.AppKey(folder);
        return key.Length > 1 && (key == Names.AppKey(app) || Footprint.InsidePublisher(Names.WithoutVersion(app), publisher) is { } inside && key == Names.AppKey(inside));
    }

    /// <summary>The same, or its name begins with that of the folder: "VLC media player" in "VLC".</summary>
    internal static bool NameFits(string folder, string app, string? publisher) =>
        IsNamed(folder, app, publisher) || Names.Key(folder).Length > 1 && Names.BeginsWithWords(Names.WithoutVersion(app), folder) && !Names.IsSharedOrPublisher(folder, publisher) && !Names.BeginsWithWords(publisher ?? "", folder);

    internal static string IconFile(string icon)
    {
        int comma = icon.LastIndexOf(',');
        return (comma > 2 && int.TryParse(icon[(comma + 1)..], out _) ? icon[..comma] : icon).Trim('"', ' ');
    }

    private string? Usable(string? folder)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(folder) || !Path.IsPathFullyQualified(folder))
                return null;
            folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
            return Directory.Exists(folder) && computer.Protection.Refuse(folder) is null ? folder : null;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException) { return null; }
    }

    internal static IReadOnlyList<string> ProgramsIn(string? folder) => folder is null ? [] :
        [.. Files.FilesIn(folder).Concat(Files.Folders(folder).Where(inner => !Files.IsLink(inner)).Take(60).SelectMany(Files.FilesIn)).Where(file => file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)).Select(file => Path.GetFileName(file)!).Distinct(StringComparer.OrdinalIgnoreCase).Take(200)];

    private static DateTime? Date(string? text) =>
        DateTime.TryParseExact(text?.Trim(), "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) && date.Year > 1990 && date <= DateTime.Now.AddDays(1) ? date : null;

    /// <summary>
    /// When programs were started last, from Windows' own record of what was opened from the Start menu, the taskbar and
    /// folders. Its names are written with every letter moved by 13 places.
    /// </summary>
    internal Dictionary<string, DateTime> LastUsed()
    {
        var used = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        const string record = @"HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\UserAssist";
        foreach (var group in _registry.SubKeys(record))
            foreach (var value in _registry.Values($@"{record}\{group}\Count"))
            {
                if (value.Data is not byte[] { Length: >= 68 } bytes || BitConverter.ToInt64(bytes, 60) is not (> 0 and var time))
                    continue;
                string path = KnownFolders(Rot13(value.Name));
                DateTime when;
                try { when = DateTime.FromFileTimeUtc(time).ToLocalTime(); }
                catch (ArgumentOutOfRangeException) { continue; }
                if (path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
                    path = ShortcutFile.Target(path) ?? path;
                if (!used.TryGetValue(path, out var before) || when > before)
                    used[path] = when;
            }

        return used;
    }

    internal static string Rot13(string text) => string.Create(text.Length, text, static (span, from) =>
    {
        for (int i = 0; i < span.Length; i++)
            span[i] = from[i] switch { >= 'a' and <= 'z' and var c => (char)((c - 'a' + 13) % 26 + 'a'), >= 'A' and <= 'Z' and var c => (char)((c - 'A' + 13) % 26 + 'A'), var c => c };
    });

    private string KnownFolders(string path) => path
        .Replace("{6D809377-6AF0-444B-8957-A3773F02200E}", computer.Paths.ProgramFiles, StringComparison.OrdinalIgnoreCase)
        .Replace("{7C5A40EF-A0FB-4BFC-874A-C0F2E0B9FA8E}", computer.Paths.ProgramFilesX86, StringComparison.OrdinalIgnoreCase)
        .Replace("{F38BF404-1D43-42F2-9305-67DE0B28FC23}", computer.Paths.WindowsFolder, StringComparison.OrdinalIgnoreCase)
        .Replace("{0139D44E-6AFE-49F2-8690-3DAFCAE6FFB8}", Path.Combine(computer.Paths.CommonStartMenu, "Programs"), StringComparison.OrdinalIgnoreCase)
        .Replace("{A77F5D77-2E2B-44C3-A6A2-ABA601054A51}", Path.Combine(computer.Paths.StartMenu, "Programs"), StringComparison.OrdinalIgnoreCase);

    private string ScoopFolder => computer.Paths.Kind == SystemKind.Windows && Environment.GetEnvironmentVariable("SCOOP") is { Length: > 0 } set && computer.Paths.Root == "/" && Path.IsPathFullyQualified(set) && Directory.Exists(set) && computer.Registry is WindowsRegistry ? set : Path.Combine(computer.Paths.Home, "scoop");

    private IEnumerable<InstalledApp> Scoop()
    {
        foreach (var folder in Files.Folders(Path.Combine(ScoopFolder, "apps")))
        {
            string name = Path.GetFileName(folder), current = Path.Combine(folder, "current");
            if (name.Equals("scoop", StringComparison.OrdinalIgnoreCase) || Files.IsLink(folder))
                continue;
            string? version = null, home = null;
            try
            {
                using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(current, "manifest.json")));
                version = manifest.RootElement.TryGetProperty("version", out var found) ? found.GetString() : null;
                home = manifest.RootElement.TryGetProperty("homepage", out var page) ? page.GetString() : null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { }
            yield return new InstalledApp
            {
                Id = "scoop:" + name,
                Name = name,
                Source = AppSource.Scoop,
                Version = version,
                Publisher = Uri.TryCreate(home, UriKind.Absolute, out var site) ? site.Host : null,
                InstalledOn = Directory.GetCreationTime(folder),
                Location = folder,
                SystemName = name,
                Manager = "scoop",
                Programs = ProgramsIn(version is null ? null : Path.Combine(folder, version)),
            };
        }
    }
}
