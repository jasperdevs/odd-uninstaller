namespace OddUninstaller.Engine;

/// <summary>Where an app came from, which decides how it is removed.</summary>
public enum AppSource
{
    /// <summary>A normal Windows program, with an entry under Installed apps.</summary>
    Program,
    /// <summary>From the Microsoft Store, or packaged the same way.</summary>
    Store,
    Scoop,
    /// <summary>A folder with a program in it, which nothing installed.</summary>
    Portable,
    /// <summary>An app in one of the Applications folders of a Mac.</summary>
    MacApp,
    BrewCask,
    BrewFormula,
    /// <summary>A package of the Linux distribution: apt, dnf, pacman or zypper.</summary>
    Package,
    Flatpak,
    Snap,
    AppImage,
    /// <summary>Not there any more. Only what it left behind is.</summary>
    Gone,
}

/// <summary>One installed app, as the list shows it.</summary>
public sealed record InstalledApp
{
    /// <summary>The same for the same app every time the list is read.</summary>
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required AppSource Source { get; init; }
    public string? Publisher { get; init; }
    public string? Version { get; init; }
    public long? SizeBytes { get; init; }
    public DateTime? InstalledOn { get; init; }
    public DateTime? LastUsed { get; init; }
    /// <summary>The folder of the app, or the .app, or the AppImage file.</summary>
    public string? Location { get; init; }
    public string? IconPath { get; init; }
    /// <summary>Windows: the same folder without the links on the way to it, when that is another path.</summary>
    public string? RealLocation { get; init; }
    /// <summary>Windows: its uninstaller and its icon. Half of all programs only say with these where they are.</summary>
    public IReadOnlyList<string> Places { get; init; } = [];

    /// <summary>What the system calls it: registry key name, package name, bundle or Flatpak id.</summary>
    public string? SystemName { get; init; }
    /// <summary>Windows: where its entry is in the registry, like HKLM\Software\...\Uninstall\Name.</summary>
    public string? RegistryKey { get; init; }
    public string? UninstallCommand { get; init; }
    public string? QuietUninstallCommand { get; init; }
    /// <summary>Windows: what changes or repairs it.</summary>
    public string? ChangeCommand { get; init; }
    /// <summary>The page of the app or its maker, as the app itself says it.</summary>
    public string? Website { get; init; }
    /// <summary>Windows Installer product code, when it is an MSI.</summary>
    public string? MsiProductCode { get; init; }
    /// <summary>Which package manager, or "user" and "system" for Flatpak.</summary>
    public string? Manager { get; init; }
    /// <summary>Set when it must not be removed, with the reason in plain words.</summary>
    public string? ProtectedBecause { get; init; }
    /// <summary>Removing it needs the rights of an administrator.</summary>
    public bool NeedsAdmin { get; init; }
    /// <summary>Names of the programs in it, noted before it is removed: they are what leftovers are matched with.</summary>
    public IReadOnlyList<string> Programs { get; init; } = [];

    public bool IsProtected => ProtectedBecause is not null;
}

public enum LeftoverKind { Folder, File, Shortcut, RegistryKey, RegistryValue, Service, ScheduledTask, StartupEntry, PackageSettings }

/// <summary>How sure it is that a leftover belongs to the app. Only <see cref="Sure"/> is ticked.</summary>
public enum Confidence { Unsure, Likely, Sure }

/// <summary>Something an app left behind, with the reason it is believed to be the app's.</summary>
public sealed record Leftover
{
    public required LeftoverKind Kind { get; init; }
    /// <summary>A path, a registry key (with "::value" for a single value), or the name of a service or task.</summary>
    public required string Path { get; init; }
    public required Confidence Confidence { get; init; }
    /// <summary>In plain words, why it is believed to belong to the app.</summary>
    public required string Reason { get; init; }
    public long? SizeBytes { get; init; }
    public bool NeedsAdmin { get; init; }
    /// <summary>More that the removal needs, like the package a setting belongs to.</summary>
    public string? Detail { get; init; }
}

/// <summary>What became of one thing that was removed, so that it can be put back.</summary>
public sealed record RemovedItem
{
    public required LeftoverKind Kind { get; init; }
    public required string Path { get; init; }
    /// <summary>Where it is now: in the Recycle Bin or Trash, or the file its backup is in.</summary>
    public string? KeptAt { get; init; }
    public bool Restored { get; set; }
    public string? Error { get; init; }
}

/// <summary>One removal in the history.</summary>
public sealed record HistoryEntry
{
    public required string Id { get; init; }
    public required string AppName { get; init; }
    public string? Version { get; init; }
    public AppSource Source { get; init; }
    public DateTime When { get; init; }
    public bool AppRemoved { get; set; }
    public List<RemovedItem> Items { get; init; } = [];
    /// <summary>Set when it couldn't be written down.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public string? Problem { get; set; }
}

/// <summary>What is to be removed of one app.</summary>
/// <param name="Begun">Its entry in the history, when its uninstaller has run already.</param>
public sealed record Cleaning(InstalledApp App, IReadOnlyList<Leftover> Leftovers, bool AppRemoved, HistoryEntry? Begun = null);

/// <summary>A program of an app that is still running.</summary>
public sealed record RunningProgram(int ProcessId, string Name, string Path);

/// <summary>How running the app's own uninstaller went.</summary>
public sealed record UninstallOutcome(bool Removed, int? ExitCode, string? Message, bool Cancelled = false)
{
    /// <summary>Installers of Windows say with these two that some of it goes with the next restart.</summary>
    public bool NeedsRestart => Removed && ExitCode is 3010 or 1641;
}
