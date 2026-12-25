using System.IO;
using System.Text.Json;
using OddUninstaller.Services;
using Xunit;

namespace OddUninstaller.Tests;

/// <summary>Settings and updates. The version for Linux and macOS compiles this file too.</summary>
[Collection("App")]
public sealed class ServiceTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("odduninstaller-test-").FullName;
    private readonly string? _before = AppPaths.Override;

    public ServiceTests() => AppPaths.Override = _folder;

    public void Dispose()
    {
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
        var commands = CommandPrompt.SettingsOf(settings).Where(one => one.Name != "command").ToList();
        // What the app writes down for itself is none.
        var known = typeof(Settings).GetProperties().Where(one => one.CanWrite && one.Name is not (nameof(Settings.IsNew) or nameof(Settings.LastNewsSeen))).ToList();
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
    /// <summary>In a key of its own, and only on the clean machines of GitHub.</summary>
    [Fact]
    public void TheCommandKeepsWhatOthersHaveInThePath()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true", "This writes to the registry.");
        var (folder, name) = (TerminalCommand.Folder, TerminalCommand.Key);
        TerminalCommand.Folder = Path.Combine(_folder, "command");
        TerminalCommand.Key = @"Software\OddUninstaller.Tests";
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(TerminalCommand.Key);
            key.SetValue("Path", @"%USERPROFILE%\bin;C:\Other", Microsoft.Win32.RegistryValueKind.ExpandString);
            Assert.False(TerminalCommand.IsPossible);
            Directory.CreateDirectory(TerminalCommand.Folder);
            File.WriteAllText(Path.Combine(TerminalCommand.Folder, "odduninstaller.exe"), "");
            Assert.True(TerminalCommand.IsPossible);
            TerminalCommand.Set(true);
            TerminalCommand.Set(true);
            Assert.True(TerminalCommand.IsOn);
            Assert.Equal(@"%USERPROFILE%\bin;C:\Other;" + TerminalCommand.Folder, key.GetValue("Path", null, Microsoft.Win32.RegistryValueOptions.DoNotExpandEnvironmentNames));
            Assert.Equal(Microsoft.Win32.RegistryValueKind.ExpandString, key.GetValueKind("Path"));
            TerminalCommand.Set(false);
            Assert.False(TerminalCommand.IsOn);
            Assert.Equal(@"%USERPROFILE%\bin;C:\Other", key.GetValue("Path", null, Microsoft.Win32.RegistryValueOptions.DoNotExpandEnvironmentNames));
        }
        finally
        {
            Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(@"Software\OddUninstaller.Tests", throwOnMissingSubKey: false);
            (TerminalCommand.Folder, TerminalCommand.Key) = (folder, name);
        }
    }
#else
    [Fact]
    public void TheCommandLeadsToTheApp()
    {
        var (program, folders) = (TerminalCommand.Program, TerminalCommand.Folders);
        string missing = Path.Combine(_folder, "missing"), taken = Path.Combine(_folder, "taken"), free = Path.Combine(_folder, "free");
        TerminalCommand.Folders = [missing, taken, free];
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
            (TerminalCommand.Program, TerminalCommand.Folders) = (program, folders);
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
