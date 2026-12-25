using System.Globalization;
using System.Text.Json;

namespace OddUninstaller.Engine.Mac;

/// <summary>The apps in both Applications folders, and what Homebrew installed.</summary>
public sealed class MacApps(Computer computer) : IAppSource
{
    public async Task<IReadOnlyList<InstalledApp>> ListAsync(CancellationToken stop)
    {
        var brew = BrewAsync(stop);
        var apps = await Task.Run(() => Bundles().ToList(), stop).ConfigureAwait(false);
        var used = await LastUsedAsync([.. apps.Select(app => app.Location!)], stop).ConfigureAwait(false);
        var (casks, formulas) = await brew.ConfigureAwait(false);
        for (int i = 0; i < apps.Count; i++)
        {
            if (used.TryGetValue(apps[i].Location!, out var when))
                apps[i] = apps[i] with { LastUsed = when };
            // An app that Homebrew put there is in the list once, and Homebrew removes it.
            if (casks.TryGetValue(Path.GetFileName(apps[i].Location!), out var cask))
                apps[i] = apps[i] with { Source = AppSource.BrewCask, Manager = "brew", UninstallCommand = cask };
        }

        apps.AddRange(formulas);
        return apps;
    }

    private IEnumerable<InstalledApp> Bundles()
    {
        foreach (var folder in new[] { computer.Paths.InRoot("/Applications"), Path.Combine(computer.Paths.Home, "Applications") })
            foreach (var child in Files.Folders(folder))
            {
                if (Files.IsLink(child))
                    continue;
                if (child.EndsWith(".app", StringComparison.OrdinalIgnoreCase))
                {
                    if (Read(child) is { } app)
                        yield return app;
                }
                else
                {
                    // Some come in a folder of their own, like the ones of Adobe and Microsoft.
                    foreach (var inner in Files.Folders(child))
                        if (inner.EndsWith(".app", StringComparison.OrdinalIgnoreCase) && !Files.IsLink(inner) && Read(inner) is { } app)
                            yield return app;
                }
            }
    }

    /// <summary>One app, also one that is dropped on the window from another place.</summary>
    public InstalledApp? Read(string bundle)
    {
        bundle = Path.TrimEndingDirectorySeparator(bundle);
        string contents = Path.Combine(bundle, "Contents");
        // Apps for the iPad have theirs one folder deeper.
        var info = PropertyList.Read(Path.Combine(contents, "Info.plist"));
        string name = Path.GetFileNameWithoutExtension(bundle);
        if (info is null)
        {
            var wrapped = Files.Folders(Path.Combine(bundle, "Wrapper")).FirstOrDefault(inner => inner.EndsWith(".app", StringComparison.OrdinalIgnoreCase));
            info = wrapped is null ? null : PropertyList.Read(Path.Combine(wrapped, "Info.plist"));
            if (info is null)
                return null;
        }

        string? id = info.Text("CFBundleIdentifier");
        string? icon = info.Text("CFBundleIconFile");
        if (icon is not null && !icon.EndsWith(".icns", StringComparison.OrdinalIgnoreCase))
            icon += ".icns";
        return new InstalledApp
        {
            Id = "mac:" + bundle,
            Name = name,
            Source = AppSource.MacApp,
            Version = info.Text("CFBundleShortVersionString") ?? info.Text("CFBundleVersion"),
            Publisher = null,
            InstalledOn = Directory.GetCreationTime(bundle),
            Location = bundle,
            SystemName = id,
            IconPath = icon is null ? null : Path.Combine(contents, "Resources", icon),
            Programs = [.. Files.FilesIn(Path.Combine(contents, "MacOS")).Select(file => Path.GetFileName(file)!)],
            ProtectedBecause = id?.StartsWith("com.apple.", StringComparison.OrdinalIgnoreCase) == true && id is not ("com.apple.iWork.Pages" or "com.apple.iWork.Numbers" or "com.apple.iWork.Keynote" or "com.apple.garageband10" or "com.apple.iMovieApp" or "com.apple.dt.Xcode") ? "It is part of macOS." : null,
        };
    }

    private async Task<Dictionary<string, DateTime>> LastUsedAsync(IReadOnlyList<string> bundles, CancellationToken stop)
    {
        var used = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        foreach (var some in bundles.Chunk(100))
        {
            var answer = await computer.Commands.RunAsync("mdls", ["-name", "kMDItemLastUsedDate", "-raw", .. some], stop, TimeSpan.FromSeconds(20)).ConfigureAwait(false);
            var dates = answer.Output.Split('\0');
            if (!answer.Ok || dates.Length < some.Length)
                continue;
            for (int i = 0; i < some.Length; i++)
                if (DateTime.TryParseExact(dates[i].Trim(), "yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture, DateTimeStyles.None, out var when)
                    || DateTime.TryParse(dates[i].Trim().Replace(" +0000", "Z"), CultureInfo.InvariantCulture, DateTimeStyles.None, out when))
                    used[some[i]] = when;
        }

        return used;
    }

    /// <summary>What Homebrew has: the name of the cask for each .app, and the command line tools you asked for.</summary>
    private async Task<(Dictionary<string, string> Casks, List<InstalledApp> Formulas)> BrewAsync(CancellationToken stop)
    {
        var casks = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var formulas = new List<InstalledApp>();
        if (!computer.Commands.Has("brew"))
            return (casks, formulas);
        var answer = await computer.Commands.RunAsync("brew", ["info", "--json=v2", "--installed"], stop, TimeSpan.FromSeconds(60)).ConfigureAwait(false);
        if (!answer.Ok)
            return (casks, formulas);
        try
        {
            using var json = JsonDocument.Parse(answer.Output);
            foreach (var cask in json.RootElement.GetProperty("casks").EnumerateArray())
                foreach (var app in AppsOf(cask))
                    casks[app] = cask.GetProperty("token").GetString()!;
            foreach (var formula in json.RootElement.GetProperty("formulae").EnumerateArray())
            {
                if (formula.GetProperty("installed").EnumerateArray().FirstOrDefault() is not { ValueKind: JsonValueKind.Object } installed || !installed.TryGetProperty("installed_on_request", out var asked) || asked.ValueKind != JsonValueKind.True)
                    continue;
                string name = formula.GetProperty("name").GetString()!;
                formulas.Add(new InstalledApp
                {
                    Id = "brew:" + name,
                    Name = name,
                    Source = AppSource.BrewFormula,
                    Manager = "brew",
                    SystemName = name,
                    Version = installed.TryGetProperty("version", out var version) ? version.GetString() : null,
                    InstalledOn = installed.TryGetProperty("time", out var time) && time.TryGetInt64(out var seconds) ? DateTimeOffset.FromUnixTimeSeconds(seconds).LocalDateTime : null,
                    Location = (new[] { "/opt/homebrew/Cellar/", "/usr/local/Cellar/" }).Select(cellar => computer.Paths.InRoot(cellar + name)).FirstOrDefault(Directory.Exists),
                });
            }
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException) { }
        return (casks, formulas);
    }

    private static IEnumerable<string> AppsOf(JsonElement cask)
    {
        if (!cask.TryGetProperty("artifacts", out var artifacts) || artifacts.ValueKind != JsonValueKind.Array)
            yield break;
        foreach (var artifact in artifacts.EnumerateArray())
        {
            if (artifact.ValueKind != JsonValueKind.Object || !artifact.TryGetProperty("app", out var apps) || apps.ValueKind != JsonValueKind.Array)
                continue;
            // ["Foo.app", {"target": "Bar.app"}] is Foo under another name.
            string? name = null;
            foreach (var part in apps.EnumerateArray())
            {
                if (part.ValueKind == JsonValueKind.String)
                {
                    if (name is not null)
                        yield return name;
                    name = Path.GetFileName(part.GetString());
                }
                else if (part.ValueKind == JsonValueKind.Object && part.TryGetProperty("target", out var target))
                    name = Path.GetFileName(target.GetString());
            }

            if (name is not null)
                yield return name;
        }
    }

    /// <summary>The leftovers that the people of Homebrew wrote down for this cask.</summary>
    public async Task<IReadOnlyList<string>> ZapAsync(string cask, CancellationToken stop)
    {
        var answer = await computer.Commands.RunAsync("brew", ["info", "--json=v2", "--cask", cask], stop, TimeSpan.FromSeconds(60)).ConfigureAwait(false);
        return answer.Ok ? ZapPaths(answer.Output) : [];
    }

    internal static IReadOnlyList<string> ZapPaths(string text)
    {
        var paths = new List<string>();
        try
        {
            using var json = JsonDocument.Parse(text);
            foreach (var cask in json.RootElement.GetProperty("casks").EnumerateArray())
                foreach (var artifact in cask.GetProperty("artifacts").EnumerateArray())
                {
                    if (artifact.ValueKind != JsonValueKind.Object || !artifact.TryGetProperty("zap", out var zap))
                        continue;
                    foreach (var step in zap.EnumerateArray())
                        foreach (var name in (string[])["trash", "delete"])
                            if (step.ValueKind == JsonValueKind.Object && step.TryGetProperty(name, out var value))
                                paths.AddRange(value.ValueKind == JsonValueKind.String ? [value.GetString()!] : value.EnumerateArray().Where(one => one.ValueKind == JsonValueKind.String).Select(one => one.GetString()!));
                }
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException) { }
        return paths;
    }
}
