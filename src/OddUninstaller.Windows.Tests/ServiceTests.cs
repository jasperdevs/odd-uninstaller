using System.IO;
using System.Text.Json;
using OddUninstaller.Services;
using Xunit;

namespace OddUninstaller.Tests;

/// <summary>
/// Never the settings, the history and the log of the person whose computer this is. Set before any test runs: when the
/// first window did it, a test that came before it and put back what it found opened the real folder for all others.
/// </summary>
internal static class OwnFolder
{
    public static string Path { get; } = Directory.CreateTempSubdirectory("odduninstaller-look-").FullName;

    [System.Runtime.CompilerServices.ModuleInitializer]
    internal static void Use()
    {
        AppPaths.Override = Path;
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            try { Directory.Delete(Path, true); }
            catch (IOException) { }
        };
    }
}

/// <summary>Settings and updates. The version for Linux and macOS compiles this file too.</summary>
[Collection("App")]
public sealed class ServiceTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("odduninstaller-test-").FullName;
    private readonly string? _before = AppPaths.Override;

    public ServiceTests() => AppPaths.Override = _folder;

    public void Dispose()
    {
        Assert.NotNull(_before);
        AppPaths.Override = _before;
        Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public void SettingsStay()
    {
        Assert.True(Settings.Load().IsNew);
        new Settings { Language = "de", UiScale = 1.5, QuietUninstallers = true, Sort = SortBy.Size }.Save();
        var settings = Settings.Load();
        Assert.False(settings.IsNew);
        Assert.Equal(("de", 1.5, true, SortBy.Size), (settings.Language, settings.UiScale, settings.QuietUninstallers, settings.Sort));
    }

    /// <summary>Only somebody new sees the first start. Whoever has settings from before there was one knows the app.</summary>
    [Fact]
    public void TheFirstStartComesOnce()
    {
        Assert.False(Settings.Load().Welcomed);
        Settings.Load().Save(); // a command, or somebody who came with an app to remove
        Assert.False(Settings.Load().Welcomed);
        var settings = Settings.Load();
        settings.Welcomed = true;
        settings.Save();
        Assert.True(Settings.Load().Welcomed);
        File.WriteAllText(AppPaths.SettingsFile, """{ "QuietUninstallers": true, "LastNewsSeen": "0.2.0" }""");
        Assert.True(Settings.Load().Welcomed);
    }

    /// <summary>The window and a command can both change something. Neither takes back what the other did.</summary>
    [Fact]
    public void ACommandAndTheWindowShareTheSettings()
    {
        new Settings().Save();
        var window = Settings.Load();
        Assert.True(CommandPrompt.SettingsOf(Settings.Load()).Single(one => one.Name == "size").Write("125"));
        window.QuietUninstallers = true;
        window.Save();
        Assert.Equal((1.25, true), (Settings.Load().UiScale, Settings.Load().QuietUninstallers));
    }

    /// <summary>Each setting can be read and changed by its command, to everything that it says it can be.</summary>
    [Fact]
    public void EverySettingIsACommand()
    {
        var settings = new Settings();
        var commands = CommandPrompt.SettingsOf(settings).Where(one => one.Name is not ("terminal" or "menu")).ToList();
        // What the app writes down for itself is none.
        var known = typeof(Settings).GetProperties().Where(one => one.CanWrite && one.Name is not (nameof(Settings.IsNew) or nameof(Settings.LastNewsSeen) or nameof(Settings.Welcomed))).ToList();
        Assert.Equal(known.Count, commands.Count);
        foreach (var command in commands)
        {
            Assert.False(command.Write("nonsense"));
            Assert.Contains(command.Read(), command.Values);
            foreach (var value in command.Values)
            {
                Assert.True(command.Write(value));
                Assert.Equal(value, command.Read());
            }
        }
    }

#if WINDOWS
    /// <summary>In a key of its own, and only where nobody has a menu that could be changed.</summary>
    [Fact]
    public void TheMenuOfFilesComesAndGoes()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true", "Only on the clean machines of GitHub Actions.");
        FileMenu.Root = @"Software\OddUninstallerTest\";
        try
        {
            Assert.False(FileMenu.IsOn);
            FileMenu.Set(true);
            Assert.True(FileMenu.IsOn);
            FileMenu.Set(true);
            FileMenu.Set(false);
            Assert.False(FileMenu.IsOn);
        }
        finally
        {
            FileMenu.Root = "";
            Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(@"Software\OddUninstallerTest", throwOnMissingSubKey: false);
        }
    }
#endif

#if !WINDOWS
    [Fact]
    public void TheCommandLeadsToTheApp()
    {
        var (program, folders) = (TerminalCommand.Program, TerminalCommand.Folders);
        string missing = Path.Combine(_folder, "missing"), taken = Path.Combine(_folder, "taken"), free = Path.Combine(_folder, "free");
        TerminalCommand.Folders = [missing, taken, free];
        string? profile = TerminalCommand.Profile;
        TerminalCommand.Profile = null;
        try
        {
            TerminalCommand.Program = null;
            Assert.False(TerminalCommand.IsPossible);
            TerminalCommand.Program = "/home/me/It's here/OddUninstaller.AppImage";
            // A program of somebody else with this name stays.
            Directory.CreateDirectory(taken);
            File.WriteAllText(Path.Combine(taken, "odduninstaller"), "#!/bin/sh\necho other\n");
            TerminalCommand.Set(true);
            Assert.True(TerminalCommand.IsOn);
            Assert.False(Directory.Exists(missing));
            string text = File.ReadAllText(Path.Combine(free, "odduninstaller"));
            Assert.Contains("exec '/home/me/It'\\''s here/OddUninstaller.AppImage' cli \"$@\"", text);
            TerminalCommand.Program = "/home/me/OddUninstaller.AppImage";
            Assert.True(TerminalCommand.IsSomewhereElse);
            TerminalCommand.Set(false);
            Assert.False(TerminalCommand.IsOn || TerminalCommand.IsSomewhereElse);
            Assert.True(File.Exists(Path.Combine(taken, "odduninstaller")));
        }
        finally
        {
            (TerminalCommand.Program, TerminalCommand.Folders, TerminalCommand.Profile) = (program, folders, profile);
        }
    }

    /// <summary>A command says when a setting could not be saved. The window goes on.</summary>
    [Fact]
    public void SaysWhenASettingIsNotSaved()
    {
        var settings = Settings.Load();
        Directory.CreateDirectory(AppPaths.SettingsFile + ".new");
        try
        {
            Assert.ThrowsAny<Exception>(() => CommandPrompt.SettingsOf(settings).Single(one => one.Name == "size").Write("125"));
            settings.Save();
        }
        finally
        {
            Directory.Delete(AppPaths.SettingsFile + ".new");
        }
    }

    /// <summary>A Mac without Homebrew. What the person has in the file stays as it was.</summary>
    [Fact]
    public void TheCommandTellsAMacWhereToLook()
    {
        var before = (TerminalCommand.Program, TerminalCommand.Folders, TerminalCommand.Profile);
        string file = Path.Combine(_folder, ".zprofile");
        (TerminalCommand.Program, TerminalCommand.Folders, TerminalCommand.Profile) = ("/Applications/OddUninstaller.app/Contents/MacOS/OddUninstaller", [Path.Combine(_folder, "homebrew"), Path.Combine(_folder, "bin")], file);
        try
        {
            File.WriteAllText(file, "export EDITOR=vi");
            Assert.True(TerminalCommand.ChangesProfile);
            TerminalCommand.Set(true);
            Assert.True(TerminalCommand.IsOn);
            Assert.False(TerminalCommand.ChangesProfile);
            string text = File.ReadAllText(file);
            Assert.StartsWith("export EDITOR=vi\n", text);
            Assert.EndsWith("export PATH=\"$HOME/.local/bin:$PATH\"\n", text);
            TerminalCommand.Set(true);
            Assert.Equal(text, File.ReadAllText(file));
            TerminalCommand.Set(false);
            Assert.Equal("export EDITOR=vi\n", File.ReadAllText(file));

            // Not UTF-8, and with something after our lines.
            byte[] own = [.. "export NAME=Jos"u8, 0xE9, (byte)'\n'], later = [.. "export X="u8, 0xFF, (byte)'\n'];
            File.WriteAllBytes(file, own);
            TerminalCommand.Set(true);
            File.WriteAllBytes(file, [.. File.ReadAllBytes(file), .. later]);
            TerminalCommand.Set(false);
            Assert.Equal([.. own, .. later], File.ReadAllBytes(file));
        }
        finally
        {
            (TerminalCommand.Program, TerminalCommand.Folders, TerminalCommand.Profile) = before;
        }
    }
#endif

    [Theory]
    [InlineData("")]
    [InlineData("{ \"Language\": ")]
    [InlineData("null")]
    [InlineData("[1, 2]")]
    [InlineData("{ \"UiScale\": \"large\" }")]
    [InlineData("{ \"Sort\": 99 }")]
    public void ABrokenFileIsAsIfThereWereNone(string text)
    {
        File.WriteAllText(AppPaths.SettingsFile, text);
        var settings = Settings.Load();
        Assert.Equal(("auto", 1.0, SortBy.Name), (settings.Language, settings.UiScale, settings.Sort));
    }

    [Theory]
    [InlineData("0.1.0", null)]
    [InlineData("0.0.9", null)]
    [InlineData("0.1.1", "0.1.1")]
    [InlineData("0.10.0", "0.10.0")]
    [InlineData("nonsense", null)]
    public void OnlyANewerVersionIsOne(string offered, string? expected)
    {
        using var feed = JsonDocument.Parse($$"""{ "Assets": [ { "Version": "0.0.1" }, { "Version": "{{offered}}" } ] }""");
        Assert.Equal(expected, Updates.Newest(feed.RootElement, new Version(0, 1, 0)));
    }

#if WINDOWS
    [Fact]
    public void KnowsHowWindowsInstallerWritesANumber()
    {
        Assert.Equal("87654321CBA9FEDC1032547698BADCFE", AppIcons.ProductKey("{12345678-9ABC-CDEF-0123-456789ABCDEF}"));
        Assert.Null(AppIcons.ProductKey("PuTTY"));
        Assert.Null(AppIcons.ProductKey(null));
    }
#endif
}
