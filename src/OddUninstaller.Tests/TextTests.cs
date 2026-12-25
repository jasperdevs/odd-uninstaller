using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Xunit;

namespace OddUninstaller.Tests;

/// <summary>What the windows say is in Localization/en.json, so that it can be translated.</summary>
public partial class TextTests
{
    internal static string Source([CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, ".."));

    [GeneratedRegex("""@"[^"]*"|(?<before>[\w.]*\(|\$|)"(?<text>(?:[^"\\]|\\.)*)["]""")]
    private static partial Regex Literal();

    [GeneratedRegex("""\b(?:Text|Content|ToolTip|Header|PlaceholderText|AutomationProperties\.Name)="(?<text>[A-Z][^"{]*)" """, RegexOptions.IgnorePatternWhitespace)]
    private static partial Regex Attribute();

    [GeneratedRegex("""^[A-Z][^/\\<>]* [^/\\<>]*[.?]$""")]
    private static partial Regex Sentence();

    [GeneratedRegex("^[A-Z][a-z',]+( [a-z',]+)*$")]
    private static partial Regex Label();

    /// <summary>Every text of the windows, and what the engine says about leftovers and problems.</summary>
    private static SortedSet<string> Texts()
    {
        var texts = new SortedSet<string>(StringComparer.Ordinal);
        foreach (string file in Files("OddUninstaller", "*.cs").Concat(Files("OddUninstaller.Desktop", "*.cs")).Concat(Files("OddUninstaller.Engine", "*.cs")))
        {
            // The command line is English only, and so is what is written to the log.
            if (Path.GetFileName(file) is "CommandLine.cs" or "CommandHelp.cs" or "CommandPrompt.cs" or "Log.cs" or "Updates.cs")
                continue;
            foreach (string line in File.ReadLines(file).Where(line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal)))
                foreach (Match match in Literal().Matches(line).Where(match => match.Groups["text"].Length > 0 && match.Groups["before"].Value != "$"))
                {
                    string text = match.Groups["text"].Value.Replace("\\n", "\n").Replace("\\\"", "\""), before = match.Groups["before"].Value;
                    if (before.EndsWith("T(", StringComparison.Ordinal) || before.EndsWith("Format(", StringComparison.Ordinal) || Sentence().IsMatch(text)
                        || (Path.GetFileName(Path.GetDirectoryName(file)) == "UI" && Label().IsMatch(text)))
                        texts.Add(text);
                }
        }

        foreach (string file in Files("OddUninstaller", "*.xaml"))
            foreach (Match match in Attribute().Matches(File.ReadAllText(file)))
                texts.Add(System.Net.WebUtility.HtmlDecode(match.Groups["text"].Value));
        texts.Remove("OddUninstaller");
        return texts;
    }

    private static IEnumerable<string> Files(string project, string pattern) => Directory.EnumerateFiles(Path.Combine(Source(), project), pattern, SearchOption.AllDirectories)
        .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"));

    private static Dictionary<string, string> Read(string file) => JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(file))!;

    [Fact]
    public void EveryTextCanBeTranslated()
    {
        string file = Path.Combine(Source(), "OddUninstaller", "Localization", "en.json");
        if (Environment.GetEnvironmentVariable("ODDUNINSTALLER_WRITE_TEXTS") is "1")
        {
            var known = File.Exists(file) ? Read(file) : [];
            var all = new SortedDictionary<string, string>(known.Concat(Texts().Where(text => !known.ContainsKey(text)).Select(text => KeyValuePair.Create(text, text))).ToDictionary(), StringComparer.Ordinal);
            File.WriteAllText(file, JsonSerializer.Serialize(all, new JsonSerializerOptions { WriteIndented = true, NewLine = "\n", Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }) + "\n");
        }

        Assert.Empty(Texts().Except(Read(file).Keys));
    }

    /// <summary>A translation that lost a "{0}" would hide which app it is about.</summary>
    [Fact]
    public void EveryLanguageHasEveryText()
    {
        var english = Read(Path.Combine(Source(), "OddUninstaller", "Localization", "en.json"));
        foreach (string file in Files("OddUninstaller", "*.json").Where(file => Path.GetFileName(Path.GetDirectoryName(file)) == "Localization"))
        {
            var texts = Read(file);
            Assert.Empty(english.Keys.Except(texts.Keys).Select(text => $"{Path.GetFileName(file)}: {text}"));
            Assert.All(texts, one => Assert.Equal(Places(one.Key), Places(one.Value)));
        }
    }

    private static string Places(string text) => string.Concat(Regex.Matches(text, @"\{\d\}").Select(match => match.Value).Order(StringComparer.Ordinal));
}
