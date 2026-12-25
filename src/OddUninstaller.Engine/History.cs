using System.Text.Json;
using System.Text.Json.Serialization;

namespace OddUninstaller.Engine;

/// <summary>What was removed and where it is now, as files that stay when OddUninstaller is closed.</summary>
public sealed class History(string folder)
{
    internal static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter(), new ValueConverter() } };

    private string Entries => Path.Combine(folder, "History");
    private string Backups => Path.Combine(folder, "Backups");

    /// <summary>Values of the registry with their exact type.</summary>
    private sealed class ValueConverter : JsonConverter<RegistryValue>
    {
        private sealed record Plain(string Name, RegistryKind Kind, string? Text, string[]? Lines);

        public override RegistryValue Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
        {
            var plain = JsonSerializer.Deserialize<Plain>(ref reader, options) ?? throw new JsonException();
            try
            {
                return new RegistryValue(plain.Name, plain.Kind, plain.Kind switch
                {
                    RegistryKind.DWord => int.Parse(plain.Text!, System.Globalization.CultureInfo.InvariantCulture),
                    RegistryKind.QWord => long.Parse(plain.Text!, System.Globalization.CultureInfo.InvariantCulture),
                    RegistryKind.Binary or RegistryKind.None => Convert.FromBase64String(plain.Text ?? ""),
                    RegistryKind.MultiString => plain.Lines ?? [],
                    _ => plain.Text ?? "",
                });
            }
            catch (Exception ex) when (ex is FormatException or OverflowException or ArgumentNullException) { throw new JsonException("Not a value of the registry.", ex); }
        }

        public override void Write(Utf8JsonWriter writer, RegistryValue value, JsonSerializerOptions options) => JsonSerializer.Serialize(writer, new Plain(value.Name, value.Kind, value.Data switch
        {
            string text => text,
            byte[] bytes => Convert.ToBase64String(bytes),
            string[] => null,
            var number => Convert.ToString(number, System.Globalization.CultureInfo.InvariantCulture),
        }, value.Data as string[]), options);
    }

    public IReadOnlyList<HistoryEntry> Load()
    {
        var all = new List<HistoryEntry>();
        foreach (var file in Files.FilesIn(Entries))
            if (file.EndsWith(".json", StringComparison.Ordinal))
                try
                {
                    // Somebody may have changed the file, or it is only half there.
                    if (JsonSerializer.Deserialize<HistoryEntry>(Files.ReadWhole(file), Json) is { Id: not null, AppName: not null } entry)
                        all.Add(entry with { Items = [.. (entry.Items ?? []).Where(item => item?.Path is not null)] });
                }
                catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException) { }
        return [.. all.OrderByDescending(entry => entry.When)];
    }

    private static string SafeId(string id) => id.All(c => char.IsAsciiLetterOrDigit(c) || c == '-') && id.Length > 0 ? id : throw new ArgumentException("Not an id: " + id);

    public void Save(HistoryEntry entry) => Files.WriteWhole(Path.Combine(Entries, SafeId(entry.Id) + ".json"), JsonSerializer.Serialize(entry, Json));

    /// <summary>Throws when nothing can be written. Asked before an app goes, because without a history nothing could be put back.</summary>
    public void Check()
    {
        Files.WriteWhole(Path.Combine(Entries, "check.tmp"), "");
        File.Delete(Path.Combine(Entries, "check.tmp"));
    }

    /// <summary>Takes it off the list, with its backups. What is in the Recycle Bin or Trash stays there.</summary>
    public void Forget(HistoryEntry entry)
    {
        File.Delete(Path.Combine(Entries, SafeId(entry.Id) + ".json"));
        string backups = Path.Combine(Backups, SafeId(entry.Id));
        if (Directory.Exists(backups))
            Directory.Delete(backups, recursive: true);
    }

    public string NewId(DateTime when) => when.ToString("yyyyMMdd-HHmmss-", System.Globalization.CultureInfo.InvariantCulture) + Guid.NewGuid().ToString("N")[..6];

    /// <summary>Keeps a copy before something is deleted, and makes sure that it can be read again.</summary>
    public string Backup(string entryId, object what)
    {
        string backups = Path.Combine(Backups, SafeId(entryId));
        Directory.CreateDirectory(backups);
        string file = Path.Combine(backups, Guid.NewGuid().ToString("N") + ".json"), text = JsonSerializer.Serialize(what, what.GetType(), Json);
        Files.WriteWhole(file, text);
        if (File.ReadAllText(file) != text)
            throw new IOException("The backup couldn't be written.");
        return file;
    }

    public static T ReadBackup<T>(string file) => JsonSerializer.Deserialize<T>(File.ReadAllText(file), Json) ?? throw new IOException("The backup is empty.");
}

/// <summary>A task of Windows as a backup.</summary>
public sealed record TaskBackup(string Name, string Xml);
/// <summary>A single value of the registry as a backup.</summary>
public sealed record ValueBackup(string Key, RegistryValue Value);
