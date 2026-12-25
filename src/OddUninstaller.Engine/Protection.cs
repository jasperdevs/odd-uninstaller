namespace OddUninstaller.Engine;

/// <summary>
/// What is never removed, whoever asks. This is the last check before every deletion, also in the part that runs as an
/// administrator, and it does not trust the search that came before it.
/// </summary>
public sealed class Protection
{
    private readonly SystemPaths _paths;
    /// <summary>These folders themselves, and everything they are in. What is inside them can be removed.</summary>
    private readonly List<string> _keep = [];
    /// <summary>These folders with everything inside them.</summary>
    private readonly List<string> _keepWithContents = [];
    /// <summary>Folders where each app has its own folder. Shared names in them are kept.</summary>
    private readonly List<string> _shelves = [];

    /// <summary>
    /// Folders right inside of a shelf that several apps or the system use, and companies with more than one app. Their
    /// apps have folders of their own in them, and those can be removed.
    /// </summary>
    private static readonly HashSet<string> SharedNames = new(StringComparer.Ordinal)
    {
        // Windows
        "microsoft", "windows", "windowsnt", "windowsapps", "commonfiles", "common", "packages", "temp", "programs", "packagecache", "internetexplorer", "windowsdefender", "windowssecurity", "windowsmail", "windowsmediaplayer", "windowsphotoviewer",
        "windowssidebar", "windowspowershell", "powershell", "modifiablewindowsapps", "referenceassemblies", "msbuild", "dotnet", "installshieldinstallationinformation", "uninstallinformation", "startmenu", "desktop", "documents", "templates", "history", "applicationdata", "virtualstore",
        "connecteddevicesplatform", "comms", "publishers", "d3dscache", "elevateddiagnostics", "placeholdertilelogofolder", "peerdistrepub", "ssh", "usoshared", "usoprivate", "regid199112commicrosoft", "softwaredistribution", "crashdumps", "microsoftvisualstudio", "microsoftoffice", "microsoftsdks", "windowskits", "wow6432node", "classes", "clients", "policies", "registeredapplications", "odbc", "drivers",
        // Companies with many apps
        "adobe", "google", "apple", "applecomputer", "mozilla", "intel", "nvidia", "nvidiacorporation", "amd", "ati", "realtek", "jetbrains", "autodesk", "oracle", "java", "javasoft", "amazon", "valve", "epicgames", "electronicarts", "ubisoft", "logitech", "logishrd", "corsair", "razer", "asus", "dell", "hp", "hewlettpackard", "lenovo", "acer", "msi", "samsung", "sony", "vmware", "citrix", "cisco", "symantec", "norton", "mcafee",
        // Shared by programs of the same kind
        "npm", "npmcache", "nodejs", "pip", "nuget", "python", "yarn", "pnpm", "maven", "gradle", "cargo", "electron", "gitcredentialmanager", "steamapps", "squirreltemp", "scoop", "chocolatey",
        // macOS
        "applicationsupport", "caches", "preferences", "containers", "groupcontainers", "launchagents", "launchdaemons", "logs", "webkit", "httpstorages", "savedapplicationstate", "keychains", "mobiledocuments", "cloudstorage", "mail", "messages", "photos", "calendars", "safari", "cookies", "accounts", "fonts", "frameworks", "extensions", "services", "addressbook", "callhistorydb", "clouddocs", "crashreporter", "dock", "knowledge", "syncservices", "networkserviceproxy", "homebrew", "receipts",
        // Linux
        "applications", "autostart", "systemd", "dconf", "gtk20", "gtk30", "gtk40", "qt5ct", "qt6ct", "pulse", "pipewire", "wireplumber", "fontconfig", "keyrings", "trash", "icons", "themes", "mime", "flatpak", "snap", "gvfsmetadata", "gnomeshell", "gnome", "gnomesession", "kde", "kdeorg", "kdedefaults", "plasma", "xfce4", "cinnamon", "mate", "evolution", "goa10", "ibus", "fcitx", "fcitx5", "nautilus", "tracker", "tracker3", "xorg", "sounds", "backgrounds", "desktopdirectories", "recentlyused", "containers", "docker", "libvirt", "bash", "zsh", "fish", "git", "gh", "gnupg", "mesashadercache", "nvidiashadercache", "thumbnails", "userdirs", "mimeapps",
    };

    public Protection(SystemPaths paths)
    {
        _paths = paths;
        void Keep(params string[] folders) => _keep.AddRange(folders.Where(folder => folder.Length > 0).Select(Clean));
        void KeepAll(params string[] folders) => _keepWithContents.AddRange(folders.Where(folder => folder.Length > 0).Select(Clean));
        void Shelf(params string[] folders)
        {
            Keep(folders);
            _shelves.AddRange(folders.Where(folder => folder.Length > 0).Select(Clean));
        }

        string home = paths.Home;
        Keep(home);
        KeepAll([.. ((string[])["Documents", "Pictures", "Music", "Videos", "Movies", "Downloads", "Desktop", ".ssh", ".gnupg", "OneDrive", "Dropbox", "Google Drive", "iCloudDrive"]).Select(name => Path.Combine(home, name))]);
        // A folder that is turned off is the home folder itself, and that one is kept already.
        KeepAll([.. paths.Personal.Where(folder => folder.Length > 0 && Path.GetPathRoot(folder) != folder && !IsSame(folder, home) && !IsInside(home, folder))]);
        if (paths.Public.Length > 0)
            KeepAll([.. ((string[])["Documents", "Pictures", "Music", "Videos", "Downloads", "Desktop"]).Select(name => Path.Combine(paths.Public, name))]);
        switch (paths.Kind)
        {
            case SystemKind.Windows:
                Shelf(paths.ProgramFiles, paths.ProgramFilesX86, paths.ProgramData, paths.RoamingAppData, paths.LocalAppData, paths.LocalLowAppData);
                Shelf(Path.Combine(paths.LocalAppData, "Programs"), Path.Combine(paths.LocalAppData, "Packages"));
                Keep(paths.StartMenu, Path.Combine(paths.StartMenu, "Programs"), Path.Combine(paths.StartMenu, "Programs", "Startup"), Path.Combine(home, "scoop"), Path.Combine(home, "scoop", "apps"), Path.Combine(home, "scoop", "persist"));
                Keep(paths.CommonStartMenu, Path.Combine(paths.CommonStartMenu, "Programs"), Path.Combine(paths.CommonStartMenu, "Programs", "Startup"));
                KeepAll(paths.WindowsFolder, Path.Combine(paths.ProgramFiles, "WindowsApps"), Path.Combine(paths.ProgramFiles, "Common Files", "Microsoft Shared"), Path.Combine(paths.ProgramFilesX86, "Common Files", "Microsoft Shared"),
                    Path.Combine(paths.LocalAppData, "Microsoft", "Windows"), Path.Combine(paths.LocalAppData, "Microsoft", "Credentials"), Path.Combine(paths.RoamingAppData, "Microsoft", "Credentials"), Path.Combine(paths.RoamingAppData, "Microsoft", "Protect"), Path.Combine(paths.RoamingAppData, "Microsoft", "Crypto"));
                break;
            case SystemKind.Mac:
                Shelf([.. ((string[])["Application Support", "Caches", "Preferences", "Preferences/ByHost", "Containers", "Group Containers", "LaunchAgents", "Logs", "WebKit", "HTTPStorages", "Saved Application State", "Application Scripts", "Cookies"]).Select(name => Path.Combine(paths.Library, name))]);
                Keep(paths.Library, Path.Combine(home, "Applications"), paths.InRoot("/Applications"), paths.InRoot("/Applications/Utilities"), paths.InRoot("/Library"), paths.InRoot("/Users"), paths.InRoot("/Users/Shared"));
                Shelf([.. ((string[])["/Library/Application Support", "/Library/Caches", "/Library/Preferences", "/Library/LaunchAgents", "/Library/LaunchDaemons", "/Library/PrivilegedHelperTools", "/Library/Logs"]).Select(paths.InRoot)]);
                KeepAll([.. ((string[])["/System", "/usr", "/bin", "/sbin", "/etc", "/private", "/var", "/dev", "/opt", "/cores", "/Volumes"]).Select(paths.InRoot)]);
                KeepAll([.. ((string[])["Keychains", "Mobile Documents", "CloudStorage", "Mail", "Messages", "Calendars", "Photos", "Safari"]).Select(name => Path.Combine(paths.Library, name))]);
                break;
            default:
                Shelf(paths.ConfigHome, paths.DataHome, paths.CacheHome, Path.Combine(home, ".var", "app"), Path.Combine(home, "snap"), Path.Combine(home, ".local", "state"));
                Keep(Path.Combine(home, ".local"), Path.Combine(home, ".local", "bin"), Path.Combine(home, ".var"), Path.Combine(paths.ConfigHome, "autostart"), Path.Combine(paths.ConfigHome, "systemd", "user"), Path.Combine(paths.DataHome, "applications"),
                    Path.Combine(home, "Applications"), Path.Combine(home, "AppImages"));
                // The package manager looks after these. Nothing in them is ever deleted as a file.
                KeepAll([.. ((string[])["/bin", "/boot", "/dev", "/etc", "/lib", "/lib32", "/lib64", "/proc", "/root", "/run", "/sbin", "/snap", "/srv", "/sys", "/usr", "/var"]).Select(paths.InRoot)]);
                KeepAll(Path.Combine(paths.DataHome, "keyrings"), Path.Combine(paths.DataHome, "Trash"), Path.Combine(paths.DataHome, "flatpak"));
                break;
        }

        KeepAll(paths.Data);
    }

    private static string Clean(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    public bool IsInside(string path, string folder)
    {
        path = Path.TrimEndingDirectorySeparator(path);
        folder = Path.TrimEndingDirectorySeparator(folder);
        return path.Length > folder.Length && path.StartsWith(folder, _paths.PathComparison) && path[folder.Length] is var next && (next == Path.DirectorySeparatorChar || next == Path.AltDirectorySeparatorChar);
    }

    public bool IsSame(string a, string b) => string.Equals(Path.TrimEndingDirectorySeparator(a), Path.TrimEndingDirectorySeparator(b), _paths.PathComparison);

    private bool IsShelf(string? folder) => folder is not null && _shelves.Any(shelf => IsSame(shelf, folder));

    /// <summary>Whether a folder of this name, in the places where apps keep things, is not one app's alone.</summary>
    public static bool IsSharedName(string name) => SharedNames.Contains(Names.Key(name));

    /// <summary>Why this file or folder may not be removed, in plain words, or null when it may.</summary>
    public string? Refuse(string path)
    {
        if (RefuseAsWritten(path) is { } reason)
            return reason;

        // The same place under its real name, when a folder on the way there is a link.
        try
        {
            if (Files.RealParent(path) is { } real && !IsSame(real, path))
            {
                if (LinkOnTheWay(path))
                    return "It is behind a link to another folder.";
                // On some systems the home folder itself is behind a link, like /home on Fedora Silverblue.
                string realHome = Files.RealParent(Path.Combine(_paths.Home, "x"))![..^2];
                return RefuseAsWritten(IsInside(real, realHome) ? _paths.Home + real[realHome.Length..] : real);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return "Its folder can't be read.";
        }

        return null;
    }

    private string? RefuseAsWritten(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.IndexOf('\0') >= 0)
            return "There is no path.";
        if (!Path.IsPathFullyQualified(path))
            return "The path is not complete.";
        if (path.IndexOfAny(['*', '?']) >= 0 && _paths.Kind == SystemKind.Windows || path.Split('/', '\\').Any(part => part is ".." or "."))
            return "The path is not exact.";
        if (path.StartsWith(@"\\", StringComparison.Ordinal))
            return "It is on another computer.";
        path = Clean(path);
        if (Path.GetPathRoot(path) is not { } root || IsSame(root, path) || IsSame(path, Clean(_paths.Root)))
            return "It is a whole drive.";
        if (Path.GetDirectoryName(Clean(_paths.Home)) is { } people && Path.GetFileName(people) is "Users" or "home" && Path.GetDirectoryName(Clean(_paths.Home)) is { } everyone && IsInside(path, everyone) && !IsSame(path, _paths.Home) && !IsInside(path, _paths.Home)
            && !(Path.GetRelativePath(everyone, path).Split('/', '\\') is [ "Public" or "Shared", _, ..]))
            return "It belongs to somebody else.";
        // A shortcut on the desktop is the app's, not the person's. The desktop can be inside of OneDrive.
        bool onDesktop = _paths.Kind == SystemKind.Windows && path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) && Path.GetDirectoryName(path) is { } beside && (IsSame(beside, _paths.Desktop) || IsSame(beside, _paths.CommonDesktop));
        foreach (var kept in _keepWithContents)
        {
            if (onDesktop && IsInside(path, kept))
                continue;
            // An AppImage is one file, and most people have it where they downloaded it.
            if (IsInside(path, kept) && _paths.Kind == SystemKind.Linux && path.EndsWith(".AppImage", StringComparison.OrdinalIgnoreCase) && !Directory.Exists(path) && IsInside(path, _paths.Home))
                continue;
            if (IsSame(path, kept) || IsInside(path, kept) || IsInside(kept, path))
                return "It belongs to the system or to you.";
        }

        foreach (var kept in _keep)
            if (IsSame(path, kept) || IsInside(kept, path))
                return "Many apps use it.";
        if (IsShelf(Path.GetDirectoryName(path)) && IsSharedName(Path.GetFileName(path)) && !Files.IsEmptyFolder(path))
            return "Several apps use it.";
        return null;
    }

    /// <summary>Whether a folder between this and the place it is known to be in is a link.</summary>
    private bool LinkOnTheWay(string path)
    {
        for (var folder = Path.GetDirectoryName(Clean(path)); folder is not null; folder = Path.GetDirectoryName(folder))
        {
            if (_keep.Any(kept => IsSame(kept, folder)))
                return false;
            if (Files.IsLink(folder))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Whether something of another app is in this folder, or the folder is part of another app.
    /// </summary>
    public string? RefuseBecauseOf(string path, IEnumerable<InstalledApp> others)
    {
        foreach (var other in others)
        {
            foreach (var place in new[] { other.Location, other.RealLocation })
                if (place is { Length: > 0 } && (IsSame(place, path) || IsInside(place, path) || IsInside(path, place)))
                    return $"{other.Name} is in it.";
            if (other.Places.Any(file => IsInside(file, path) && Files.Exists(file)))
                return $"{other.Name} is in it.";
        }

        return null;
    }

    // The registry

    private static readonly string[] SoftwareRoots = [@"HKCU\Software", @"HKLM\Software", @"HKLM32\Software", @"HKLM\Software\WOW6432Node", @"HKCU\Software\WOW6432Node"];

    /// <summary>Keys whose direct children belong to one app each.</summary>
    private static readonly string[] OwnKeyParents =
    [
        @"Software\Microsoft\Windows\CurrentVersion\Uninstall", @"Software\Microsoft\Windows\CurrentVersion\App Paths", @"Software\Classes\Applications", @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall", @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\App Paths",
        @"SYSTEM\CurrentControlSet\Services",
    ];

    /// <summary>Keys in which single values belong to one app each.</summary>
    private static readonly string[] OwnValueParents =
    [
        @"Software\Microsoft\Windows\CurrentVersion\Run", @"Software\Microsoft\Windows\CurrentVersion\RunOnce", @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run", @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\RunOnce",
        @"SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\FirewallRules", @"Software\RegisteredApplications",
    ];

    /// <summary>Kinds of files and links that Windows itself comes with. An app can take one over, but it is not the app's.</summary>
    private static readonly HashSet<string> WindowsTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "Unknown", "AllFilesystemObjects", "SystemFileAssociations", "DesktopBackground", "LibraryFolder", "Network", "Printers", "CompressedFolder", "InternetShortcut", "Paint.Picture", "TIFImage.Document",
        "txtfile", "inifile", "inffile", "batfile", "cmdfile", "comfile", "exefile", "dllfile", "sysfile", "scrfile", "piffile", "lnkfile", "regfile", "mscfile", "cplfile", "drvfile", "ocxfile", "htmlfile", "mhtmlfile", "xmlfile", "xslfile", "cssfile", "svgfile",
        "jpegfile", "pngfile", "giffile", "icofile", "curfile", "anifile", "emffile", "wmffile", "fonfile", "ttffile", "otffile", "ttcfile", "pfmfile", "rtffile", "chm.file", "hlpfile", "VBSFile", "VBEFile", "JSFile", "JSEFile", "WSFFile", "WSHFile", "Msi.Package", "Msi.Patch",
        "http", "https", "ftp", "file", "mailto", "news", "nntp", "snews", "ldap", "tel", "sms", "callto", "webcal", "telnet", "tn3270", "rlogin", "search", "search-ms", "ms-settings", "res", "about", "javascript", "vbscript", "mk",
    };

    private static string WithoutHive(string key) => key.IndexOf('\\') is > 0 and var at ? key[(at + 1)..] : "";

    /// <summary>Why this registry key may not be removed, or null when it may. Only a few places are allowed at all.</summary>
    public string? RefuseKey(string key)
    {
        if (string.IsNullOrWhiteSpace(key) || key.Contains(@"\\", StringComparison.Ordinal) || key.EndsWith('\\') || key.Contains("::", StringComparison.Ordinal))
            return "The key is not exact.";
        if (!key.StartsWith(@"HKCU\", StringComparison.OrdinalIgnoreCase) && !key.StartsWith(@"HKLM\", StringComparison.OrdinalIgnoreCase) && !key.StartsWith(@"HKLM32\", StringComparison.OrdinalIgnoreCase))
            return "It belongs to the system.";
        string inside = WithoutHive(key);
        foreach (var parent in OwnKeyParents)
            if (IsDirectChild(inside, parent))
                return Names.Key(Last(inside)).Length > 0 ? null : "The key is not exact.";
        // A file type or link type of the app: Software\Classes\Name.
        if (IsDirectChild(inside, @"Software\Classes"))
            return Last(inside).StartsWith('.') || Last(inside) is "*" or "CLSID" or "Interface" or "TypeLib" or "AppID" or "Directory" or "Folder" or "Drive" or "Applications" or "Local Settings" ? "Several apps use it." : WindowsTypes.Contains(Last(inside)) ? "It belongs to the system." : null;
        foreach (var root in SoftwareRoots)
        {
            if (!key.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase))
                continue;
            var parts = key[(root.Length + 1)..].Split('\\');
            if (parts[0].Equals("WOW6432Node", StringComparison.OrdinalIgnoreCase))
                continue;
            if (parts[0].Equals("Microsoft", StringComparison.OrdinalIgnoreCase) || parts[0].Equals("Classes", StringComparison.OrdinalIgnoreCase) || parts[0].Equals("Policies", StringComparison.OrdinalIgnoreCase) || parts[0].Equals("Clients", StringComparison.OrdinalIgnoreCase))
                return "It belongs to the system.";
            if (parts.Length == 1)
                return IsSharedName(parts[0]) ? "Several apps use it." : null;
            // Software\Company\App. Deeper than that nobody can tell what it is.
            return parts.Length == 2 ? null : "It is only a part of something.";
        }

        return "It belongs to the system.";
    }

    public string? RefuseValue(string key, string name) =>
        name.Length == 0 ? "The value has no name." : OwnValueParents.Any(parent => WithoutHive(key).Equals(parent, StringComparison.OrdinalIgnoreCase)) ? null : "It belongs to the system.";

    private static string Last(string key) => key[(key.LastIndexOf('\\') + 1)..];
    private static bool IsDirectChild(string key, string parent) =>
        key.Length > parent.Length + 1 && key.StartsWith(parent + "\\", StringComparison.OrdinalIgnoreCase) && key.IndexOf('\\', parent.Length + 1) < 0;

    // Linux packages

    private static readonly HashSet<string> SystemPackages = new(StringComparer.Ordinal)
    {
        "apt", "dpkg", "bash", "dash", "coreutils", "systemd", "init", "libc6", "glibc", "grub", "sudo", "polkit", "polkitd", "policykit-1", "pkexec", "dbus", "udev", "network-manager", "NetworkManager", "networkmanager", "login", "passwd", "util-linux", "filesystem", "base", "base-files",
        "linux", "linux-lts", "kernel", "kernel-core", "pacman", "rpm", "dnf", "dnf5", "zypper", "gdm", "gdm3", "sddm", "lightdm", "gnome-shell", "mutter", "kwin", "plasma-desktop", "plasma-workspace", "cinnamon", "xfce4-session", "xfwm4", "mate-session-manager", "xorg-server", "xserver-xorg", "wayland",
        "gnome-session", "gnome-control-center", "nautilus", "dolphin", "nemo", "thunar", "flatpak", "snapd", "xdg-desktop-portal", "xdg-utils", "pipewire", "wireplumber", "ca-certificates", "openssl", "mesa", "firmware", "initramfs-tools", "dracut", "mkinitcpio", "shadow", "setup", "fedora-release", "gvfs",
    };

    /// <summary>Whether Linux, or the desktop you are looking at, needs this package.</summary>
    public static bool IsSystemPackage(string name)
    {
        name = name.Split(':')[0];
        return SystemPackages.Contains(name) || name.StartsWith("linux-image", StringComparison.Ordinal) || name.StartsWith("linux-firmware", StringComparison.Ordinal) || name.StartsWith("kernel-", StringComparison.Ordinal) || name.StartsWith("grub", StringComparison.Ordinal)
            || name.StartsWith("systemd", StringComparison.Ordinal) || name.StartsWith("libc6", StringComparison.Ordinal) || name.StartsWith("glibc", StringComparison.Ordinal) || name.StartsWith("xserver-xorg", StringComparison.Ordinal);
    }
}
