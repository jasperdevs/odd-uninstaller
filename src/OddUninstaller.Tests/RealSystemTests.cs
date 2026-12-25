using OddUninstaller.Engine;
using Xunit;

namespace OddUninstaller.Tests;

/// <summary>
/// The parts that only a real system can prove: its Recycle Bin or Trash, its registry, a service, a task, and the second
/// process with the rights of an administrator. Only on the clean machines of GitHub Actions, never on somebody's computer.
/// </summary>
public class RealSystemTests
{
    private static void OnlyOnActions(bool andThisSystem = true) =>
        Assert.SkipUnless(andThisSystem && Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true" && Environment.GetEnvironmentVariable("ODDUNINSTALLER_REAL") == "1", "Only on the clean machines of GitHub Actions.");

    [Fact]
    public void TheTrashKeepsAndGivesBack()
    {
        OnlyOnActions();
        var trash = Computer.Real().Trash;
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string folder = Path.Combine(home, "OddUninstaller test " + Guid.NewGuid().ToString("N")[..6]), file = folder + ".txt", inner = Path.Combine(folder, "inner", "a.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(inner)!);
        File.WriteAllText(inner, "hello");
        File.WriteAllText(file, "file");
        foreach (var path in new[] { folder, file })
        {
            string kept = trash.Move(path);
            Assert.False(Files.Exists(path));
            Assert.True(Files.Exists(kept));
            trash.Restore(kept, path);
            Assert.True(Files.Exists(path));
        }

        Assert.Equal("hello", File.ReadAllText(inner));
        Assert.Equal("file", File.ReadAllText(file));
    }

    [Theory, InlineData(false), InlineData(true)]
    public async Task WindowsRemovesAndRestoresKeysServicesAndTasks(bool withSecondProcess)
    {
        OnlyOnActions(OperatingSystem.IsWindows());
        string program = Environment.GetEnvironmentVariable("ODDUNINSTALLER_PROGRAM") ?? "";
        Assert.SkipUnless(!withSecondProcess || File.Exists(program), "Needs the app itself.");
        var real = Computer.Real();
        var computer = new Computer
        {
            Paths = real.Paths,
            Registry = real.Registry,
            Commands = real.Commands,
            Trash = real.Trash,
            Runner = real.Runner,
            // The account of the runner is an administrator, so the first process only says that it is not one.
            IsAdmin = withSecondProcess ? () => false : real.IsAdmin,
        };
        var engine = new UninstallEngine(computer, null, new WindowsElevation(program));

        string name = "OddTest" + Guid.NewGuid().ToString("N")[..6], folder = Path.Combine(real.Paths.ProgramFiles, name), key = $@"HKLM\Software\{name}";
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "a.txt"), "hello");
        await Ok("reg", "add", key + @"\Inner", "/v", "Number", "/t", "REG_DWORD", "/d", "7", "/f");
        await Ok("reg", "add", key, "/v", "Text", "/t", "REG_EXPAND_SZ", "/d", @"%TEMP%\x", "/f");
        await Ok("sc", "create", name, "binPath=", Path.Combine(folder, "service.exe"), "start=", "demand", "DisplayName=", "Odd test");
        await Ok("schtasks", "/create", "/tn", name, "/tr", $"\"{Path.Combine(folder, "task.exe")}\"", "/sc", "daily", "/f");

        var app = new InstalledApp { Id = name, Name = name, Source = AppSource.Program, Location = folder };
        Leftover One(LeftoverKind kind, string path) => new() { Kind = kind, Path = path, Confidence = Confidence.Sure, Reason = "test", NeedsAdmin = true };
        var entry = await engine.CleanAsync(app, [One(LeftoverKind.Service, name), One(LeftoverKind.ScheduledTask, "\\" + name), One(LeftoverKind.RegistryKey, key), One(LeftoverKind.Folder, folder)], true, []);
        Assert.All(entry.Items, item => Assert.Null(item.Error));
        Assert.Equal(4, entry.Items.Count);
        Assert.False(Directory.Exists(folder));
        Assert.False(real.Registry.KeyExists(key));
        Assert.False((await real.Commands.RunAsync("sc", ["query", name])).Ok);
        Assert.False((await real.Commands.RunAsync("schtasks", ["/query", "/tn", name])).Ok);

        Assert.Empty(await engine.UndoAsync(engine.History.Load().Single(one => one.Id == entry.Id)));
        Assert.Equal("hello", File.ReadAllText(Path.Combine(folder, "a.txt")));
        Assert.Equal(7, real.Registry.Number(key + @"\Inner", "Number"));
        Assert.Contains("REG_EXPAND_SZ", (await real.Commands.RunAsync("reg", ["query", key, "/v", "Text"])).Output);
        Assert.True((await real.Commands.RunAsync("schtasks", ["/query", "/tn", name])).Ok);
        Assert.True(real.Registry.KeyExists(@"HKLM\SYSTEM\CurrentControlSet\Services\" + name));

        async Task Ok(string command, params string[] arguments)
        {
            var answer = await real.Commands.RunAsync(command, arguments);
            Assert.True(answer.Ok, command + ": " + answer.Output + answer.Error);
        }
    }

    [Fact]
    public async Task ReadsTheRealList()
    {
        OnlyOnActions();
        var apps = await new UninstallEngine(Computer.Real()).ListAsync();
        Assert.NotEmpty(apps);
        Assert.Equal(apps.Count, apps.Select(app => app.Id).Distinct().Count());
    }
}
