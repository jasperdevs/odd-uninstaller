namespace OddUninstaller.Engine;

public enum RegistryKind { String, ExpandString, DWord, QWord, Binary, MultiString, None }

/// <summary>One value of a registry key, kept exactly so that a backup puts back what was there.</summary>
public sealed record RegistryValue(string Name, RegistryKind Kind, object Data)
{
    /// <summary>The same content, whatever it is called.</summary>
    public bool IsSame(RegistryValue other) => Kind == other.Kind && Text == other.Text;

    public string Text => Data switch
    {
        string text => text,
        string[] lines => string.Join("\n", lines),
        byte[] bytes => Convert.ToHexString(bytes),
        _ => Convert.ToString(Data, System.Globalization.CultureInfo.InvariantCulture) ?? "",
    };
}

/// <summary>A registry key with everything under it, as a backup holds it.</summary>
public sealed class RegistryTree
{
    public string Path { get; set; } = "";
    public List<RegistryValue> Values { get; set; } = [];
    public List<RegistryTree> Keys { get; set; } = [];
}

/// <summary>
/// The Windows registry. Paths start with HKLM or HKCU, and "HKLM32" means the 32-bit side of HKLM. Tests use
/// <see cref="MemoryRegistry"/>, so the real one is never changed by them.
/// </summary>
public interface IRegistry
{
    bool KeyExists(string key);
    IReadOnlyList<string> SubKeys(string key);
    IReadOnlyList<RegistryValue> Values(string key);
    RegistryValue? Value(string key, string name);
    DateTime? LastWrite(string key);
    /// <summary>Whether this process may delete it. HKLM usually needs an administrator.</summary>
    bool CanWrite(string key);
    void DeleteKey(string key);
    void DeleteValue(string key, string name);
    void Restore(RegistryTree tree);
    /// <summary>The key with all its values and the keys under it. Throws when any part of it can't be kept.</summary>
    RegistryTree Export(string key);
    void SetValue(string key, RegistryValue value);
}

public static class RegistryExtensions
{
    public static string? Text(this IRegistry registry, string key, string name) => Whole(registry, key, name) is { } text ? text.IndexOf('\0') is >= 0 and var end ? text[..end] : text : null;

    private static string? Whole(IRegistry registry, string key, string name) => registry.Value(key, name)?.Data switch
    {
        string text => text,
        string[] lines => lines.FirstOrDefault(),
        _ => null,
    };

    public static long? Number(this IRegistry registry, string key, string name) => registry.Value(key, name)?.Data switch
    {
        int number => (uint)number,
        long number => number,
        uint number => number,
        string text when long.TryParse(text, out var parsed) => parsed,
        _ => null,
    };
}

/// <summary>A registry that is only in memory: for tests, and on systems that have none.</summary>
public sealed class MemoryRegistry : IRegistry
{
    private readonly Dictionary<string, Dictionary<string, RegistryValue>> _keys = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DateTime> _written = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Keys under these can't be changed, as HKLM can't without an administrator.</summary>
    public List<string> ReadOnlyRoots { get; } = [];

    public MemoryRegistry Add(string key, params (string Name, object Data)[] values)
    {
        // A key brings the keys above it.
        for (string? part = key; part is not null; part = Parent(part))
            if (!_keys.ContainsKey(part))
                _keys[part] = new(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, data) in values)
            _keys[key][name] = new RegistryValue(name, data switch { int => RegistryKind.DWord, long => RegistryKind.QWord, byte[] => RegistryKind.Binary, string[] => RegistryKind.MultiString, _ => RegistryKind.String }, data);
        return this;
    }

    public void SetWritten(string key, DateTime when) => _written[key] = when;

    private static string? Parent(string key) => key.LastIndexOf('\\') is > 0 and var at ? key[..at] : null;

    public bool KeyExists(string key) => _keys.ContainsKey(key);

    public IReadOnlyList<string> SubKeys(string key) =>
        [.. _keys.Keys.Where(other => other.Length > key.Length + 1 && other.StartsWith(key + "\\", StringComparison.OrdinalIgnoreCase) && other.IndexOf('\\', key.Length + 1) < 0).Select(other => other[(key.Length + 1)..]).Order(StringComparer.OrdinalIgnoreCase)];

    public IReadOnlyList<RegistryValue> Values(string key) => _keys.TryGetValue(key, out var values) ? [.. values.Values] : [];
    public RegistryValue? Value(string key, string name) => _keys.TryGetValue(key, out var values) && values.TryGetValue(name, out var value) ? value : null;
    public DateTime? LastWrite(string key) => _written.TryGetValue(key, out var when) ? when : null;
    public bool CanWrite(string key) => !ReadOnlyRoots.Any(root => key.StartsWith(root, StringComparison.OrdinalIgnoreCase));

    private void Check(string key)
    {
        if (!CanWrite(key))
            throw new UnauthorizedAccessException("This key needs an administrator: " + key);
    }

    public void DeleteKey(string key)
    {
        Check(key);
        foreach (var gone in _keys.Keys.Where(other => other.Equals(key, StringComparison.OrdinalIgnoreCase) || other.StartsWith(key + "\\", StringComparison.OrdinalIgnoreCase)).ToList())
            _keys.Remove(gone);
    }

    public void DeleteValue(string key, string name)
    {
        Check(key);
        if (_keys.TryGetValue(key, out var values))
            values.Remove(name);
    }

    public RegistryTree Export(string key) => KeyExists(key) ? new RegistryTree { Path = key, Values = [.. Values(key)], Keys = [.. SubKeys(key).Select(child => Export(key + "\\" + child))] } : throw new IOException("It is gone already.");

    public void SetValue(string key, RegistryValue value)
    {
        Check(key);
        Add(key);
        _keys[key][value.Name] = value;
    }

    public void Restore(RegistryTree tree)
    {
        Check(tree.Path);
        Add(tree.Path);
        foreach (var value in tree.Values)
            _keys[tree.Path][value.Name] = value;
        foreach (var child in tree.Keys)
            Restore(child);
    }
}
