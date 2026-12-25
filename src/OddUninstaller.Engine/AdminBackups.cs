using System.Text.Json;

namespace OddUninstaller.Engine;

/// <summary>
/// What the part with administrator rights keeps to put things back. Any program of the person can change the history and
/// the backups beside it, so that part never believes them: it only puts back what it kept itself. HKLM\Software can be
/// read by everybody and only be changed by an administrator, and nobody else can make this key first.
/// </summary>
public sealed class AdminBackups(IRegistry registry)
{
    public const string Key = @"HKLM\Software\OddUninstaller\Backups";
    private const string Start = Key + "::";

    /// <param name="Identity">What Windows calls a file or folder, wherever it is moved. Another one can't take its place.</param>
    /// <param name="KeptAt">Where in the Recycle Bin that file or folder went.</param>
    public sealed record Kept(LeftoverKind Kind, string Path, RegistryTree? Tree = null, ValueBackup? Value = null, TaskBackup? Task = null, string? Identity = null, string? KeptAt = null);

    /// <summary>A place nothing is kept in yet. It is chosen before the work begins, so that it is known whatever happens.</summary>
    public static string NewPlace() => Start + Guid.NewGuid().ToString("N");

    public static bool IsPlace(string? keptAt) => keptAt is not null && keptAt.StartsWith(Start, StringComparison.Ordinal) && Guid.TryParseExact(keptAt[Start.Length..], "N", out _);

    public void Keep(string place, Kept what)
    {
        string name = IsPlace(place) ? place[Start.Length..] : throw new ArgumentException("Not a place for a backup: " + place), text = JsonSerializer.Serialize(what, History.Json);
        if (registry.Value(Key, name) is not null)
            throw new IOException("There is another backup in this place.");
        registry.SetValue(Key, new RegistryValue(name, RegistryKind.String, text));
        if (registry.Text(Key, name) != text)
            throw new IOException("The backup couldn't be written.");
    }

    /// <summary>Notes where a file went, in case nobody is left to hear it.</summary>
    public void NoteWhere(string place, string keptAt) => registry.SetValue(Key, new RegistryValue(place[Start.Length..], RegistryKind.String, JsonSerializer.Serialize(Read(place) with { KeptAt = keptAt }, History.Json)));

    public Kept Read(string place) => Parse(registry.Text(Key, place[Start.Length..])) ?? throw new IOException("Its backup is gone.");

    /// <summary>Whether an administrator moved exactly this file or folder away from there.</summary>
    public bool Moved(string path, string? identity) => identity is not null && registry.Values(Key).Any(value => Parse(value.Data as string) is { } kept && kept.Identity == identity && kept.Path.Equals(path, StringComparison.OrdinalIgnoreCase));

    /// <summary>Takes away what the history no longer knows.</summary>
    /// <param name="known">The places and paths that are still in it.</param>
    public void Tidy(IReadOnlyCollection<string> known)
    {
        var still = known.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var value in registry.Values(Key))
            if (!still.Contains(Start + value.Name) && !(Parse(value.Data as string) is { Identity: not null } moved && still.Contains(moved.Path)))
                registry.DeleteValue(Key, value.Name);
    }

    private static Kept? Parse(string? text)
    {
        try { return text is null ? null : JsonSerializer.Deserialize<Kept>(text, History.Json); }
        catch (JsonException) { return null; }
    }
}
