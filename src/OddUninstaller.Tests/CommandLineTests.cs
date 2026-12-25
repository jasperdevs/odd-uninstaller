using System.Text.Json;
using OddUninstaller.Engine;
using Xunit;

namespace OddUninstaller.Tests;

public class CommandLineTests
{
    private static async Task<(int Code, string Text)> Run(StandIn demo, string answer, params string[] words)
    {
        using var output = new StringWriter();
        int code = await CommandLine.RunAsync(words, demo.Engine, output, new StringReader(answer));
        return (code, output.ToString());
    }

    [Theory, InlineData(SystemKind.Windows), InlineData(SystemKind.Mac), InlineData(SystemKind.Linux)]
    public async Task ListsRemovesAndPutsBack(SystemKind kind)
    {
        using var demo = Demo.Create(kind);
        var (code, text) = await Run(demo, "", "list", "--json");
        Assert.Equal(0, code);
        using (var list = JsonDocument.Parse(text))
            Assert.Contains(list.RootElement.EnumerateArray(), app => app.GetProperty("Name").GetString() == "Inkwell");

        (code, text) = await Run(demo, "", "remove", "Inkwell", "--yes");
        Assert.True(code == 0, text);
        Assert.DoesNotContain("Inkwell", (await Run(demo, "", "list")).Text);
        Assert.Contains("Inkwell", (await Run(demo, "", "history")).Text);

        (code, text) = await Run(demo, "", "undo", "--yes");
        Assert.True(code == 0, text);
        Assert.Contains("are back", text);
        Assert.Equal(1, (await Run(demo, "", "undo", "--yes")).Code);
    }

    /// <summary>What a terminal shows, for the picture of it on the website.</summary>
    [Fact]
    public async Task ShowsWhatBelongsToAnApp()
    {
        using var demo = Demo.Create(SystemKind.Windows);
        var (_, text) = await Run(demo, "", "leftovers", "Inkwell");
        Assert.Contains("[x]", text);
        Assert.Contains("[ ]", text);
        if (Environment.GetEnvironmentVariable("ODDUNINSTALLER_TEST_PICTURES") is { Length: > 0 } folder)
        {
            Directory.CreateDirectory(folder);
            var shown = text.Split('\n').Select(line => line.IndexOf(demo.Folder, StringComparison.OrdinalIgnoreCase) is >= 0 and var at ? line[..at] + Demo.Shown(demo, line[at..]) : line);
            await File.WriteAllTextAsync(Path.Combine(folder, "commands.txt"), string.Join('\n', shown));
        }
    }

    [Fact]
    public async Task ChangesNothingWithoutAYes()
    {
        using var demo = Demo.Create(SystemKind.Windows);
        foreach (var answer in new[] { "", "n\n", "no\n", "\n" })
            Assert.Equal(3, (await Run(demo, answer, "remove", "Inkwell")).Code);
        Assert.Contains("Nothing was changed", (await Run(demo, "", "leftovers", "Inkwell")).Text);
        Assert.Contains("Inkwell", (await Run(demo, "", "list")).Text);
        Assert.Empty(demo.Engine.History.Load());
    }

    [Theory]
    [InlineData(2, "remove")]
    [InlineData(2, "list", "--jsn")]
    [InlineData(1, "remove", "Nothing like this", "--yes")]
    [InlineData(1, "undo", "../../x", "--yes")]
    [InlineData(0, "help")]
    [InlineData(0, "--version")]
    public async Task SaysWhatIsWrong(int expected, params string[] words)
    {
        using var demo = Demo.Create(SystemKind.Windows);
        var (code, text) = await Run(demo, "", words);
        Assert.Equal(expected, code);
        Assert.NotEmpty(text.Trim());
    }
}
