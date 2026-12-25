using System.Diagnostics;
using System.Runtime.InteropServices;

namespace OddUninstaller.Engine;

public enum SystemKind { Windows, Mac, Linux }

/// <summary>
/// Where the folders of the system are. The engine never asks .NET for them itself, so tests can give it a system of
/// their own, inside a temporary folder.
/// </summary>
public sealed class SystemPaths
{
    public required SystemKind Kind { get; init; }
    public required string Home { get; init; }
    /// <summary>Where OddUninstaller keeps its history and backups.</summary>
    public required string Data { get; init; }

    // Windows
    public string ProgramFiles { get; init; } = "";
    public string ProgramFilesX86 { get; init; } = "";
    public string ProgramData { get; init; } = "";
    public string RoamingAppData { get; init; } = "";
    public string LocalAppData { get; init; } = "";
    public string WindowsFolder { get; init; } = "";
    public string CommonStartMenu { get; init; } = "";
    public string CommonDesktop { get; init; } = "";

    /// <summary>What the Linux and Mac file system starts at. Tests put another folder here.</summary>
    public string Root { get; init; } = "/";

    public string LocalLowAppData => Kind == SystemKind.Windows && LocalAppData.Length > 0 ? Path.Combine(Path.GetDirectoryName(LocalAppData)!, "LocalLow") : "";
    public string StartMenu => Path.Combine(RoamingAppData, "Microsoft", "Windows", "Start Menu");
    /// <summary>Where the person's own folders really are. They can be on another drive, in OneDrive, or have a name in another language.</summary>
    public IReadOnlyList<string> Personal { get; init; } = [];
    public string Desktop { get => _desktop ?? Path.Combine(Home, "Desktop"); init => _desktop = value; }
    private readonly string? _desktop;
    public string Public => CommonDesktop.Length > 0 ? Path.GetDirectoryName(CommonDesktop)! : "";
    public string Library => Path.Combine(Home, "Library");
    public string InRoot(string path) => Root == "/" ? path : Path.Combine(Root, path.TrimStart('/'));

    public string ConfigHome => Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") is { Length: > 0 } set && Root == "/" ? set : Path.Combine(Home, ".config");
    public string DataHome => Environment.GetEnvironmentVariable("XDG_DATA_HOME") is { Length: > 0 } set && Root == "/" ? set : Path.Combine(Home, ".local", "share");
    public string CacheHome => Environment.GetEnvironmentVariable("XDG_CACHE_HOME") is { Length: > 0 } set && Root == "/" ? set : Path.Combine(Home, ".cache");

    public StringComparison PathComparison => Kind == SystemKind.Linux ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
    public StringComparer PathComparer => Kind == SystemKind.Linux ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;

    [DllImport("shell32", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid folder, uint flags, IntPtr token, out IntPtr path);

    /// <summary>The only one of these folders that .NET does not know.</summary>
    private static string Downloads()
    {
        try { return SHGetKnownFolderPath(new Guid("374de290-123f-4565-9164-39c4925e467b"), 0x4000, IntPtr.Zero, out var path) is var result && result >= 0 ? Marshal.PtrToStringUni(path) ?? "" : ""; }
        catch (EntryPointNotFoundException) { return ""; }
    }

    /// <summary>
    /// Another place for the settings, the history and the backups, for somebody who tries something out. Without it a
    /// history that is only half in its own folder would mix with the real one.
    /// </summary>
    public static string? OwnData => Environment.GetEnvironmentVariable("ODDUNINSTALLER_DATA") is { Length: > 0 } folder ? Path.GetFullPath(folder) : null;

    public static SystemPaths Real()
    {
        static string Folder(Environment.SpecialFolder folder) => Environment.GetFolderPath(folder, Environment.SpecialFolderOption.DoNotVerify);
        string home = Folder(Environment.SpecialFolder.UserProfile);
        if (OperatingSystem.IsWindows())
        {
            string local = Folder(Environment.SpecialFolder.LocalApplicationData);
            return new SystemPaths
            {
                Kind = SystemKind.Windows,
                Home = home,
                Data = OwnData ?? Path.Combine(local, "OddUninstaller"),
                // A 32-bit question gets the x86 folder for both, so the 64-bit one is asked for by name.
                ProgramFiles = Environment.GetEnvironmentVariable("ProgramW6432") ?? Folder(Environment.SpecialFolder.ProgramFiles),
                ProgramFilesX86 = Folder(Environment.SpecialFolder.ProgramFilesX86),
                ProgramData = Folder(Environment.SpecialFolder.CommonApplicationData),
                RoamingAppData = Folder(Environment.SpecialFolder.ApplicationData),
                LocalAppData = local,
                WindowsFolder = Folder(Environment.SpecialFolder.Windows),
                CommonStartMenu = Folder(Environment.SpecialFolder.CommonStartMenu),
                CommonDesktop = Folder(Environment.SpecialFolder.CommonDesktopDirectory),
                Desktop = Folder(Environment.SpecialFolder.DesktopDirectory) is { Length: > 0 } desktop ? desktop : Path.Combine(home, "Desktop"),
                Personal = [Folder(Environment.SpecialFolder.DesktopDirectory), Folder(Environment.SpecialFolder.MyDocuments), Folder(Environment.SpecialFolder.MyPictures), Folder(Environment.SpecialFolder.MyMusic), Folder(Environment.SpecialFolder.MyVideos), Downloads()],
            };
        }

        // ~/.config/user-dirs.dirs has lines like XDG_DOCUMENTS_DIR="$HOME/Dokumente".
        static IReadOnlyList<string> Named(string home)
        {
            try
            {
                string config = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") is { Length: > 0 } set ? set : Path.Combine(home, ".config");
                return [.. File.ReadLines(Path.Combine(config, "user-dirs.dirs")).Where(line => line.StartsWith("XDG_", StringComparison.Ordinal) && line.Contains('=')).Select(line => line[(line.IndexOf('=') + 1)..].Trim().Trim('"').Replace("$HOME", home)).Where(Path.IsPathFullyQualified)];
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return []; }
        }

        bool mac = OperatingSystem.IsMacOS();
        return new SystemPaths
        {
            Kind = mac ? SystemKind.Mac : SystemKind.Linux,
            Home = home,
            Personal = mac ? [] : Named(home),
            Data = OwnData ?? (mac ? Path.Combine(home, "Library", "Application Support", "OddUninstaller")
                : Path.Combine(Environment.GetEnvironmentVariable("XDG_DATA_HOME") is { Length: > 0 } data ? data : Path.Combine(home, ".local", "share"), "OddUninstaller")),
        };
    }
}

/// <summary>What a command printed and how it ended.</summary>
public sealed record CommandResult(int ExitCode, string Output, string Error)
{
    public bool Ok => ExitCode == 0;
    public string Lines => Output.Replace("\r", "");
}

/// <summary>Runs the commands of the system. Tests answer them from a script.</summary>
public interface ICommands
{
    /// <summary>Whether the command exists on this system.</summary>
    bool Has(string command);
    Task<CommandResult> RunAsync(string command, IReadOnlyList<string> arguments, CancellationToken stop = default, TimeSpan? limit = null);
}

public sealed class SystemCommands : ICommands
{
    private readonly Dictionary<string, string?> _found = new(StringComparer.Ordinal);

    public bool Has(string command) => Find(command) is not null;

    public string? Find(string command)
    {
        lock (_found)
        {
            if (_found.TryGetValue(command, out var known))
                return known;
            return _found[command] = Search(command);
        }
    }

    private static string? Search(string command)
    {
        if (Path.IsPathRooted(command))
            return File.Exists(command) ? command : null;
        string[] endings = OperatingSystem.IsWindows() ? [".exe", ".cmd", ".bat"] : [""];
        var folders = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries).ToList();
        // Programs started from the desktop of a Mac do not get the PATH of the terminal.
        if (OperatingSystem.IsMacOS())
            folders.AddRange(["/opt/homebrew/bin", "/usr/local/bin"]);
        foreach (var folder in folders)
            foreach (var ending in endings)
            {
                try
                {
                    string path = Path.Combine(folder, command + ending);
                    if (File.Exists(path))
                        return path;
                }
                catch (ArgumentException) { }
            }

        return null;
    }

    public async Task<CommandResult> RunAsync(string command, IReadOnlyList<string> arguments, CancellationToken stop = default, TimeSpan? limit = null)
    {
        string program = Find(command) ?? command;
        IReadOnlyList<string> words = arguments;
        if (!OperatingSystem.IsWindows() && Has("sh"))
        {
            // Ctrl+C in a terminal goes to everything that runs in it, and would leave half an app. What is ignored here
            // stays ignored in what is started. Homebrew listens to it all the same, so it gets a group of its own. Not
            // for a cask: that may ask for the password, and then has to be in front.
            bool alone = command == "brew" && !arguments.Contains("--cask") && Has("bash");
            words = ["-c", alone ? "set -m; \"$@\" & wait $!" : "trap '' INT; exec \"$@\"", "sh", program, .. arguments];
            program = Find(alone ? "bash" : "sh")!;
        }

        var start = new ProcessStartInfo(program)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var argument in words)
            start.ArgumentList.Add(argument);
        // The words of the commands are read, so they have to be the English ones.
        start.Environment["LC_ALL"] = "C";
        start.Environment["LANG"] = "C";
        start.Environment["HOMEBREW_NO_AUTO_UPDATE"] = "1";
        start.Environment["HOMEBREW_NO_ANALYTICS"] = "1";
        start.Environment["DEBIAN_FRONTEND"] = "noninteractive";

        using var process = new Process { StartInfo = start };
        try
        {
            process.Start();
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or FileNotFoundException)
        {
            return new CommandResult(127, "", ex.Message);
        }

        process.StandardInput.Close();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop);
        timeout.CancelAfter(limit ?? TimeSpan.FromMinutes(2));
        var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
        var error = process.StandardError.ReadToEndAsync(timeout.Token);
        try
        {
            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            return new CommandResult(process.ExitCode, await output.ConfigureAwait(false), await error.ConfigureAwait(false));
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); }
            // What runs as an administrator can't be ended from here.
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or AggregateException) { }
            stop.ThrowIfCancellationRequested();
            return new CommandResult(124, "", "It took too long.");
        }
    }
}

/// <summary>Everything the engine uses of the computer it runs on.</summary>
public sealed class Computer
{
    public required SystemPaths Paths { get; init; }
    public required IRegistry Registry { get; init; }
    public required ICommands Commands { get; init; }
    public required ITrash Trash { get; init; }
    /// <summary>Starts an uninstaller and waits for it and everything it starts.</summary>
    public required IUninstallerRunner Runner { get; init; }
    public Func<DateTime> Now { get; init; } = () => DateTime.Now;
    /// <summary>The programs that are running, for "close it first".</summary>
    public Func<IReadOnlyList<RunningProgram>> RunningPrograms { get; init; } = Processes.Running;
    /// <summary>Whether this process may change what belongs to all users.</summary>
    public Func<bool> IsAdmin { get; init; } = Processes.IsAdmin;

    public SystemKind Kind => Paths.Kind;
    public Protection Protection => _protection ??= new Protection(Paths);
    private Protection? _protection;

    public static Computer Real()
    {
        var paths = SystemPaths.Real();
        var commands = new SystemCommands();
        return new Computer
        {
            Paths = paths,
            Registry = OperatingSystem.IsWindows() ? new Windows.WindowsRegistry() : new MemoryRegistry(),
            Commands = commands,
            Trash = OperatingSystem.IsWindows() ? new Windows.RecycleBin() : OperatingSystem.IsMacOS() ? new Mac.MacTrash(paths) : new Linux.XdgTrash(paths),
            Runner = new UninstallerRunner(),
        };
    }
}

internal static class Processes
{
    public static IReadOnlyList<RunningProgram> Running()
    {
        var all = new List<RunningProgram>();
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    if (process.MainModule?.FileName is { Length: > 0 } path)
                        all.Add(new RunningProgram(process.Id, process.ProcessName, path));
                }
                catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException)
                {
                    // Programs of the system and of other users can't be asked. They are not what gets removed here.
                }
            }
        }

        return all;
    }

    public static bool IsAdmin()
    {
        if (OperatingSystem.IsWindows())
        {
            using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
            return new System.Security.Principal.WindowsPrincipal(identity).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
        }

        return geteuid() == 0;
    }

    [DllImport("libc")]
    private static extern uint geteuid();
}
