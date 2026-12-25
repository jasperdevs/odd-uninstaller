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
