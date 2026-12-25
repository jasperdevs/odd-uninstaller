using System.Text;
using OddUninstaller.Engine;
using OddUninstaller.Engine.Mac;
using Xunit;

namespace OddUninstaller.Tests;

public class MacTests
{
    private static void App(StandIn system, string name, string id, string folder = "Applications")
    {
        system.Write($"{folder}/{name}.app/Contents/Info.plist", $"""<?xml version="1.0"?><!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd"><plist version="1.0"><dict><key>CFBundleIdentifier</key><string>{id}</string><key>CFBundleShortVersionString</key><string>2.1</string><key>CFBundleIconFile</key><string>AppIcon</string></dict></plist>""");
        system.Write($"{folder}/{name}.app/Contents/MacOS/{name}");
    }

    [Fact]
    public async Task FindsByIdentifierAndPutsBack()
    {
        using var system = new StandIn(SystemKind.Mac);
        App(system, "Inkwell", "com.inklabs.inkwell");
        App(system, "Inkwell Beta", "com.inklabs.inkwell.beta");
        App(system, "Safari", "com.apple.Safari");
        const string library = "home/me/Library/";
        foreach (var mine in new[] { "Preferences/com.inklabs.inkwell.plist", "Caches/com.inklabs.inkwell/x", "Containers/com.inklabs.inkwell.helper/x", "Saved Application State/com.inklabs.inkwell.savedState/x", "Group Containers/AB12CD34EF.com.inklabs.inkwell/x", "HTTPStorages/com.inklabs.inkwell.binarycookies" })
            system.Write(library + mine);
        foreach (var theirs in new[] { "Preferences/com.inklabs.inkwell.beta.plist", "Preferences/com.inklabs.inkwellpro.plist", "Caches/com.inklabs/x", "Containers/com.inklabs.inkwell.beta/x", "Application Support/Inkwell Beta/x" })
            system.Write(library + theirs);
        system.Write("Library/LaunchDaemons/com.inklabs.inkwell.helper.plist");
        system.Write("Library/LaunchAgents/org.updates.plist", $"<plist><dict><key>ProgramArguments</key><array><string>{system.At("Applications/Inkwell.app/Contents/MacOS/up")}</string></array></dict></plist>");
        var apps = await system.Engine.ListAsync();
        Assert.Equal("It is part of macOS.", apps.Single(app => app.Name == "Safari").ProtectedBecause);
        var app = apps.Single(app => app.Name == "Inkwell");
        Assert.Equal("2.1", app.Version);

        Assert.True((await system.Engine.RemoveAsync(app, false)).Removed);
        var found = await system.Engine.FindLeftoversAsync(await system.Engine.RememberAsync(app), apps);
        Assert.Equal(["AB12CD34EF.com.inklabs.inkwell", "Inkwell.app", "com.inklabs.inkwell", "com.inklabs.inkwell.binarycookies", "com.inklabs.inkwell.helper", "com.inklabs.inkwell.helper.plist", "com.inklabs.inkwell.plist", "com.inklabs.inkwell.savedState", "org.updates.plist"],
            found.Select(one => Path.GetFileName(one.Path)).Order(StringComparer.Ordinal));
        Assert.All(found, one => Assert.Equal(Confidence.Sure, one.Confidence));

        var entry = await system.Engine.CleanAsync(app, found, true, apps);
        Assert.All(entry.Items, item => Assert.Null(item.Error));
        Assert.False(Directory.Exists(app.Location));
        Assert.True(File.Exists(system.At(library + "Preferences/com.inklabs.inkwell.beta.plist")));
        Assert.Empty(await system.Engine.UndoAsync(entry));
        Assert.True(File.Exists(Path.Combine(app.Location!, "Contents", "Info.plist")));
    }

    /// <summary>macOS brings some of the same tools, which use the same settings.</summary>
    [Fact]
    public async Task IsNeverSureAboutSettingsOfTheTerminal()
    {
        using var system = new StandIn(SystemKind.Mac);
        system.Write("home/me/.config/starling/config");
        system.Write("home/me/.config/starling-of-somebody-else/config");
        var tool = new InstalledApp { Id = "starling", Name = "starling", SystemName = "starling", Source = AppSource.BrewFormula };
        var found = await system.Engine.FindLeftoversAsync(await system.Engine.RememberAsync(tool), []);
        Assert.Equal([Confidence.Likely, Confidence.Unsure], found.Select(one => one.Confidence));
        Assert.EndsWith("starling", found[0].Path);
    }

    [Fact]
    public async Task UsesHomebrewsList()
    {
        using var system = new StandIn(SystemKind.Mac);
        App(system, "Inkwell", "com.inklabs.inkwell");
        const string casks = """{"formulae":[{"name":"jq","installed":[{"version":"1.7","installed_on_request":true,"time":1700000000}]},{"name":"oniguruma","installed":[{"version":"6","installed_on_request":false}]}],"casks":[{"token":"inkwell","artifacts":[{"app":["Inkwell.app"]},{"zap":[{"trash":["~/Library/Application Support/inkwell-data","~/Library/Caches/com.inklabs.inkwell*","~/Library","~/Documents/Inkwell","/etc/hosts"],"rmdir":"~/x"}]}]}]}""";
        system.Commands.Answer("brew info --json=v2 --installed", casks);
        system.Commands.Answer("brew info --json=v2 --cask inkwell", casks);
        system.Commands.Answer("brew uninstall --cask inkwell", "");
        system.Commands.Answer("brew uses --installed jq", "\n");
        system.Write("home/me/Library/Application Support/inkwell-data/x");
        system.Write("home/me/Library/Caches/com.inklabs.inkwell.two/x");
        system.Write("home/me/Documents/Inkwell/mine.txt");
        system.Write("etc/hosts");
        var apps = await system.Engine.ListAsync();
        Assert.Equal(["Inkwell", "jq"], apps.Select(app => app.Name));
        var app = apps[0];
        Assert.Equal(AppSource.BrewCask, app.Source);
        var before = await system.Engine.RememberAsync(app);
        system.Commands.Running = line => { if (line.StartsWith("brew uninstall", StringComparison.Ordinal)) Directory.Delete(app.Location!, true); };
        Assert.True((await system.Engine.RemoveAsync(app, false)).Removed);
        Assert.Equal(["com.inklabs.inkwell.two", "inkwell-data"], (await system.Engine.FindLeftoversAsync(before, apps)).Select(one => Path.GetFileName(one.Path)).Order());
        Assert.Null((await system.Engine.PlanAsync(apps[1])).Refused);
    }

    [Fact]
    public void ReadsBinaryPropertyLists()
    {
        // {"CFBundleIdentifier": "com.a.b"}
        var file = new List<byte>("bplist00"u8.ToArray());
        var offsets = new List<int>();
        void Item(params byte[] bytes) { offsets.Add(file.Count); file.AddRange(bytes); }
        Item(0xD1, 1, 2);
        Item([0x5F, 0x10, 18, .. "CFBundleIdentifier"u8]);
        Item([0x57, .. "com.a.b"u8]);
        int table = file.Count;
        file.AddRange(offsets.Select(offset => (byte)offset));
        file.AddRange([0, 0, 0, 0, 0, 0, 1, 1, 0, 0, 0, 0, 0, 0, 0, 3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, (byte)table]);
        Assert.Equal("com.a.b", PropertyList.Parse([.. file])!["CFBundleIdentifier"]);
        Assert.Null(PropertyList.Parse([.. "bplist00"u8]));
        Assert.Null(PropertyList.Parse([.. file[..20], .. Enumerable.Repeat((byte)0xFF, 40)]));
        Assert.Null(PropertyList.Parse(Encoding.UTF8.GetBytes("<plist><dict>")));
    }

    [Fact]
    public void QuotesForTheShell() => Assert.Equal(@"'it'\''s; $(rm)'", MacElevation.Quote("it's; $(rm)"));
}
