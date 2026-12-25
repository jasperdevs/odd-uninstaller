using OddUninstaller.Engine;
using OddUninstaller.Engine.Windows;
using Xunit;

namespace OddUninstaller.Tests;

/// <summary>From the list to the undo, on a Windows that is only a folder.</summary>
public class WindowsTests
{
    private const string Run = @"HKCU\Software\Microsoft\Windows\CurrentVersion\Run";

    /// <summary>Some setups count wrong and write zeros after the text. OddUninstaller's own is one of them.</summary>
    [Fact]
    public async Task ReadsTextOnlyToItsEnd()
    {
        using var system = new StandIn(SystemKind.Windows);
        var app = system.Program("OddUninstaller", "JasperDevs");
        foreach (var name in new[] { "DisplayName", "InstallLocation", "Publisher", "UninstallString" })
            system.Registry.SetValue(app.RegistryKey!, system.Registry.Value(app.RegistryKey!, name)! with { Data = system.Registry.Text(app.RegistryKey!, name) + "\0\0\0" });
        var read = Assert.Single(await system.Engine.ListAsync());
        Assert.Equal((app.Name, app.Location, app.Publisher, app.UninstallCommand), (read.Name, read.Location, read.Publisher, read.UninstallCommand));
        Assert.True(read.IsProtected);
    }

    [Fact]
    public async Task ListsPrograms()
    {
        using var system = new StandIn(SystemKind.Windows);
        var app = system.Program("Inkwell", "Inkwell Labs");
        Assert.Equal("Inkwell", app.Name);
        Assert.Equal(new DateTime(2025, 1, 2), app.InstalledOn);
        Assert.False(app.NeedsAdmin);
        system.Registry.Add($@"HKLM\{StandIn.Uninstall}Hidden", ("DisplayName", "Hidden part"), ("UninstallString", "x.exe"), ("SystemComponent", 1));
        system.Registry.Add($@"HKLM\{StandIn.Uninstall}KB1", ("DisplayName", "Update for Foo"), ("UninstallString", "x.exe"), ("ParentKeyName", "Foo"));
        system.Registry.Add($@"HKLM\{StandIn.Uninstall}NoCommand", ("DisplayName", "Nothing to run"));
        system.Registry.Add($@"HKLM\{StandIn.Uninstall}Nameless", ("UninstallString", "x.exe"));
        system.Registry.Add($@"HKLM\{StandIn.Uninstall}{{11111111-2222-3333-4444-555555555555}}", ("DisplayName", "Packed"), ("WindowsInstaller", 1), ("UninstallString", "MsiExec.exe /I{11111111-2222-3333-4444-555555555555}"), ("EstimatedSize", 2048));
        var apps = await system.Engine.ListAsync();
        Assert.Equal(["Inkwell", "Packed"], apps.Select(one => one.Name));
        Assert.Equal("{11111111-2222-3333-4444-555555555555}", apps[1].MsiProductCode);
        Assert.Equal(2048 * 1024, apps[1].SizeBytes);
        Assert.True(apps[1].NeedsAdmin);
    }

    [Fact]
    public async Task DoesNotTakeASharedFolderForTheAppsOwn()
    {
        using var system = new StandIn(SystemKind.Windows);
        Assert.Null(system.Program("Inkwell", "Inkwell Labs", folder: "Program Files/Adobe").Location);
        // An empty location, and an uninstaller right in a folder with another name.
        string file = system.Write("Program Files/Tools/uninstall.exe");
        system.Registry.Add($@"HKCU\{StandIn.Uninstall}Sketchpad", ("DisplayName", "Sketchpad"), ("UninstallString", file));
        Assert.Null((await system.Engine.ListAsync()).Single(app => app.Name == "Sketchpad").Location);
    }

    [Fact]
    public async Task FindsRemovesAndPutsBackEverything()
    {
        using var system = new StandIn(SystemKind.Windows);
        var app = system.Program("Inkwell", "Inkwell Labs", hive: "HKLM");
        string program = Path.Combine(app.Location!, "Inkwell.exe");
        string settings = system.Write("home/me/AppData/Roaming/Inkwell/settings.json", "mine");
        string cache = system.Write("home/me/AppData/Local/Inkwell Labs/Inkwell/cache.bin", "cache");
        system.Write("ProgramData/Inkwell/shared.dat");
        string shortcut = system.WriteShortcut("home/me/Desktop/Inkwell.lnk", program);
        system.WriteShortcut("ProgramData/Microsoft/Windows/Start Menu/Programs/Inkwell/Inkwell.lnk", program);
        string other = system.WriteShortcut("home/me/Desktop/Other.lnk", system.At("Program Files/Other/other.exe"));
        system.Registry.ReadOnlyRoots.Add("HKLM");
        system.Registry.Add(@"HKCU\Software\Inkwell\Recent", ("One", "a.txt"), ("Number", 7), ("Bytes", new byte[] { 1, 2 }), ("Lines", new[] { "a", "b" }), ("Big", 5L));
        system.Registry.Add(Run, ("Inkwell", $"\"{program}\" --quiet"), ("Other", @"C:\Other\other.exe"));
        system.Registry.Add(@"HKLM\SYSTEM\CurrentControlSet\Services\InkwellSync", ("ImagePath", $"\"{Path.Combine(app.Location!, "sync.exe")}\" --service"));
        system.Registry.Add(@"HKLM\SYSTEM\CurrentControlSet\Services\Other", ("ImagePath", @"C:\Other\svc.exe"));
        string task = $"<Task xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\"><Actions><Exec><Command>\"{Path.Combine(app.Location!, "update.exe")}\"</Command></Exec></Actions></Task>";
        system.Commands.Answer("schtasks /query", $"<?xml version=\"1.0\"?>\r\n<Tasks>\r\n<!-- \\Inkwell Update -->\r\n{task}\r\n<!-- \\Other -->\r\n<Task><Actions><Exec><Command>C:\\Other\\x.exe</Command></Exec></Actions></Task>\r\n</Tasks>");
        system.Commands.Answer("schtasks /delete", "");
        system.Commands.Answer("schtasks /create", "");
        system.Commands.Answer("sc stop", "");
        system.Commands.Answer("sc delete", "");

        // Its uninstaller takes away the program and its entry, and leaves the rest.
        system.Runner.Uninstall = (_, _) =>
        {
            Directory.Delete(app.Location!, true);
            system.Registry.ReadOnlyRoots.Clear();
            system.Registry.DeleteKey(app.RegistryKey!);
            system.Registry.ReadOnlyRoots.Add("HKLM");
            return new UninstallOutcome(true, 0, null);
        };
        var before = await system.Engine.RememberAsync(app);
        Assert.True((await system.Engine.RemoveAsync(app, quiet: false)).Removed);
        var apps = await system.Engine.ListAsync();
        var found = await system.Engine.FindLeftoversAsync(before, apps);
        Assert.All(found, one => Assert.Equal(Confidence.Sure, one.Confidence));
        Assert.All(found, one => Assert.NotEmpty(one.Reason));
        Assert.Equal(
            new[]
            {
                (LeftoverKind.Folder, "Inkwell"), (LeftoverKind.Folder, "Inkwell"), (LeftoverKind.Folder, "Inkwell"), (LeftoverKind.Folder, "Inkwell"), (LeftoverKind.RegistryKey, "Inkwell"), (LeftoverKind.ScheduledTask, "Inkwell Update"),
                (LeftoverKind.Service, "InkwellSync"), (LeftoverKind.Shortcut, "Inkwell.lnk"), (LeftoverKind.StartupEntry, "Run::Inkwell"),
            }.Order(),
            found.Select(one => (one.Kind, one.Path[(one.Path.LastIndexOfAny(['\\', '/']) + 1)..])).Order());

        var entry = await system.Engine.CleanAsync(app, found, true, apps);
        Assert.All(entry.Items, item => Assert.Null(item.Error));
        Assert.False(File.Exists(settings));
        Assert.False(Directory.Exists(system.At("home/me/AppData/Local/Inkwell Labs")), "The empty folder of the publisher goes too.");
        Assert.False(File.Exists(shortcut));
        Assert.True(File.Exists(other));
        Assert.False(system.Registry.KeyExists(@"HKCU\Software\Inkwell"));
        Assert.Null(system.Registry.Value(Run, "Inkwell"));
        Assert.NotNull(system.Registry.Value(Run, "Other"));
        Assert.Contains("sc delete InkwellSync", system.Commands.Ran);
        // One question for an administrator, and only for what needs one.
        Assert.Equal(4, Assert.Single(system.Elevation.Jobs).Remove.Count);

        // The history is read again from its file, as after a restart.
        var saved = Assert.Single(system.Engine.History.Load());
        Assert.True(UninstallEngine.CanUndo(saved));
        system.Registry.ReadOnlyRoots.Clear();
        system.Registry.DeleteKey(@"HKLM\SYSTEM\CurrentControlSet\Services\InkwellSync");
        system.Registry.ReadOnlyRoots.Add("HKLM");
        Assert.Empty(await system.Engine.UndoAsync(saved));
        Assert.Equal("mine", File.ReadAllText(settings));
        Assert.Equal("cache", File.ReadAllText(cache));
        Assert.True(File.Exists(shortcut));
        Assert.Equal(7, system.Registry.Value(@"HKCU\Software\Inkwell\Recent", "Number")!.Data);
        Assert.Equal(5L, system.Registry.Value(@"HKCU\Software\Inkwell\Recent", "Big")!.Data);
        Assert.Equal(new byte[] { 1, 2 }, system.Registry.Value(@"HKCU\Software\Inkwell\Recent", "Bytes")!.Data);
        Assert.Equal(["a", "b"], (string[])system.Registry.Value(@"HKCU\Software\Inkwell\Recent", "Lines")!.Data);
        Assert.NotNull(system.Registry.Value(Run, "Inkwell"));
        Assert.True(system.Registry.KeyExists(@"HKLM\SYSTEM\CurrentControlSet\Services\InkwellSync"));
        Assert.Contains(system.Commands.Ran, line => line.StartsWith(@"schtasks /create /tn \Inkwell Update", StringComparison.Ordinal));
        Assert.False(UninstallEngine.CanUndo(Assert.Single(system.Engine.History.Load())));
    }

    /// <summary>The most important ones: what belongs to somebody else is not even listed, or not ticked.</summary>
    [Fact]
    public void LeavesOtherAppsAlone()
    {
        using var system = new StandIn(SystemKind.Windows);
        var app = system.Program("Nimbus", "Cloudworks Inc.");
        system.Program("Nimbus Studio", "Cloudworks Inc.");
        system.Program("Skyline", "Cloudworks");
        system.Write("home/me/AppData/Roaming/Nimbus/a");
        system.Write("home/me/AppData/Roaming/Nimbus Studio/a");
        system.Write("home/me/AppData/Roaming/Nimbusters/a");
        system.Write("home/me/AppData/Roaming/Cloudworks/shared.dat");
        system.Write("home/me/AppData/Roaming/Skyline/a");
        system.Write("home/me/AppData/Local/Nimbus Player/a");
        var found = system.Leftovers(app).Where(one => !one.Path.StartsWith("HK", StringComparison.Ordinal)).ToDictionary(one => Path.GetRelativePath(system.Folder, one.Path).Replace('\\', '/'));
        Assert.Equal(["Program Files/Nimbus", "home/me/AppData/Local/Nimbus Player", "home/me/AppData/Roaming/Nimbus"], found.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(Confidence.Likely, found["home/me/AppData/Roaming/Nimbus"].Confidence); // Nimbus Studio could use it too.
        Assert.Equal(Confidence.Unsure, found["home/me/AppData/Local/Nimbus Player"].Confidence);
    }

    [Fact]
    public void IsNotSureAboutCommonNames()
    {
        using var system = new StandIn(SystemKind.Windows);
        var app = system.Program("Player", "Somebody");
        system.Write("home/me/AppData/Roaming/Player/a");
        system.Registry.Add(@"HKCU\Software\Player");
        Assert.All(system.Leftovers(app).Where(one => one.Path.Contains("Roaming") || one.Path == @"HKCU\Software\Player"), one => Assert.Equal(Confidence.Unsure, one.Confidence));
    }

    [Fact]
    public void NeverOffersAFolderWithAnotherAppInIt()
    {
        using var system = new StandIn(SystemKind.Windows);
        // Myth II and Minecraft Dungeons: installed right in a folder that has more in it.
        var app = system.Program("Dungeon", "Studio", folder: "Games");
        system.Program("Racer", "Other", folder: "Games/Racer");
        system.WriteShortcut("home/me/Desktop/Racer.lnk", system.At("Games/Racer/Racer.exe"));
        var found = system.Leftovers(app);
        Assert.DoesNotContain(found, one => one.Kind == LeftoverKind.Folder);
        Assert.DoesNotContain(found, one => one.Kind == LeftoverKind.Shortcut);
    }

    [Fact]
    public void DoesNotTickAFolderWithAnotherNameOrWithDocuments()
    {
        using var system = new StandIn(SystemKind.Windows);
        var app = system.Program("Dungeon", "Studio", folder: "Games");
        system.WriteShortcut("home/me/Desktop/Unknown.lnk", system.At("Games/Unknown/unknown.exe"));
        Assert.Equal(Confidence.Likely, system.Leftovers(app).Single(one => one.Kind == LeftoverKind.Folder).Confidence);
        Assert.Equal(Confidence.Likely, system.Leftovers(app).Single(one => one.Kind == LeftoverKind.Shortcut).Confidence);

        var writer = system.Program("Quillpad", "Quill");
        system.Write("home/me/AppData/Roaming/Quillpad/letter.docx");
        system.Write("home/me/AppData/Local/Quillpad/Saves/1.sav");
        Assert.All(system.Leftovers(writer).Where(one => Path.GetRelativePath(system.Folder, one.Path).Contains("AppData")), one => Assert.Equal(Confidence.Likely, one.Confidence));
    }

    [Fact]
    public async Task MovesALinkAndNotWhatItLeadsTo()
    {
        using var system = new StandIn(SystemKind.Windows);
        var app = system.Program("Inkwell", "Inkwell Labs");
        string photo = system.Write("photos/1.jpg");
        system.Write("home/me/AppData/Roaming/Inkwell/a");
        if (!Links.Make(system.At("home/me/AppData/Roaming/Inkwell/pictures"), system.At("photos")) || !Links.Make(system.At("home/me/AppData/Local/Inkwell"), system.At("photos")))
            Assert.Skip("This account may not make links.");
        var found = system.Leftovers(app);
        Assert.Equal(1, found.Single(one => one.Path.Contains("Roaming")).SizeBytes);
        var entry = await system.Engine.CleanAsync(app, found, true, []);
        Assert.All(entry.Items, item => Assert.Null(item.Error));
        Assert.False(Files.Exists(system.At("home/me/AppData/Local/Inkwell")));
        Assert.True(File.Exists(photo));
        await system.Engine.UndoAsync(entry);
        Assert.True(Files.IsLink(system.At("home/me/AppData/Local/Inkwell")));
        Assert.True(File.Exists(photo));
    }

    [Fact]
    public async Task SaysWhenTheUninstallerWasClosedOrIsMissing()
    {
        using var system = new StandIn(SystemKind.Windows);
        var app = system.Program("Inkwell", "Inkwell Labs");
        var outcome = await system.Engine.RemoveAsync(app, quiet: false);
        Assert.False(outcome.Removed);
        Assert.Contains("still installed", outcome.Message);
        system.Runner.Uninstall = (_, _) => new UninstallOutcome(false, null, null, Cancelled: true);
        Assert.True((await system.Engine.RemoveAsync(app, quiet: false)).Cancelled);
        File.Delete(Path.Combine(app.Location!, "uninstall.exe"));
        Assert.Equal("Its uninstaller is missing.", (await system.Engine.RemoveAsync(app, quiet: false)).Message);
        // Then removing it anyway takes the program and its entry.
        var found = system.Leftovers(app);
        Assert.Contains(found, one => one.Path == app.Location && one.Confidence == Confidence.Sure);
        Assert.Contains(found, one => one.Path == app.RegistryKey && one.Confidence == Confidence.Sure);
    }

    [Fact]
    public async Task KeepsWhatTheAdministratorWasNotAllowedFor()
    {
        using var system = new StandIn(SystemKind.Windows);
        var app = system.Program("Inkwell", "Inkwell Labs");
        string shared = system.Write("ProgramData/Inkwell/a"), own = system.Write("home/me/AppData/Roaming/Inkwell/a");
        system.Elevation.SaysNo = true;
        var entry = await system.Engine.CleanAsync(app, system.Leftovers(app), true, []);
        Assert.True(File.Exists(shared));
        Assert.False(File.Exists(own));
        Assert.Contains(entry.Items, item => item.Path == Path.GetDirectoryName(shared) && item.Error!.Contains("You said no"));
    }

    [Fact]
    public async Task DoesNotPutThingsBackOverNewOnes()
    {
        using var system = new StandIn(SystemKind.Windows);
        var app = system.Program("Inkwell", "Inkwell Labs");
        string file = system.Write("home/me/AppData/Roaming/Inkwell/a", "old");
        var entry = await system.Engine.CleanAsync(app, system.Leftovers(app), true, []);
        system.Write("home/me/AppData/Roaming/Inkwell/a", "new");
        Assert.Contains(await system.Engine.UndoAsync(entry), one => one.Error == "There is something else in its place now.");
        Assert.Equal("new", File.ReadAllText(file));
        Assert.True(UninstallEngine.CanUndo(entry));
    }

    [Fact]
    public async Task LooksAgainBeforeItRemoves()
    {
        using var system = new StandIn(SystemKind.Windows);
        var app = system.Program("Inkwell", "Inkwell Labs");
        var found = system.Leftovers(app);
        // Something was installed into the folder after the list was made.
        var late = system.Program("Late", "Other", folder: "Program Files/Inkwell/Late");
        var entry = await system.Engine.CleanAsync(app, found, true, [app, late]);
        Assert.True(Directory.Exists(late.Location));
        Assert.Contains(entry.Items, item => item.Error == "Late is in it.");
    }

    [Theory]
    [InlineData("\"C:\\A b\\u.exe\" /x", "C:\\A b\\u.exe", "/x")]
    [InlineData("C:\\A b\\u.exe /x y", "C:\\A b\\u.exe", "/x y")]
    [InlineData("C:\\Gone it is\\u.exe /x", "C:\\Gone it is\\u.exe", "/x")]
    [InlineData("MsiExec.exe /X{1}", "MsiExec.exe", "/X{1}")]
    [InlineData("rundll32 a,b", "rundll32", "a,b")]
    public void SplitsCommands(string command, string program, string arguments) =>
        Assert.Equal((program, arguments), UninstallCommand.Split(command, file => file == @"C:\A b\u.exe"));

    [Fact]
    public void AsksEachInstallerInItsWayToBeQuiet()
    {
        InstalledApp App(string command, string? quiet = null, string? code = null) => new() { Id = "a", Name = "A", Source = AppSource.Program, UninstallCommand = command, QuietUninstallCommand = quiet, MsiProductCode = code };
        string Quiet(InstalledApp app, InstallerType type) => UninstallCommand.For(app, true, _ => true, _ => type)!.Arguments;
        Assert.Equal("/S", Quiet(App("\"C:\\a\\u.exe\""), InstallerType.Nsis));
        Assert.Equal("/SILENT /SUPPRESSMSGBOXES /NORESTART", Quiet(App("\"C:\\a\\unins000.exe\""), InstallerType.InnoSetup));
        Assert.Equal("/x {1} /passive /norestart", Quiet(App("msiexec /i{1}", code: "{1}"), InstallerType.Msi));
        Assert.Equal("/x {1} /norestart", UninstallCommand.For(App("msiexec /i{1}", code: "{1}"), false)!.Arguments);
        Assert.Equal("--uninstall --quiet", Quiet(App("\"C:\\a\\u.exe\" --uninstall", "\"C:\\a\\u.exe\" --uninstall --quiet"), InstallerType.Unknown));
        Assert.Null(UninstallCommand.For(App(""), true));
    }

    [Fact]
    public async Task ReadsShortcutsAndLastUse()
    {
        Assert.Equal(@"C:\Ünï\app 微.exe", ShortcutFile.Target(ShortcutFile.Make(@"C:\Ünï\app 微.exe")));
        Assert.Null(ShortcutFile.Target(new byte[10]));
        Assert.Null(ShortcutFile.Target([0x4C, .. new byte[90]]));
        using var system = new StandIn(SystemKind.Windows);
        var app = system.Program("Inkwell", "Inkwell Labs");
        var when = new DateTime(2025, 6, 1, 12, 0, 0, DateTimeKind.Local);
        var record = new byte[72];
        BitConverter.GetBytes(when.ToFileTimeUtc()).CopyTo(record, 60);
        system.Registry.Add(@"HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\UserAssist\{1}\Count", (WindowsApps.Rot13(Path.Combine(app.Location!, "Inkwell.exe")), record));
        Assert.Equal(when, (await system.Engine.ListAsync()).Single().LastUsed);
    }

    [Fact]
    public async Task ReadsScoopWithoutFollowingItsLinks()
    {
        using var system = new StandIn(SystemKind.Windows);
        system.Write("home/me/scoop/apps/ripgrep/current/manifest.json", """{"version":"14.1","homepage":"https://example.org/x"}""");
        system.Write("home/me/scoop/persist/ripgrep/config");
        system.Write("home/me/scoop/apps/scoop/current/manifest.json", "{}");
        var app = Assert.Single(await system.Engine.ListAsync());
        Assert.Equal(("ripgrep", "14.1", AppSource.Scoop), (app.Name, app.Version, app.Source));
        system.Commands.Running = line => { if (line.StartsWith("scoop", StringComparison.Ordinal)) Directory.Delete(app.Location!, true); };
        system.Commands.Answer("scoop uninstall ripgrep", "");
        Assert.True((await system.Engine.RemoveAsync(app, false)).Removed);
        Assert.Equal("Scoop keeps the data of this app in it.", system.Leftovers(app).Single().Reason);
    }

    [Fact]
    public async Task TakesAPortableAppThatIsDropped()
    {
        using var system = new StandIn(SystemKind.Windows);
        var installed = system.Program("Inkwell", "Inkwell Labs");
        var apps = await system.Engine.ListAsync();
        Assert.Equal(installed.Id, system.Engine.FromPath(Path.Combine(installed.Location!, "Inkwell.exe"), apps)!.Id);
        string program = system.Write("Tools/Pixelpeek/pixelpeek.exe");
        var portable = system.Engine.FromPath(program, apps)!;
        Assert.Equal((AppSource.Portable, "Pixelpeek"), (portable.Source, portable.Name));
        Assert.Null(system.Engine.FromPath(system.Write("home/me/Downloads/setup.exe"), apps));
        Assert.Null(system.Engine.FromPath(system.At("Program Files"), apps));
        Assert.Null(system.Engine.FromPath(system.Make("Tools/Empty"), apps));
        var entry = await system.Engine.CleanAsync(portable, system.Leftovers(portable), true, apps);
        Assert.False(File.Exists(program));
        await system.Engine.UndoAsync(entry);
        Assert.True(File.Exists(program));
    }

    [Fact]
    public void KnowsWhatIsRunning()
    {
        using var system = new StandIn(SystemKind.Windows);
        var app = system.Program("Inkwell", "Inkwell Labs");
        system.Running.Add(new RunningProgram(1, "Inkwell", Path.Combine(app.Location!, "Inkwell.exe")));
        system.Running.Add(new RunningProgram(2, "Other", system.At("Program Files/Inkwell2/x.exe")));
        Assert.Equal(1, Assert.Single(system.Engine.Running(app)).ProcessId);
    }

    [Fact]
    public void SurvivesABrokenHistory()
    {
        using var system = new StandIn(SystemKind.Windows);
        system.Write("home/me/AppData/Local/OddUninstaller/History/broken.json", "{ half");
        system.Write("home/me/AppData/Local/OddUninstaller/History/empty.json", "");
        Assert.Empty(system.Engine.History.Load());
        Assert.Throws<ArgumentException>(() => system.Engine.History.Save(new HistoryEntry { Id = "../../x", AppName = "x" }));
    }
}
