using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Odd.Commands;
using OddUninstaller.Engine;
using Xunit;

namespace OddUninstaller.Tests;

public class CommandLineTests
{
    private static async Task<(int Code, string Text)> Run(StandIn demo, string answer, params string[] words)
    {
        var (code, text, problems) = await RunBoth(demo, answer, "", words);
        return (code, text + problems);
    }

    private static async Task<(int Code, string Text, string Problems)> RunBoth(StandIn demo, string? answer, string piped, params string[] words)
    {
        using StringWriter output = new(), problems = new();
        using var stop = new CancellationTokenSource();
        demo.Stopping = stop;
        // Null is a pipe, where nobody can answer.
        var terminal = answer is null ? new Terminal(output, problems, null, new MemoryStream(Encoding.UTF8.GetBytes(piped))) : new Terminal(output, problems, answer);
        int code = await Commands.For(() => demo.Engine, new CommandHost()).RunAsync(words, terminal, stop.Token);
        return (code, output.ToString(), problems.ToString());
    }

    /// <summary>One on each line.</summary>
    private static List<JsonElement> Objects(string text) => [.. text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => JsonSerializer.Deserialize<JsonElement>(line))];

    [Theory, InlineData(SystemKind.Windows), InlineData(SystemKind.Mac), InlineData(SystemKind.Linux)]
    public async Task ListsRemovesAndPutsBack(SystemKind kind)
    {
        using var demo = Demo.Create(kind);
        var (code, text, _) = await RunBoth(demo, "", "", "list", "--json");
        Assert.Equal(0, code);
        Assert.Contains(Objects(text), app => app.GetProperty("name").GetString() == "Inkwell");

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

    /// <summary>What a script gets has to stay readable for it: only the result, and no question that nobody answers.</summary>
    [Fact]
    public async Task NeverMakesAScriptWait()
    {
        using var demo = Demo.Create(SystemKind.Windows);
        var (code, text, problems) = await RunBoth(demo, null, "y\n", "remove", "Inkwell");
        Assert.Equal(3, code);
        Assert.Empty(text);
        Assert.Contains("--yes", problems);
        Assert.Equal(1, (await RunBoth(demo, null, "y\n", "remove", "Inkw", "--yes")).Code); // a guess
        Assert.Contains("Inkwell", (await RunBoth(demo, null, "", "list")).Text);
        Assert.Empty(demo.Engine.History.Load());
        Assert.Empty((await RunBoth(demo, null, "", "list", "--quiet")).Problems);
    }

    [Fact]
    public async Task ShowsWhatItWouldDo()
    {
        using var demo = Demo.Create(SystemKind.Windows);
        var (code, text, _) = await RunBoth(demo, "", "", "remove", "Inkwell", "Sundial", "--dry-run", "--json");
        Assert.Equal(0, code);
        var plan = Objects(text);
        Assert.Equal(["Inkwell", "Sundial"], plan.Select(one => one.GetProperty("app").GetProperty("name").GetString()));
        Assert.All(plan, one => Assert.True(one.GetProperty("wouldBeRemoved").GetBoolean()));
        Assert.Contains(plan[0].GetProperty("leftovers").EnumerateArray(), left => left.GetProperty("selected").GetBoolean());
        Assert.Contains("Nothing was changed", (await Run(demo, "", "remove", "Inkwell", "--dry-run")).Text);
        Assert.Empty(demo.Runner.Ran);
        Assert.Empty(demo.Engine.History.Load());
    }

    /// <summary>Two apps, one of them from a pipe, and one of them not removable by accident: the wrong name stops it all.</summary>
    [Fact]
    public async Task TakesSeveralNamesPatternsAndAPipe()
    {
        using var demo = Demo.Create(SystemKind.Windows);
        Assert.Equal(1, (await Run(demo, "", "remove", "Inkwell", "Nothing like this", "--yes")).Code);
        Assert.Empty(demo.Runner.Ran);
        Assert.Equal(2, (await Run(demo, "", "remove", "*", "--yes")).Code);
        Assert.Equal(2, (await Run(demo, "", "remove", "a*", "--yes")).Code);
        Assert.Equal(1, (await Run(demo, "", "remove", "Zzz*", "--yes")).Code);
        var (code, _, problems) = await RunBoth(demo, null, "Sundial\n\n", "remove", "Inkw*", "-", "--yes");
        Assert.True(code == 0, problems);
        Assert.Equal(2, demo.Runner.Ran.Count);
        Assert.Equal(["Inkwell", "Sundial"], demo.Engine.History.Load().Select(entry => entry.AppName).Order());
        // Without the quotes it is still one app.
        Assert.Contains("Kiln Editor would be removed", (await Run(demo, "", "remove", "Kiln", "Editor", "--dry-run")).Text);
    }

    [Fact]
    public async Task TakesANameWithoutItsVersion()
    {
        using var system = new StandIn(SystemKind.Windows);
        var app = system.Program("PuTTY release 0.83 (64-bit)", "Simon Tatham");
        system.Runner.Uninstall = (_, _) => { system.Registry.DeleteKey(app.RegistryKey!); return new UninstallOutcome(true, 0, null); };
        Assert.Contains("would be removed", (await Run(system, "", "remove", "putty", "--dry-run")).Text);
        Assert.Equal(0, (await Run(system, "", "remove", "putty", "--yes")).Code);
        system.Program("Kiln 1.2 (x86)", "Potter");
        system.Program("Kiln 1.3 (x64)", "Potter");
        Assert.Contains("Several apps", (await Run(system, "", "remove", "Kiln", "--yes")).Text);
    }

    [Fact]
    public async Task TakesAndKeepsWhatIsNamed()
    {
        using var demo = Demo.Create(SystemKind.Windows);
        var found = demo.Leftovers(demo.Engine.ListAsync().Result.Single(app => app.Name == "Inkwell"));
        string unsure = found.First(one => one.Confidence != Confidence.Sure && one.Kind == LeftoverKind.Folder).Path, sure = found.First(one => one.Confidence == Confidence.Sure && one.Kind == LeftoverKind.Folder).Path;
        var (code, text) = await Run(demo, "", "remove", "Inkwell", "--yes", "--with", unsure, $"--without={sure}");
        Assert.True(code == 0, text);
        Assert.False(Directory.Exists(unsure));
        Assert.True(Directory.Exists(sure));
    }

    [Fact]
    public async Task KeepsLeftoversAndForgets()
    {
        using var demo = Demo.Create(SystemKind.Windows);
        Assert.Equal(0, (await Run(demo, "", "remove", "Inkwell", "--yes", "--keep")).Code);
        Assert.True(Directory.Exists(demo.At("home/me/AppData/Local/Inkwell")));
        var entry = Assert.Single(demo.Engine.History.Load());
        Assert.Contains(entry.Id, (await Run(demo, "", "history", entry.Id)).Text);
        Assert.Equal(1, (await Run(demo, "", "history", "nothing")).Code);
        Assert.Equal(3, (await Run(demo, "n\n", "forget", entry.Id)).Code);
        Assert.Equal(0, (await Run(demo, "", "forget", entry.Id, "--yes")).Code);
        Assert.Empty(demo.Engine.History.Load());
    }

    /// <summary>Ctrl+C while the first uninstaller runs: that one is finished and cleaned up, and the next one stays.</summary>
    [Fact]
    public async Task StopsBetweenApps()
    {
        using var demo = Demo.Create(SystemKind.Windows);
        var uninstall = demo.Runner.Uninstall;
        demo.Runner.Uninstall = (program, arguments) => { demo.Stopping!.Cancel(); return uninstall(program, arguments); };
        var (code, _, problems) = await RunBoth(demo, "", "", "remove", "Inkwell", "Sundial", "--yes");
        Assert.True(code == 130, problems);
        Assert.Single(demo.Runner.Ran);
        Assert.False(Directory.Exists(demo.At("home/me/AppData/Local/Inkwell")));
        Assert.True(Directory.Exists(demo.At("Program Files/Sundial")));
    }

    [Fact]
    public async Task SortsSearchesAndMeasures()
    {
        using var demo = Demo.Create(SystemKind.Windows);
        async Task<List<JsonElement>> List(params string[] words)
        {
            var (code, text, problems) = await RunBoth(demo, "", "", ["list", "--json", .. words]);
            Assert.True(code == 0, problems);
            return Objects(text);
        }

        Assert.All(await List("blue"), app => Assert.Contains("Blue", app.GetProperty("name").GetString()));
        var sizes = (await List("--sort", "size", "--sizes")).Select(app => app.GetProperty("sizeBytes") is { ValueKind: JsonValueKind.Number } size ? size.GetInt64() : -1).ToList();
        Assert.Equal(sizes.OrderDescending(), sizes);
        Assert.All(await List("--from", "scoop"), app => Assert.Equal("scoop", app.GetProperty("source").GetString()));
        Assert.Equal(2, (await Run(demo, "", "list", "--sort", "color")).Code);
        Assert.Equal(2, (await Run(demo, "", "list", "--from", "3")).Code);
        Assert.Equal(2, (await Run(demo, "", "list", "--yes")).Code);
    }

    /// <summary>It is made from the commands. UPDATE_COMMANDS writes it again.</summary>
    [Fact]
    public void ThePageOfCommandsIsUpToDate()
    {
        string file = Path.Combine(TextTests.Source(), "..", "docs", "COMMANDS.md");
        string page = Help.Markdown(Commands.For(() => throw new InvalidOperationException(), new CommandHost()), "The commands of OddUninstaller").ReplaceLineEndings("\n");
        if (Environment.GetEnvironmentVariable("UPDATE_COMMANDS") is not null)
            File.WriteAllText(file, page);
        Assert.Equal(page, File.ReadAllText(file).ReplaceLineEndings("\n"));
    }

    /// <summary>With the words of docs/FEATURES.md, which promises that they stay.</summary>
    [Theory]
    [InlineData("list", "list")]
    [InlineData("leftovers", "leftovers", "Inkwell")]
    [InlineData("remove --dry-run", "remove", "Inkwell", "--dry-run")]
    [InlineData("remove", "remove", "Inkwell", "--yes")]
    [InlineData("history", "history")]
    [InlineData("about", "about")]
    public async Task WritesTheFieldsThatArePromised(string row, params string[] words)
    {
        using var demo = Demo.Create(SystemKind.Windows);
        if (row == "history")
            await Run(demo, "", "remove", "Inkwell", "--yes");
        var (_, text, problems) = await RunBoth(demo, "", "", [.. words, "--json"]);
        Assert.True(text.Length > 0, problems);
        string promised = File.ReadAllLines(Path.Combine(TextTests.Source(), "..", "docs", "FEATURES.md")).SkipWhile(line => !line.StartsWith("## The fields", StringComparison.Ordinal)).First(line => line.StartsWith($"| `{row}`", StringComparison.Ordinal));
        var fields = Regex.Matches(promised, @"`(\w+)`").Select(match => match.Groups[1].Value).ToHashSet();
        var first = Objects(text)[0];
        Assert.All(first.EnumerateObject(), field => Assert.Contains(field.Name, fields));
        if (row is "leftovers" or "history")
            Assert.All(first.GetProperty(row == "history" ? "items" : row)[0].EnumerateObject(), field => Assert.Contains(field.Name, fields));
    }

    /// <summary>Whatever the window can do has a command, or docs/FEATURES.md says why not.</summary>
    [Fact]
    public void EverythingInTheWindowIsACommand()
    {
        string root = Path.GetFullPath(Path.Combine(TextTests.Source(), ".."));
        string table = File.ReadAllText(Path.Combine(root, "docs", "FEATURES.md"));
        string left = string.Join('\n', table.Split('\n').TakeWhile(line => !line.StartsWith("## ", StringComparison.Ordinal)).Where(line => line.StartsWith('|')));
        string code = string.Join('\n', Directory.GetFiles(Path.Combine(root, "src", "OddUninstaller", "UI"), "*.*").Select(File.ReadAllText));
        // Buttons, answers of questions, settings, and pages.
        var parts = Regex.Matches(code, """(?:Answer\((?:itself \? "[^"]+" : )?|Switch\w*\(|IconButton\(|Tell\(|, )"((?:Close|End|Keep|Stop|Remove|Put|Show|Hide|Forget|Copy|Try|Update|Open|Look|Clear|Continue|Back)[ \w]*)"(?=[,)])""").Select(match => match.Groups[1].Value)
            .Concat(Regex.Matches(code, """Card\(this, "[^"]+", Parts\.T\("([^"]+)"\)""").Select(match => match.Groups[1].Value))
            .Concat(Regex.Matches(code, "<RadioButton[^>]*Content=\"([^\"]+)\"").Select(match => match.Groups[1].Value)).Distinct().ToList();
        Assert.True(parts.Count > 20, string.Join(", ", parts));
        Assert.Equal("", string.Join(", ", parts.Where(part => !left.Contains($"`{part}`", StringComparison.Ordinal))));
        var commands = Commands.For(() => throw new InvalidOperationException(), new CommandHost()).Commands.Select(command => command.Name).ToList();
        foreach (Match used in Regex.Matches(left, @"\| `(\w+)[^|]*\|$", RegexOptions.Multiline))
            Assert.Contains(used.Groups[1].Value, commands);
    }
}
