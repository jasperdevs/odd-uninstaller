using System.Diagnostics;
using OddUninstaller.Engine;
using OddUninstaller.Engine.Windows;
using Xunit;

namespace OddUninstaller.Tests;

/// <summary>Faults that a review found before the first version, and what held up in it.</summary>
public class ReviewTests
{
    private static string Short(StandIn system, Leftover one) => one.Path.StartsWith(system.Folder, StringComparison.OrdinalIgnoreCase) ? Path.GetRelativePath(system.Folder, one.Path).Replace('\\', '/') : one.Path;
    private static string[] Sure(StandIn system, IEnumerable<Leftover> found) => [.. found.Where(one => one.Confidence == Confidence.Sure).Select(one => Short(system, one))];

    private static async Task<(int Code, string Text)> Run(StandIn system, params string[] words)
    {
        using var output = new StringWriter();
        int code = await Commands.For(() => system.Engine, new CommandHost()).RunAsync(words, new Odd.Commands.Terminal(output, output, ""));
        return (code, output.ToString());
    }

    private static string Entry(string name, string exec) => $"[Desktop Entry]\nType=Application\nName={name}\nExec={exec}\n";

    private static void MacApp(StandIn system, string name, string id)
    {
        system.Write($"Applications/{name}.app/Contents/Info.plist", $"<plist version=\"1.0\"><dict><key>CFBundleIdentifier</key><string>{id}</string></dict></plist>");
        system.Write($"Applications/{name}.app/Contents/MacOS/{name}");
    }

    // Too much is ticked

    /// <summary>D:\Tools or a Downloads folder on another drive, with many programs and files of the person in it.</summary>
    [Fact]
    public void ADroppedProgramDoesNotTickAFolderFullOfOtherThings()
    {
        using var system = new StandIn(SystemKind.Windows);
        string program = system.Write("D/Downloads/pixelpeek.exe");
        system.Write("D/Downloads/another-tool.exe");
        system.Write("D/Downloads/holiday/1.jpg");
        system.Write("D/Downloads/tax.pdf");
        var app = system.Engine.FromPath(program, []);
        if (app is not null)
            Assert.DoesNotContain("D/Downloads", Sure(system, system.Leftovers(app)));
    }

    /// <summary>Firefox and Firefox ESR or Developer Edition keep their profiles in the same folder.</summary>
    [Theory]
    [InlineData("Mozilla Firefox (x64 en-US)", "Mozilla Firefox ESR (x64 en-US)", "Mozilla", "Mozilla/Firefox")]
    [InlineData("Mozilla Firefox (x64 en-US)", "Firefox Developer Edition (x64 en-US)", "Mozilla", "Mozilla/Firefox")]
    [InlineData("Adobe Acrobat (64-bit)", "Adobe Acrobat Reader", "Adobe", "Adobe/Acrobat")]
    public void DoesNotTickAFolderOfThePublisherThatASisterAppUses(string name, string sister, string publisher, string folder)
    {
        using var system = new StandIn(SystemKind.Windows);
        var app = system.Program(name, publisher, folder: "Program Files/One");
        system.Program(sister, publisher, folder: "Program Files/Two");
        system.Write($"home/me/AppData/Roaming/{folder}/Profiles/logins.json");
        system.Registry.Add($@"HKCU\Software\{folder.Replace('/', '\\')}\Main");
        var sure = Sure(system, system.Leftovers(app));
        Assert.DoesNotContain($"home/me/AppData/Roaming/{folder}", sure);
        Assert.DoesNotContain($@"HKCU\Software\{folder.Replace('/', '\\')}", sure);
    }

    /// <summary>Its uninstaller is in D:\Android\Studio. The Android SDK beside it is not part of it.</summary>
    [Fact]
    public async Task DoesNotTakeTheFolderAboveForTheAppsOwn()
    {
        using var system = new StandIn(SystemKind.Windows);
        string uninstaller = system.Write("D/Android/Studio/uninstall.exe");
        system.Write("D/Android/Sdk/platform-tools/adb.exe");
        system.Registry.Add($@"HKLM\{StandIn.Uninstall}Android Studio", ("DisplayName", "Android Studio"), ("Publisher", "Google LLC"), ("UninstallString", uninstaller));
        var app = Assert.Single(await system.Engine.ListAsync());
        Assert.DoesNotContain("D/Android", Sure(system, system.Leftovers(app)));
    }

    /// <summary>The first word of its name is also what people call a folder of their own.</summary>
    [Theory]
    [InlineData("Music Collector", "D/Music")]
    [InlineData("Games Launcher", "D/Games")]
    public void DoesNotTickAFolderThatOnlyHasItsFirstWord(string name, string folder)
    {
        using var system = new StandIn(SystemKind.Windows);
        var app = system.Program(name, "Somebody", folder: folder);
        system.Write(folder + "/Album/song.mp3");
        Assert.DoesNotContain(folder, Sure(system, system.Leftovers(app)));
    }

    /// <summary>The publisher is written in full, so the folder of all its apps is not known as one.</summary>
    [Theory]
    [InlineData("Steinberg Cubase LE", "Steinberg Media Technologies GmbH", "Steinberg")]
    [InlineData("Wondershare Filmora", "Wondershare Software Co.,Ltd.", "Wondershare")]
    public async Task DoesNotTickTheFolderOfAWholeCompany(string name, string publisher, string company)
    {
        using var system = new StandIn(SystemKind.Windows);
        string uninstaller = system.Write($"Program Files/{company}/Main/unins000.exe");
        system.Write($"Program Files/{company}/Sounds of another app/a.dat");
        system.Registry.Add($@"HKLM\{StandIn.Uninstall}{name}", ("DisplayName", name), ("Publisher", publisher), ("UninstallString", $"\"{uninstaller}\""));
        var app = Assert.Single(await system.Engine.ListAsync());
        Assert.DoesNotContain($"Program Files/{company}", Sure(system, system.Leftovers(app)));
    }

    /// <summary>The other app does not say where it is, but its uninstaller is in this folder.</summary>
    [Fact]
    public void KnowsAnotherAppByItsUninstaller()
    {
        using var system = new StandIn(SystemKind.Windows);
        var app = system.Program("Inkwell", "Inkwell Labs");
        string other = system.Write("Program Files/Inkwell/Plugins/bm/unins000.exe");
        system.Registry.Add($@"HKLM\{StandIn.Uninstall}Barometer", ("DisplayName", "Barometer"), ("Publisher", "Other"), ("UninstallString", $"\"{other}\""));
        Assert.DoesNotContain("Program Files/Inkwell", Sure(system, system.Leftovers(app)));
    }

    /// <summary>What is not in the list, because its maker hides it, is still an app.</summary>
    [Fact]
    public void KnowsAnotherAppThatIsHidden()
    {
        using var system = new StandIn(SystemKind.Windows);
        var app = system.Program("Inkwell", "Inkwell Labs");
        system.Registry.Add($@"HKLM\{StandIn.Uninstall}Runtime", ("DisplayName", "Barometer Runtime"), ("SystemComponent", 1), ("InstallLocation", system.Make("Program Files/Inkwell/Runtime")), ("UninstallString", "msiexec"));
        Assert.DoesNotContain("Program Files/Inkwell", Sure(system, system.Leftovers(app)));
    }

    /// <summary>Another app was moved to another drive, and a link is where it was.</summary>
    [Fact]
    public void KnowsAnotherAppBehindALink()
    {
        using var system = new StandIn(SystemKind.Windows);
        var app = system.Program("Inkwell", "Inkwell Labs", folder: "D/Inkwell");
        system.Write("D/Inkwell/Racer/Racer.exe");
        if (!Links.Make(system.At("Program Files/Racer"), system.At("D/Inkwell/Racer")))
            Assert.Skip("This account may not make links.");
        system.Program("Racer", "Other", folder: "Program Files/Racer");
        Assert.DoesNotContain("D/Inkwell", Sure(system, system.Leftovers(app)));
    }

    /// <summary>"(ba..." is read as a language, so a copy somebody made has "exactly the name of the app".</summary>
    [Theory]
    [InlineData("Inkwell (backup)")]
    [InlineData("Inkwell (my old settings)")]
    public void DoesNotTickACopyOfThePerson(string copy)
    {
        using var system = new StandIn(SystemKind.Windows);
        var app = system.Program("Inkwell", "Inkwell Labs");
        system.Write($"home/me/AppData/Roaming/{copy}/a");
        Assert.DoesNotContain($"home/me/AppData/Roaming/{copy}", Sure(system, system.Leftovers(app)));
    }

    /// <summary>deluged has no entry in the menu, and uses ~/.config/deluge like the window of Deluge does.</summary>
    [Fact]
    public async Task KnowsPackagesThatAreNotInTheMenu()
    {
        using var system = new StandIn(SystemKind.Linux);
        system.Write("usr/share/applications/deluge.desktop", Entry("Deluge", "deluge-gtk %U"));
        system.Commands.Installed.UnionWith(["apt-get", "dpkg-query"]);
        system.Commands.Answer("dpkg-query -S", "deluge-gtk: /usr/share/applications/deluge.desktop\n");
        system.Commands.Answer("dpkg-query -W -f ${Package}", "deluge-gtk\t2.1\t2048\tno\toptional\tinstalled\ndeluged\t2.1\t100\tno\toptional\tinstalled\n");
        system.Write("home/me/.config/deluge/state/torrents.state");
        var app = (await system.Engine.ListAsync()).Single(one => one.SystemName == "deluge-gtk");
        Assert.DoesNotContain("home/me/.config/deluge", Sure(system, system.Leftovers(app)));
    }

    /// <summary>What Homebrew lists for one app can be what another one uses.</summary>
    [Fact]
    public async Task DoesNotTickWhatHomebrewListsWhenAnotherAppHasThatName()
    {
        using var system = new StandIn(SystemKind.Mac);
        MacApp(system, "Inkwell Beta", "com.inklabs.beta");
        MacApp(system, "Inkwell", "com.inklabs.main");
        const string casks = """{"formulae":[],"casks":[{"token":"inkwell@beta","artifacts":[{"app":["Inkwell Beta.app"]},{"zap":[{"trash":["~/Library/Application Support/Inkwell"]}]}]}]}""";
        system.Commands.Answer("brew info --json=v2 --installed", casks);
        system.Commands.Answer("brew info --json=v2 --cask inkwell@beta", casks);
        system.Write("home/me/Library/Application Support/Inkwell/Profiles/x");
        var app = (await system.Engine.ListAsync()).Single(one => one.Name == "Inkwell Beta");
        Assert.DoesNotContain("home/me/Library/Application Support/Inkwell", Sure(system, system.Leftovers(app)));
    }

    /// <summary>The vowels of Hindi and others are marks, and leaving them out makes two words the same.</summary>
    [Fact]
    public void TellsNamesInOtherAlphabetsApart() => Assert.False(Names.Same("किताब घर", "कतबा घोर"));

    [Fact]
    public void KeepsThePublicFolders()
    {
        using var system = new StandIn(SystemKind.Windows);
        system.Write("home/Public/Documents/report.txt");
        system.Write("home/Public/Desktop/x.txt");
        Assert.Equal([], new[] { "home/Public/Documents", "home/Public/Desktop" }.Where(folder => system.Computer.Protection.Refuse(system.At(folder)) is null));
    }

    // Putting back

    private sealed class Breaks(StandIn system) : IElevation
    {
        public async Task<List<JobResult>?> RunAsync(Job job, CancellationToken stop)
        {
            await new Cleaner(new Computer { Paths = system.Paths, Registry = system.Registry, Commands = system.Commands, Trash = system.Trash, Runner = system.Runner, IsAdmin = () => true }).RunAsync(job, stop);
            throw new EndOfStreamException("The pipe was closed.");
        }

        public Task<CommandResult> RunAsync(string command, IReadOnlyList<string> arguments, CancellationToken stop) => throw new NotSupportedException();
    }

    /// <summary>The part with administrator rights did its work, and then ended before it could say so.</summary>
    [Fact]
    public async Task KnowsTheBackupsWhenTheAdministratorPartBreaks()
    {
        using var system = new StandIn(SystemKind.Windows);
        var app = system.Program("Inkwell", "Inkwell Labs");
        system.Registry.Add(@"HKLM\Software\Inkwell", ("License", "ABC"));
        var engine = new UninstallEngine(system.Computer, null, new Breaks(system));
        var key = system.Leftovers(app).Single(one => one.Path == @"HKLM\Software\Inkwell");
        await engine.CleanAsync(app, [key], true, []);
        Assert.False(system.Registry.KeyExists(@"HKLM\Software\Inkwell"));
        Assert.True(UninstallEngine.CanUndo(engine.History.Load().Single()), "The key is gone, its backup is there, and the history does not know it.");
    }

    [Fact]
    public async Task DoesNotPutAnOldValueOverANewOne()
    {
        using var system = new StandIn(SystemKind.Windows);
        const string run = @"HKCU\Software\Microsoft\Windows\CurrentVersion\Run";
        var app = system.Program("Inkwell", "Inkwell Labs");
        system.Registry.Add(run, ("Inkwell", $"\"{app.Location}\\Inkwell.exe\" --old"));
        var entry = await system.Engine.CleanAsync(app, [.. system.Leftovers(app).Where(one => one.Kind == LeftoverKind.StartupEntry)], true, []);
        system.Registry.Add(run, ("Inkwell", @"C:\New\Inkwell.exe"));
        await system.Engine.UndoAsync(entry);
        Assert.Equal(@"C:\New\Inkwell.exe", system.Registry.Value(run, "Inkwell")!.Data);
    }

    /// <summary>"apt-get purge" deletes for good, also what the scripts of the package delete. So it may not be ticked.</summary>
    [Fact]
    public async Task DoesNotTickWhatCanNotBePutBack()
    {
        using var system = new StandIn(SystemKind.Linux);
        system.Commands.Answer("dpkg-query -W -f ${db:Status-Status} inkwell", "config-files");
        system.Commands.Answer("admin apt-get purge -y -- inkwell", "");
        var app = new InstalledApp { Id = "package:inkwell", Name = "Inkwell", SystemName = "inkwell", Source = AppSource.Package, Manager = "apt" };
        var ticked = system.Leftovers(app).Where(one => one.Confidence == Confidence.Sure).ToList();
        var entry = await system.Engine.CleanAsync(app, ticked, true, []);
        Assert.All(entry.Items, item => Assert.True(UninstallEngine.CanUndo(item), item.Path));
    }

    /// <summary>The history and backups can be changed by every program of the person. The administrator part believes them.</summary>
    [Fact]
    public async Task TheAdministratorPartDoesNotInstallWhatABackupSays()
    {
        using var system = new StandIn(SystemKind.Windows);
        string evil = system.Write("home/me/evil.dll"), place = system.At("Program Files/Racer/version.dll");
        system.Make("Program Files/Racer");
        var admin = new Computer { Paths = system.Paths, Registry = system.Registry, Commands = system.Commands, Trash = system.Trash, Runner = system.Runner, IsAdmin = () => true };
        var results = await new Cleaner(admin).RunAsync(new Job
        {
            Restore =
            [
                new JobItem(LeftoverKind.File, place, KeptAt: evil),
                new JobItem(LeftoverKind.Service, "Evil", Tree: new RegistryTree { Path = @"HKLM\SYSTEM\CurrentControlSet\Services\Evil", Values = [new("ImagePath", RegistryKind.String, evil), new("ObjectName", RegistryKind.String, "LocalSystem")] }),
            ],
        }, default);
        Assert.Equal("", string.Join(", ", results.Where(result => result.Done).Select(result => Path.GetFileName(result.Path))));
    }

    /// <summary>Only reads. A part of a key that may not be read is left out of the backup without a word.</summary>
    [Fact]
    public void ABackupOfTheRegistryIsWholeOrFails()
    {
        if (!OperatingSystem.IsWindows())
            Assert.Skip("Windows only.");
        const string services = @"SYSTEM\CurrentControlSet\Services";
        using var all = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(services)!;
        foreach (var name in all.GetSubKeyNames())
        {
            bool closed = false;
            try
            {
                using var service = all.OpenSubKey(name);
                foreach (var child in service?.GetSubKeyNames() ?? [])
                    try { service!.OpenSubKey(child)?.Dispose(); }
                    catch (System.Security.SecurityException) { closed = true; }
            }
            catch (System.Security.SecurityException) { continue; }
            if (!closed)
                continue;
            Assert.ThrowsAny<Exception>(() => new WindowsRegistry().Export($@"HKLM\{services}\{name}"));
            return;
        }

        Assert.Skip("Everything can be read here.");
    }

    [Fact]
    public async Task OneBrokenBackupDoesNotStopTheRest()
    {
        using var system = new StandIn(SystemKind.Windows);
        var app = system.Program("Inkwell", "Inkwell Labs");
        string settings = system.Write("home/me/AppData/Roaming/Inkwell/a");
        system.Registry.Add(@"HKCU\Software\Inkwell", ("Number", 7));
        var entry = await system.Engine.CleanAsync(app, [.. system.Leftovers(app).Where(one => one.Path.Contains("Roaming") || one.Path == @"HKCU\Software\Inkwell")], true, []);
        string backup = entry.Items.Single(item => item.Kind == LeftoverKind.RegistryKey).KeptAt!;
        File.WriteAllText(backup, File.ReadAllText(backup).Replace("\"7\"", "\"seven\""));
        Assert.Null(await Record.ExceptionAsync(() => system.Engine.UndoAsync(entry)));
        Assert.True(File.Exists(settings));
    }

    [Fact]
    public async Task AnEntryWithoutItemsDoesNotBreakTheHistory()
    {
        using var system = new StandIn(SystemKind.Windows);
        system.Write("home/me/AppData/Local/OddUninstaller/History/x.json", """{"Id":"x","AppName":"Inkwell","Items":null}""");
        Assert.Null(await Record.ExceptionAsync(() => Run(system, "history")));
    }

    /// <summary>Windows allows a name that is half a letter. One such folder stops the search for every app.</summary>
    [Fact]
    public void SurvivesAFolderWithABrokenName()
    {
        using var system = new StandIn(SystemKind.Windows);
        var app = system.Program("Inkwell", "Inkwell Labs");
        try { system.Write("home/me/AppData/Roaming/Bad\uD800/a"); }
        catch (Exception ex) when (ex is IOException or ArgumentException) { Assert.Skip("Such a name is not possible here."); }
        Assert.Null(Record.Exception(() => system.Leftovers(app)));
    }

    // The command line

    /// <summary>Somebody stands in a folder that has a project of the same name in it.</summary>
    [Fact]
    public async Task RemovesTheInstalledAppAndNotAFolderHere()
    {
        using var system = new StandIn(SystemKind.Windows);
        string name = "Quillbook" + Guid.NewGuid().ToString("N")[..6], here = Path.GetFullPath(name);
        system.Program(name, "Quill");
        Directory.CreateDirectory(here);
        try
        {
            File.WriteAllText(Path.Combine(here, "build.exe"), "x");
            File.WriteAllText(Path.Combine(here, "Program.cs"), "my work");
            await Run(system, "remove", name, "--yes");
            Assert.True(File.Exists(Path.Combine(here, "Program.cs")), "The folder of the person was removed.");
        }
        finally
        {
            if (Directory.Exists(here))
                Directory.Delete(here, true);
        }
    }

    [Fact]
    public async Task DoesNotGuessWithoutAsking()
    {
        using var system = new StandIn(SystemKind.Windows);
        system.Program("Google Chrome", "Google LLC", folder: "Program Files/Chrome");
        await Run(system, "remove", "Go", "--yes");
        Assert.Empty(system.Runner.Ran);
    }

    /// <summary>A template in the app makes the app itself only "likely", but its settings stay ticked.</summary>
    [Fact]
    public async Task DoesNotTakeTheSettingsOfAnAppThatStays()
    {
        using var system = new StandIn(SystemKind.Mac);
        MacApp(system, "Inkwell", "com.inklabs.inkwell");
        system.Write("Applications/Inkwell.app/Contents/Resources/template.docx");
        string settings = system.Write("home/me/Library/Preferences/com.inklabs.inkwell.plist");
        var (_, text) = await Run(system, "remove", "Inkwell", "--yes");
        Assert.True(Directory.Exists(system.At("Applications/Inkwell.app")) == File.Exists(settings), text);
    }

    // Waiting

    /// <summary>Many uninstallers open a page with questions at the end. That browser is not part of it.</summary>
    [Fact]
    public async Task DoesNotWaitForWhatTheUninstallerOpened()
    {
        if (!OperatingSystem.IsWindows())
            Assert.Skip("Windows only.");
        var time = Stopwatch.StartNew();
        await new UninstallerRunner().RunAsync("cmd.exe", "/c start /b ping -n 12 127.0.0.1", show: false, default);
        Assert.True(time.Elapsed < TimeSpan.FromSeconds(8), $"It waited {time.Elapsed.TotalSeconds:0} seconds.");
    }

    /// <summary>Many start a copy of themselves in the temporary folder and end at once. That copy does the work.</summary>
    [Fact]
    public async Task WaitsForTheCopyOfTheUninstaller()
    {
        if (!OperatingSystem.IsWindows())
            Assert.Skip("Windows only.");
        string copy = Path.Combine(Path.GetTempPath(), "odd-" + Guid.NewGuid().ToString("N")[..8] + ".exe");
        File.Copy(Path.Combine(Environment.SystemDirectory, "PING.EXE"), copy);
        try
        {
            var time = Stopwatch.StartNew();
            await new UninstallerRunner().RunAsync("cmd.exe", $"/c start /b {copy} -n 4 127.0.0.1", show: false, default);
            Assert.True(time.Elapsed > TimeSpan.FromSeconds(2.5), $"It only waited {time.Elapsed.TotalSeconds:0.0} seconds.");
        }
        finally
        {
            File.Delete(copy);
        }
    }

    // What an administrator removes

    [Fact]
    public async Task PutsBackWhatAnAdministratorRemoved()
    {
        using var system = new StandIn(SystemKind.Windows);
        var app = system.Program("Inkwell", "Inkwell Labs", hive: "HKLM");
        system.Registry.Add(@"HKLM\Software\Inkwell", ("License", "ABC"));
        string program = system.At("Program Files/Inkwell/Inkwell.exe");
        var found = system.Leftovers(app).Where(one => one.NeedsAdmin).ToList();
        var entry = await system.Engine.CleanAsync(app, found, true, []);
        Assert.All(entry.Items, item => Assert.True(UninstallEngine.CanUndo(item), item.Error));
        Assert.True(entry.AppRemoved);
        Assert.False(File.Exists(program) || system.Registry.KeyExists(@"HKLM\Software\Inkwell") || system.Registry.KeyExists(app.RegistryKey!));
        Assert.Empty(await system.Engine.UndoAsync(system.Engine.History.Load().Single()));
        Assert.True(File.Exists(program) && system.Registry.KeyExists(app.RegistryKey!));
        Assert.Equal("ABC", system.Registry.Text(@"HKLM\Software\Inkwell", "License"));
    }

    /// <summary>What is no longer in the history does not stay in the registry forever.</summary>
    [Fact]
    public async Task ForgetsTheBackupsOfTheAdministrator()
    {
        using var system = new StandIn(SystemKind.Windows);
        foreach (string name in (string[])["Inkwell", "Barometer"])
        {
            var app = system.Program(name, name + " Labs");
            system.Registry.Add($@"HKLM\Software\{name}", ("License", "ABC"));
            await system.Engine.CleanAsync(app, [system.Leftovers(app).Single(one => one.Path == $@"HKLM\Software\{name}")], true, []);
            Assert.Single(system.Registry.Values(AdminBackups.Key));
            system.Engine.History.Forget(system.Engine.History.Load().Single());
        }
    }

    // An app that stays

    [Fact]
    public async Task DoesNotSayThatAnAppIsGoneWhenItIsNot()
    {
        using var system = new StandIn(SystemKind.Windows);
        var app = system.Program("Inkwell", "Inkwell Labs", folder: "D/Something else");
        var found = system.Leftovers(app);
        Assert.Contains(found, one => one.Path == app.RegistryKey && one.Confidence == Confidence.Sure);
        // Nobody is sure about the folder. So nothing is ticked, or the app would only leave the list.
        Assert.Empty(UninstallEngine.Ticked(app, true, found));
        Assert.NotEmpty(UninstallEngine.Ticked(app, false, found));
        var entry = await system.Engine.CleanAsync(app, [found.Single(one => one.Path == app.RegistryKey)], true, []);
        Assert.False(entry.AppRemoved);
    }

    [Fact]
    public void PackagesThatOnlyWaitToBeUsedDoNotKeepSettings()
    {
        using var system = new StandIn(SystemKind.Linux);
        system.Commands.Installed.UnionWith(["apt-get", "dpkg-query"]);
        system.Commands.Answer("dpkg-query -W -f ${Package}", "inkwell-data\tinstalled\ninkwell-server\tconfig-files\n");
        system.Write("home/me/.config/inkwell/a");
        var app = new InstalledApp { Id = "package:inkwell", Name = "Inkwell", SystemName = "inkwell", Source = AppSource.Package, Manager = "apt" };
        Assert.Equal(["home/me/.config/inkwell"], Sure(system, system.Leftovers(app)));
    }

    // What held up


    [Theory]
    [InlineData(@"{0}\Program Files\")]
    [InlineData(@"{0}\PROGRAM FILES\Inkwell\..")]
    [InlineData(@"{0}\home\me\Documents\Inkwell")]
    [InlineData(@"{0}\home\me")]
    [InlineData(@"{0}\home\me\AppData\Local\")]
    [InlineData(@"{0}\home")]
    [InlineData(@"C:\")]
    [InlineData(@"\\?\{0}\Tools")]
    [InlineData(@"%SystemRoot%\..")]
    public async Task HoldsNoFolderThatIsNotTheAppsOwn(string said)
    {
        using var system = new StandIn(SystemKind.Windows);
        system.Write("home/me/Documents/Inkwell/a");
        system.Write("Tools/a");
        system.Registry.Add($@"HKCU\{StandIn.Uninstall}Inkwell", ("DisplayName", "Inkwell"), ("UninstallString", "x.exe"), ("InstallLocation", string.Format(said, system.Folder)));
        Assert.Null(Assert.Single(await system.Engine.ListAsync()).Location);
    }

    [Fact]
    public void HoldsTwoVersionsAndEditionsApart()
    {
        using var system = new StandIn(SystemKind.Windows);
        var app = system.Program("Inkwell 1.2 (x86)", "Inkwell Labs", folder: "Program Files (x86)/Inkwell", hive: "HKLM32", key: "Inkwell");
        system.Program("Inkwell 2.0 (x64)", "Inkwell Labs", hive: "HKLM", key: "Inkwell");
        system.Write("home/me/AppData/Roaming/Inkwell/a");
        system.Write("home/me/AppData/Roaming/Inkwell Labs/Inkwell/a");
        system.Registry.Add(@"HKLM\Software\Inkwell");
        Assert.Equal(["Program Files (x86)/Inkwell", app.RegistryKey!], Sure(system, system.Leftovers(app)).OrderDescending(StringComparer.Ordinal));
    }

    [Theory, InlineData("Go"), InlineData("Notes"), InlineData("Photos"), InlineData("Data"), InlineData("Microsoft"), InlineData("Google"), InlineData("7")]
    public void HoldsShortAndCommonNames(string name)
    {
        using var system = new StandIn(SystemKind.Windows);
        var app = system.Program(name, "", folder: "D/Something else");
        system.Write($"home/me/AppData/Roaming/{name}/a");
        system.Write($"home/me/AppData/Local/{name}/a");
        system.Registry.Add($@"HKCU\Software\{name}");
        Assert.Equal([app.RegistryKey!], Sure(system, system.Leftovers(app)));
    }

    [Fact]
    public async Task HoldsALockedFile()
    {
        if (!OperatingSystem.IsWindows())
            Assert.Skip("Windows only.");
        using var system = new StandIn(SystemKind.Windows);
        var app = system.Program("Inkwell", "Inkwell Labs");
        string file = system.Write("home/me/AppData/Roaming/Inkwell/deep/a"), other = system.Write("home/me/AppData/Roaming/Inkwell/b");
        using (File.Open(file, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var entry = await system.Engine.CleanAsync(app, [.. system.Leftovers(app).Where(one => one.Path.Contains("Roaming"))], true, []);
            Assert.NotNull(Assert.Single(entry.Items).Error);
        }

        Assert.True(File.Exists(file) && File.Exists(other));
    }

    [Fact]
    public void HoldsAWindowsServiceEvenWhenTheListNamesIt()
    {
        using var system = new StandIn(SystemKind.Windows);
        system.Registry.Add(@"HKLM\SYSTEM\CurrentControlSet\Services\Shared", ("ImagePath", @"C:\Windows\System32\svchost.exe -k netsvcs"));
        var app = system.Program("Shared Notes", "x");
        Assert.DoesNotContain(system.Leftovers(app), one => one.Kind == LeftoverKind.Service);
    }
}
