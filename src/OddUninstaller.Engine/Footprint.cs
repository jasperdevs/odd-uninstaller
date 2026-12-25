namespace OddUninstaller.Engine;

/// <summary>What is known about an app before it is removed, when the evidence is still there.</summary>
public sealed record Footprint
{
    public required InstalledApp App { get; init; }
    /// <summary>macOS: groups the app shares data in, from its signature.</summary>
    public IReadOnlyList<string> Groups { get; init; } = [];
    /// <summary>macOS: what Homebrew says the app leaves behind.</summary>
    public IReadOnlyList<string> Known { get; init; } = [];

    /// <summary>The name of the app, and that name without its publisher in front.</summary>
    public IReadOnlyList<string> Names { get; private init; } = [];
    /// <summary>Other things it is called: its registry key, its package, its programs.</summary>
    public IReadOnlyList<string> Aliases { get; private init; } = [];

    public static Footprint Of(InstalledApp app, IReadOnlyList<string>? groups = null, IReadOnlyList<string>? known = null) => new()
    {
        App = app,
        Groups = groups ?? [],
        Known = known ?? [],
        Names = NamesOf(app),
        Aliases = AliasesOf(app),
    };

    private static List<string> NamesOf(InstalledApp app) => [Engine.Names.WithoutVersion(app.Name)];

    /// <summary>"Google Chrome" of Google is "Chrome" inside of a folder called Google.</summary>
    public string? NameInsidePublisher => InsidePublisher(Names[0], App.Publisher);

    internal static string? InsidePublisher(string name, string? of)
    {
        string publisher = Engine.Names.PublisherKey(of);
        for (int space = name.IndexOf(' '); space > 0; space = name.IndexOf(' ', space + 1))
            if (Engine.Names.Key(name[..space]) == publisher)
                return name[(space + 1)..].Trim();
        return null;
    }

    internal static List<string> AliasesOf(InstalledApp app)
    {
        var all = new List<string>();
        if (app.SystemName is { } system && !system.StartsWith('{'))
        {
            all.Add(system.EndsWith("_is1", StringComparison.OrdinalIgnoreCase) ? system[..^4] : system);
            // org.gimp.GIMP
            if (app.Source is AppSource.Flatpak or AppSource.MacApp or AppSource.BrewCask && system.Contains('.'))
                all.Add(system[(system.LastIndexOf('.') + 1)..]);
        }

        if (app.Source is AppSource.Package)
            all.AddRange(app.Programs);
        else if (app.Programs.Count is > 0 and <= 3)
            all.AddRange(app.Programs.Select(program => program.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? program[..^4] : program).Where(program => !program.StartsWith("unins", StringComparison.OrdinalIgnoreCase)));
        return [.. all.Where(name => !name.StartsWith('{')).Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>Whether that name is one of this app's.</summary>
    public static bool Claims(InstalledApp app, string name)
    {
        string key = Engine.Names.AppKey(name);
        return key.Length > 0 && (NamesOf(app).Any(one => Engine.Names.AppKey(one) == key) || AliasesOf(app).Any(one => Engine.Names.AppKey(one) == key));
    }
}
