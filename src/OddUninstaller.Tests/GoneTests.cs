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
        system.Commands.Answering = (command, words) => command != "mdfind" ? null : words[0].Contains("elsewhere", StringComparison.Ordinal) ? "/Users/me/Tools/Tool.app\n" : "\n";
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
        system.Registry.Add(app.RegistryKey!, ("ModifyPath", $"\"{app.Location}\\uninstall.exe\" /change"), ("URLInfoAbout", "https://inkwell.example"));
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
