using OddUninstaller.Engine;

namespace OddUninstaller.Tests;

/// <summary>A computer that is only a temporary folder and a registry in memory.</summary>
internal sealed class StandIn : IDisposable
{
    public string Folder { get; } = Directory.CreateTempSubdirectory("odd-uninstaller-test-").FullName;
    public MemoryRegistry Registry { get; } = new();
    public FakeCommands Commands { get; } = new();
    public FakeRunner Runner { get; } = new();
    public FakeElevation Elevation { get; }
    public SystemPaths Paths { get; }
    public Computer Computer { get; }
    public UninstallEngine Engine { get; }
    public FolderTrash Trash { get; }
    public List<RunningProgram> Running { get; } = [];

    public StandIn(SystemKind kind, DateTime? now = null)
    {
        // macOS has its temporary folder behind a link.
        Folder = Files.RealParent(Folder)!;
        string home = Path.Combine(Folder, "home", "me");
        Directory.CreateDirectory(home);
        Paths = kind == SystemKind.Windows
            ? new SystemPaths
            {
                Kind = kind, Home = home, Root = Folder,
                Data = Path.Combine(home, "AppData", "Local", "OddUninstaller"),
                ProgramFiles = Make("Program Files"), ProgramFilesX86 = Make("Program Files (x86)"), ProgramData = Make("ProgramData"),
                RoamingAppData = Make("home/me/AppData/Roaming"), LocalAppData = Make("home/me/AppData/Local"), WindowsFolder = Make("Windows"),
                CommonStartMenu = Make("ProgramData/Microsoft/Windows/Start Menu"), CommonDesktop = Make("home/Public/Desktop"),
            }
            : new SystemPaths { Kind = kind, Home = home, Root = Folder, Data = Path.Combine(home, kind == SystemKind.Mac ? "Library/Application Support/OddUninstaller" : ".local/share/OddUninstaller") };
        Trash = new FolderTrash(Path.Combine(Folder, "trash"));
        Computer = new Computer { Paths = Paths, Registry = Registry, Commands = Commands, Trash = Trash, Runner = Runner, IsAdmin = () => false, RunningPrograms = () => Running, Now = () => now ?? DateTime.Now };
        Elevation = new FakeElevation(this);
        Engine = new UninstallEngine(Computer, null, Elevation);
    }

    public string At(string path) => Path.Combine(Folder, path.Replace('/', Path.DirectorySeparatorChar));

    public string Make(string folder)
    {
        Directory.CreateDirectory(At(folder));
        return At(folder);
    }

    public string Write(string file, string text = "x")
    {
        Directory.CreateDirectory(Path.GetDirectoryName(At(file))!);
        File.WriteAllText(At(file), text);
        return At(file);
    }

    public string WriteShortcut(string file, string target)
    {
        Write(file);
        File.WriteAllBytes(At(file), OddUninstaller.Engine.Windows.ShortcutFile.Make(target));
        return At(file);
    }

    public const string Uninstall = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\";

    /// <summary>A normal Windows program with its folder and its entry.</summary>
    /// <summary>What Ctrl+C sets, for a test that stops in the middle.</summary>
    public CancellationTokenSource? Stopping { get; set; }

    public InstalledApp Program(string name, string publisher, string? folder = null, string hive = "HKCU", string? key = null)
    {
        string place = Make(folder ?? $"Program Files/{name}");
        File.WriteAllText(Path.Combine(place, name.Replace(" ", "") + ".exe"), "program");
        File.WriteAllText(Path.Combine(place, "uninstall.exe"), "uninstaller");
        string entry = $@"{hive}\{Uninstall}{key ?? name}";
        Registry.Add(entry, ("DisplayName", name), ("Publisher", publisher), ("InstallLocation", place), ("UninstallString", $"\"{Path.Combine(place, "uninstall.exe")}\""), ("DisplayVersion", "1.0"), ("InstallDate", "20250102"));
        return Engine.ListAsync().Result.Single(app => app.RegistryKey == entry);
    }

    public IReadOnlyList<Leftover> Leftovers(InstalledApp app)
    {
        var apps = Engine.ListAsync().Result;
        return Engine.FindLeftoversAsync(Engine.RememberAsync(app).Result, apps).Result;
    }

    public void Dispose()
    {
        try { Directory.Delete(Folder, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}

/// <summary>Answers commands from a list, and notes which were run.</summary>
internal sealed class FakeCommands : ICommands
{
    public Dictionary<string, CommandResult> Answers { get; } = new(StringComparer.Ordinal);
    public List<string> Ran { get; } = [];
    public HashSet<string> Installed { get; } = new(StringComparer.Ordinal);
    public Action<string>? Running { get; set; }
    /// <summary>For an answer that depends on what is asked for. Nothing means that it doesn't know.</summary>
    public Func<string, IReadOnlyList<string>, string?>? Answering { get; set; }

    public void Answer(string line, string output, int code = 0, string error = "")
    {
        Installed.Add(line.Split(' ')[0]);
        Answers[line] = new CommandResult(code, output, error);
    }

    public bool Has(string command) => Installed.Contains(command);

    public Task<CommandResult> RunAsync(string command, IReadOnlyList<string> arguments, CancellationToken stop = default, TimeSpan? limit = null)
    {
        string line = string.Join(' ', arguments.Prepend(command));
        lock (Ran)
            Ran.Add(line);
        Running?.Invoke(line);
        if (Answering?.Invoke(command, arguments) is { } made)
            return Task.FromResult(new CommandResult(0, made, ""));
        return Task.FromResult(Answers.TryGetValue(line, out var known) ? known : Answers.Where(one => line.StartsWith(one.Key, StringComparison.Ordinal)).OrderByDescending(one => one.Key.Length).Select(one => one.Value).FirstOrDefault() ?? new CommandResult(1, "", "not answered"));
    }
}

internal sealed class FakeRunner : IUninstallerRunner
{
    public Func<string, string, UninstallOutcome> Uninstall { get; set; } = (_, _) => new UninstallOutcome(true, 0, null);
    public List<string> Ran { get; } = [];

    public Task<UninstallOutcome> RunAsync(string program, string arguments, bool show, CancellationToken stop)
    {
        Ran.Add($"{program}|{arguments}|{show}");
        return Task.FromResult(Uninstall(program, arguments));
    }
}

/// <summary>Stands in for the question for an administrator.</summary>
internal sealed class FakeElevation(StandIn system) : IElevation
{
    public bool SaysNo { get; set; }
    public List<Job> Jobs { get; } = [];

    public async Task<List<JobResult>?> RunAsync(Job job, CancellationToken stop)
    {
        Jobs.Add(job);
        if (SaysNo)
            return null;
        var allowed = new MemoryRegistryGate(system.Registry);
        using (allowed)
            return await new Cleaner(new Computer { Paths = system.Paths, Registry = system.Registry, Commands = system.Commands, Trash = system.Trash, Runner = system.Runner, IsAdmin = () => true }).RunAsync(job, stop);
    }

    public Task<CommandResult> RunAsync(string command, IReadOnlyList<string> arguments, CancellationToken stop) =>
        SaysNo ? Task.FromResult(new CommandResult(126, "", "")) : system.Commands.RunAsync("admin " + command, arguments, stop);

    private sealed class MemoryRegistryGate : IDisposable
    {
        private readonly MemoryRegistry _registry;
        private readonly List<string> _closed;
        public MemoryRegistryGate(MemoryRegistry registry)
        {
            _registry = registry;
            _closed = [.. registry.ReadOnlyRoots];
            registry.ReadOnlyRoots.Clear();
        }

        public void Dispose() => _registry.ReadOnlyRoots.AddRange(_closed);
    }
}
