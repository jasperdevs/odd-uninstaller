using OddUninstaller.Engine;
using Xunit;

namespace OddUninstaller.Tests;

public class NamesTests
{
    [Theory]
    [InlineData("Foo 1.2.3 (x64)", "Foo")]
    [InlineData("Foo Bar version 2.0.1", "Foo Bar")]
    [InlineData("Mozilla Firefox (x64 en-US)", "Mozilla Firefox")]
    [InlineData("7-Zip 24.08 (x64)", "7-Zip")]
    [InlineData("Notepad++ (64-bit x64)", "Notepad++")]
    [InlineData("PuTTY release 0.83 (64-bit)", "PuTTY")]
    [InlineData("Release Notes 2", "Release Notes 2")]
    [InlineData("Paint.NET", "Paint.NET")]
    [InlineData("Office 2021", "Office 2021")]
    [InlineData("3.14", "3.14")]
    public void LeavesOutTheVersion(string name, string expected) => Assert.Equal(expected, Names.WithoutVersion(name));

    [Theory]
    [InlineData("Mozilla Corporation", "Mozilla")]
    [InlineData("Dropbox, Inc.", "Dropbox")]
    [InlineData("Bitwarden Inc", "bitwarden")]
    [InlineData("Foo Technologies Ltd.", "Foo")]
    public void KnowsPublishers(string publisher, string same) => Assert.Equal(Names.PublisherKey(same), Names.PublisherKey(publisher));

    [Fact]
    public void ComparesWholeNames()
    {
        Assert.True(Names.Same("Foo Bar", "foobar"));
        Assert.False(Names.Same("Opera", "operations"));
        Assert.True(Names.BeginsWithWords("Foo Studio", "Foo"));
        Assert.False(Names.BeginsWithWords("Foobar", "Foo"));
        Assert.False(Names.Same("", ""));
    }

    [Theory]
    [InlineData("Player", false)]
    [InlineData("Data", false)]
    [InlineData("abc", false)]
    [InlineData("2048", false)]
    [InlineData("Obsidian", true)]
    [InlineData("微信", true)]
    public void KnowsCommonWords(string name, bool distinctive) => Assert.Equal(distinctive, Names.IsDistinctive(name));
}
