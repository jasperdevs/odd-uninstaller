using System.Globalization;
using System.Text;

namespace OddUninstaller.Engine;

/// <summary>What is known about apps, as a table for a spreadsheet and as a list of facts for a person.</summary>
public static class AppTable
{
    public static string Csv(IEnumerable<InstalledApp> apps)
    {
        var table = new StringBuilder("Name,Version,Publisher,Size in bytes,Installed,Last used,Source,Folder,Id\n");
        foreach (var app in apps)
            table.AppendJoin(',', new[] { app.Name, app.Version, app.Publisher, app.SizeBytes?.ToString(CultureInfo.InvariantCulture), Day(app.InstalledOn), Day(app.LastUsed), app.Source.ToString(), app.Location, app.Id }.Select(Cell)).Append('\n');
        return table.ToString();
    }

    private static string? Day(DateTime? when) => when?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>A name that begins like a formula would be run as one by a spreadsheet, so it gets a quote in front.</summary>
    private static string Cell(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return "";
        if (text[0] is '=' or '+' or '-' or '@' or '\t' or '\r')
            text = "'" + text;
        return text.IndexOfAny([',', '"', '\n', '\r']) < 0 ? text : $"\"{text.Replace("\"", "\"\"")}\"";
    }

    /// <summary>In English, with a value for each that is known.</summary>
    public static IReadOnlyList<(string Name, string Value)> Facts(InstalledApp app, SystemKind kind)
    {
        (string, string?)[] all =
        [
            ("Version", app.Version), ("Publisher", app.Publisher), ("Size", Commands.Size(app.SizeBytes, kind)), ("Installed", Day(app.InstalledOn)), ("Last used", Day(app.LastUsed)),
            ("Source", app.Source.ToString().ToLowerInvariant()), ("Folder", app.Location), ("Website", app.Website), ("System name", app.SystemName), ("Registry", app.RegistryKey),
            ("Uninstaller", app.MsiProductCode is { } code ? "msiexec /x " + code : app.UninstallCommand), ("Id", app.Id), ("Stays because", app.ProtectedBecause),
        ];
        return [.. all.Where(fact => !string.IsNullOrEmpty(fact.Item2)).Select(fact => (fact.Item1, fact.Item2!))];
    }
}
