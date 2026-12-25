using OddUninstaller.Engine;
using Xunit;

namespace OddUninstaller.Tests;

/// <summary>What is left of apps that are not there any more, and what is known about those that are.</summary>
public class GoneTests
{
    private const string Run = @"HKCU\Software\Microsoft\Windows\CurrentVersion\Run";

    private static async Task<IReadOnlyList<(InstalledApp App, IReadOnlyList<Leftover> Leftovers)>> Find(StandIn system) => await system.Engine.FindGoneAsync(await system.Engine.ListAsync());

    /// <summary>Somebody deleted the folder of Inkwell. Its entry, shortcut and startup entry are still there.</summary>
    private static StandIn Deleted()
    {
        var system = new StandIn(SystemKind.Windows);
        var app = system.Program("Inkwell", "Inkwell Labs");
        string program = Path.Combine(app.Location!, "Inkwell.exe");
        system.WriteShortcut("home/me/Desktop/Inkwell.lnk", program);
        system.Registry.Add(Run, ("Inkwell", $"\"{program}\" --hidden"));
        system.Write("home/me/AppData/Roaming/Inkwell/settings.json", "mine");
        system.Program("Kiln Editor", "Potter");
        system.WriteShortcut("home/me/Desktop/Kiln.lnk", system.At("Program Files/Kiln Editor/KilnEditor.exe"));
        Directory.Delete(app.Location!, true);
        return system;
    }

    [Fact]
    public async Task FindsWhatADeletedFolderLeft()
    {
        using var system = Deleted();
        var (app, found) = Assert.Single(await Find(system));
        Assert.Equal(("Inkwell", AppSource.Gone), (app.Name, app.Source));
        // What leads to the folder is dead. The settings could still be used by a copy somewhere else.
        Assert.Equal([LeftoverKind.Shortcut, LeftoverKind.RegistryKey, LeftoverKind.StartupEntry], found.Where(one => one.Confidence == Confidence.Sure).Select(one => one.Kind).Order());
        Assert.Equal((LeftoverKind.Folder, Confidence.Likely), Assert.Single(found, one => one.Confidence != Confidence.Sure) is var folder ? (folder.Kind, folder.Confidence) : default);
    }

    [Fact]
    public async Task CleansItUpAndPutsItBack()
    {
        using var system = Deleted();
        var installed = await system.Engine.ListAsync();
        var (app, found) = Assert.Single(await system.Engine.FindGoneAsync(installed));
        var chosen = UninstallEngine.Ticked(app, false, found);
        Assert.Equal(3, chosen.Count);
        var entry = await system.Engine.CleanAsync(app, chosen, true, installed);
        Assert.True(entry.AppRemoved);
        Assert.All(entry.Items, item => Assert.Null(item.Error));
        Assert.DoesNotContain(await system.Engine.ListAsync(), one => one.Name == "Inkwell");
        Assert.Empty(await Find(system));
        Assert.True(File.Exists(system.At("home/me/AppData/Roaming/Inkwell/settings.json")));
        Assert.Empty(await system.Engine.UndoAsync(entry));
        Assert.True(File.Exists(system.At("home/me/Desktop/Inkwell.lnk")));
        Assert.Contains(await system.Engine.ListAsync(), one => one.Name == "Inkwell");
    }

    [Fact]
    public async Task ADriveThatIsNotThereSaysNothing()
    {
        using var system = new StandIn(SystemKind.Windows);
        string free = Enumerable.Range('D', 23).Select(letter => (char)letter + @":\").FirstOrDefault(drive => !Directory.Exists(drive)) ?? @"Q:\";
        system.WriteShortcut("home/me/Desktop/Game.lnk", free + @"Games\Driftwood\Driftwood.exe");
        system.WriteShortcut("home/me/Desktop/Share.lnk", @"\\server\share\tool\tool.exe");
        // Its folder is there, so somebody is only updating it.
        system.Make("Program Files/Sundial");
        system.WriteShortcut("home/me/Desktop/Sundial.lnk", system.At("Program Files/Sundial/Sundial.exe"));
        system.Registry.Add(Run, ("Broken", ""), ("Words", "rundll32 something"));
        Assert.Empty(await Find(system));
    }

    [Fact]
    public async Task AnInstallerThatWasCleanedUpIsNotTheApp()
    {
        using var system = new StandIn(SystemKind.Windows);
        const string uninstall = @"HKLM\Software\Microsoft\Windows\CurrentVersion\Uninstall\";
        system.Make("ProgramData");
        system.Make("Program Files");
        // Many installers keep a copy there, and tools that free space delete it. The app works on.
        system.Registry.Add(uninstall + "{1}", ("DisplayName", "Quillstone"), ("UninstallString", $"\"{system.At("ProgramData/Package Cache/{1}/setup.exe")}\" /uninstall"));
        // Its icon is still there, or the folder it names.
        system.Write("Program Files/Glaze/Glaze.exe");
        system.Registry.Add(uninstall + "Glaze", ("DisplayName", "Glaze"), ("DisplayIcon", system.At("Program Files/Glaze/Glaze.exe") + ",0"), ("UninstallString", $"\"{system.At("ProgramData/Glaze/unins.exe")}\""));
        // This one was really in the folder that is gone.
        system.Registry.Add(uninstall + "Wren", ("DisplayName", "Wren Chat"), ("UninstallString", $"\"{system.At("Program Files/Wren Chat/unins.exe")}\""));
        Assert.Equal("Wren Chat", Assert.Single(await Find(system)).App.Name);
    }

    [Fact]
    public async Task AnAppThatIsBackKeepsEverything()
    {
        using var system = Deleted();
        var installed = await system.Engine.ListAsync();
        var (app, found) = Assert.Single(await system.Engine.FindGoneAsync(installed));
        // Its update was only slow.
        system.Make("Program Files/Inkwell");
        var entry = await system.Engine.CleanAsync(app, UninstallEngine.Ticked(app, false, found), true, installed);
        Assert.All(entry.Items, item => Assert.Equal("The app is there again.", item.Error));
        Assert.True(File.Exists(system.At("home/me/Desktop/Inkwell.lnk")));
        Assert.Contains(system.Registry.Values(Run), value => value.Name == "Inkwell");
    }

    [Fact]
    public async Task KindsOfFilesOfWindowsAndOfOthersStay()
    {
        using var system = Deleted();
        string program = system.At("Program Files/Inkwell/Inkwell.exe"), other = system.At("Program Files/Kiln Editor/KilnEditor.exe");
        system.Registry.Add(@"HKCU\Software\Classes\Ink.Page\shell\open\command", ("", $"\"{program}\" \"%1\""));
        system.Registry.Add(@"HKLM\Software\Classes\txtfile\shell\open\command", ("", $"\"{program}\" \"%1\""));
        system.Registry.Add(@"HKLM\Software\Classes\Shared.Page\shell\open\command", ("", $"\"{program}\" \"%1\""));
        system.Registry.Add(@"HKLM\Software\Classes\Shared.Page\shell\print\command", ("", $"\"{other}\" \"%1\""));
        var found = Assert.Single(await Find(system)).Leftovers;
        Assert.Equal([@"HKCU\Software\Classes\Ink.Page"], found.Where(one => one.Path.Contains("Classes", StringComparison.Ordinal)).Select(one => one.Path));
    }

    /// <summary>The window has the same numbers, and so does the system.</summary>
    [Theory]
    [InlineData(SystemKind.Windows, 342_884_352, "327 MB")]
    [InlineData(SystemKind.Mac, 327_000_000, "327 MB")]
    [InlineData(SystemKind.Linux, 1_500_000_000, "1.5 GB")]
    [InlineData(SystemKind.Windows, 1023, "1023 B")]
    public void CountsSizesAsTheSystemDoes(SystemKind kind, long bytes, string shown) => Assert.Equal(shown, Commands.Size(bytes, kind));

    [Fact]
    public async Task ADriveThatIsNotConnectedIsNoMissingUninstaller()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows has drives.");
        using var system = new StandIn(SystemKind.Windows);
        string free = Enumerable.Range('D', 23).Select(letter => (char)letter + @":\").FirstOrDefault(drive => !Directory.Exists(drive)) ?? @"Q:\";
        system.Registry.Add(@"HKLM\Software\Microsoft\Windows\CurrentVersion\Uninstall\Driftwood", ("DisplayName", "Driftwood"), ("InstallLocation", free + "Driftwood"), ("UninstallString", $"\"{free}Driftwood\\unins.exe\""));
        var app = Assert.Single(await system.Engine.ListAsync());
        Assert.False(UninstallEngine.HasNoUninstaller(app));
        Assert.Equal("The drive it was installed on is not connected.", (await system.Engine.RemoveAsync(app, quiet: false)).Message);
        Assert.Empty(await Find(system));
    }

    [Fact]
    public async Task FindsByNameAndIsNeverSure()
    {
        using var system = new StandIn(SystemKind.Windows);
        system.Program("Kiln Editor", "Potter");
        system.Write("home/me/AppData/Roaming/Quillstone/library.db");
        system.Registry.Add(@"HKCU\Software\Quillstone", ("Theme", "dark"));
        var installed = await system.Engine.ListAsync();
        var found = (await system.Engine.FindGoneAsync("quillstone", installed))!.Value;
        Assert.Equal(2, found.Leftovers.Count);
        Assert.All(found.Leftovers, one => Assert.Equal(Confidence.Likely, one.Confidence));
        Assert.Empty(UninstallEngine.Ticked(found.App, false, found.Leftovers));
        Assert.Null(await system.Engine.FindGoneAsync("Kiln Editor", installed));
        Assert.Empty((await system.Engine.FindGoneAsync("Microsoft", installed))!.Value.Leftovers);
    }

    [Fact]
    public async Task OnAMacItAsksSpotlightAndSparesTheMaker()
    {
        using var system = new StandIn(SystemKind.Mac);
        system.Write("Applications/Kiln.app/Contents/Info.plist", """<?xml version="1.0"?><plist version="1.0"><dict><key>CFBundleIdentifier</key><string>com.potter.kiln</string></dict></plist>""");
        foreach (var id in new[] { "com.inkwelllabs.inkwell", "com.inkwelllabs.inkwell.share", "com.potter.kiln.widget", "com.potter.glaze", "com.apple.mail", "com.elsewhere.tool" })
            system.Write($"home/me/Library/Containers/{id}/Data/x");
        system.Write("home/me/Library/Caches/com.inkwelllabs.inkwell/cache.db");
        // It finds nothing at all, not even what is here. So it is not asked about the others.
        system.Commands.Answering = (command, _) => command == "mdfind" ? "" : null;
        Assert.Empty(await Find(system));
        system.Commands.Answering = (command, words) => command != "mdfind" ? null : words[0].Contains("elsewhere", StringComparison.Ordinal) ? "/Users/me/Tools/Tool.app\n" : words[0].Contains("'com.potter.kiln'", StringComparison.Ordinal) ? "/Applications/Kiln.app\n" : "\n";
        var (app, found) = Assert.Single(await Find(system));
        Assert.Equal("Inkwell", app.Name);
        Assert.Equal(3, found.Count);
        Assert.All(found, one => Assert.Equal(Confidence.Likely, one.Confidence));
        // Spotlight is off: nobody knows.
        system.Commands.Answering = null;
        Assert.Empty(await Find(system));
    }

    [Fact]
    public async Task OnLinuxItKnowsFlatpaksAndLostAppImages()
    {
        using var system = new StandIn(SystemKind.Linux);
        system.Write("home/me/.var/app/org.inkwell.Inkwell/config/x");
        system.Write("home/me/.local/share/applications/quill.desktop", $"[Desktop Entry]\nType=Application\nName=Quillstone\nExec=\"{system.At("home/me/Apps/Quillstone.AppImage").Replace('\\', '/')}\" %U\n");
        system.Make("home/me/Apps");
        // An empty folder can be where a stick was.
        Assert.Equal(Confidence.Likely, Assert.Single((await Find(system)).Single(one => one.App.Name == "Quillstone").Leftovers).Confidence);
        system.Write("home/me/Apps/Other.AppImage");
        // Without an answer from Flatpak all of its apps would look gone.
        var found = await Find(system);
        Assert.DoesNotContain(found, one => one.App.Name == "Inkwell");
        Assert.Contains(found.Single(one => one.App.Name == "Quillstone").Leftovers, one => one.Path.EndsWith("quill.desktop", StringComparison.Ordinal) && one.Confidence == Confidence.Sure);
        system.Commands.Answer("flatpak list", "org.kiln.Kiln\tKiln\t1.0\t10 MB\tuser\tflathub\n");
        Assert.Contains(await system.Engine.ListAsync(), app => app.Source == AppSource.Flatpak);
        var inkwell = (await Find(system)).Single(one => one.App.Name == "Inkwell");
        Assert.Equal(Confidence.Likely, Assert.Single(inkwell.Leftovers).Confidence);
    }

    [Fact]
    public async Task KnowsHowAnAppIsChanged()
    {
        using var system = new StandIn(SystemKind.Windows);
        var app = system.Program("Inkwell", "Inkwell Labs");
        Assert.False(UninstallEngine.CanChange(app));
        Assert.False(UninstallEngine.HasNoUninstaller(app));
        system.Registry.Add(app.RegistryKey!, ("ModifyPath", $"\"{Path.Combine(app.Location!, "uninstall.exe")}\" /change"), ("URLInfoAbout", "https://inkwell.example"));
        app = Assert.Single(await system.Engine.ListAsync());
        Assert.Equal("https://inkwell.example", app.Website);
        Assert.True((await system.Engine.ChangeAsync(app)).Removed);
        Assert.EndsWith("uninstall.exe|/change|True", Assert.Single(system.Runner.Ran), StringComparison.Ordinal);
        system.Registry.Add(app.RegistryKey!, ("NoModify", 1), ("URLInfoAbout", "javascript:alert(1)"));
        app = Assert.Single(await system.Engine.ListAsync());
        Assert.False(UninstallEngine.CanChange(app));
        Assert.Null(app.Website);
        File.Delete(Path.Combine(app.Location!, "uninstall.exe"));
        Assert.True(UninstallEngine.HasNoUninstaller(app));
    }

    [Fact]
    public void ATableIsSafeForASpreadsheet()
    {
        string table = AppTable.Csv([new InstalledApp { Id = "1", Name = "=HYPERLINK(\"x\")", Source = AppSource.Program, Publisher = "Brass, Glass & Co", SizeBytes = 12 }]);
        Assert.Equal("'=HYPERLINK", table.Split('\n')[1].Trim('"')[..11]);
        Assert.Contains("\"Brass, Glass & Co\",12,,,Program,,1", table);
    }
}
