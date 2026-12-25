using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace OddUninstaller.Engine.Windows;

/// <summary>The real registry. "HKLM32" is the side of HKLM that 32-bit programs see.</summary>
public sealed class WindowsRegistry : IRegistry
{
    [DllImport("advapi32", CharSet = CharSet.Unicode)]
    private static extern int RegQueryInfoKeyW(Microsoft.Win32.SafeHandles.SafeRegistryHandle key, IntPtr name, IntPtr nameLength, IntPtr reserved, IntPtr keys, IntPtr longestKey, IntPtr longestClass, IntPtr values, IntPtr longestName, IntPtr longestValue, IntPtr security, out long written);

    private static (RegistryKey Hive, string Path) Split(string key)
    {
        int at = key.IndexOf('\\');
        string hive = at < 0 ? key : key[..at], path = at < 0 ? "" : key[(at + 1)..];
        return hive.ToUpperInvariant() switch
        {
            "HKCU" => (RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64), path),
            "HKLM" => (RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64), path),
            "HKLM32" => (RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32), path),
            _ => throw new ArgumentException("This part of the registry is not used: " + key),
        };
    }

    private static RegistryKey? Open(string key, bool write = false)
    {
        var (hive, path) = Split(key);
        using (hive)
        {
            try { return hive.OpenSubKey(path, write); }
            catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
            {
                return write ? throw new UnauthorizedAccessException("This key needs an administrator: " + key, ex) : null;
            }
        }
    }

    public bool KeyExists(string key)
    {
        using var open = Open(key);
        return open is not null;
    }

    public IReadOnlyList<string> SubKeys(string key)
    {
        using var open = Open(key);
        try { return open?.GetSubKeyNames() ?? []; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return []; }
    }

    public IReadOnlyList<RegistryValue> Values(string key)
    {
        using var open = Open(key);
        if (open is null)
            return [];
        var values = new List<RegistryValue>();
        foreach (var name in open.GetValueNames())
            if (Read(open, name) is { } value)
                values.Add(value);
        return values;
    }

    public RegistryValue? Value(string key, string name)
    {
        using var open = Open(key);
        return open is null ? null : Read(open, name);
    }

    private static RegistryValue? Read(RegistryKey key, string name)
    {
        try
        {
            if (key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is not { } data)
                return null;
            return new RegistryValue(name, key.GetValueKind(name) switch
            {
                RegistryValueKind.String => RegistryKind.String,
                RegistryValueKind.ExpandString => RegistryKind.ExpandString,
                RegistryValueKind.DWord => RegistryKind.DWord,
                RegistryValueKind.QWord => RegistryKind.QWord,
                RegistryValueKind.MultiString => RegistryKind.MultiString,
                RegistryValueKind.Binary => RegistryKind.Binary,
                _ => RegistryKind.None,
            }, data);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return null;
        }
    }

    public DateTime? LastWrite(string key)
    {
        using var open = Open(key);
        if (open is null)
            return null;
        IntPtr no = IntPtr.Zero;
        return RegQueryInfoKeyW(open.Handle, no, no, no, no, no, no, no, no, no, no, out long written) == 0 ? DateTime.FromFileTimeUtc(written).ToLocalTime() : null;
    }

    public bool CanWrite(string key)
    {
        // Deleting a key takes the right to change the one it is in.
        try
        {
            using var open = Open(key[..key.LastIndexOf('\\')], write: true);
            return open is not null;
        }
        catch (UnauthorizedAccessException) { return false; }
    }

    public void DeleteKey(string key)
    {
        int at = key.LastIndexOf('\\');
        using var parent = Open(key[..at], write: true);
        parent?.DeleteSubKeyTree(key[(at + 1)..], throwOnMissingSubKey: false);
    }

    public void DeleteValue(string key, string name)
    {
        using var open = Open(key, write: true);
        open?.DeleteValue(name, throwOnMissingValue: false);
    }

    private static RegistryKey Create(string key)
    {
        var (hive, path) = Split(key);
        using (hive)
            return hive.CreateSubKey(path, writable: true) ?? throw new IOException("The key could not be made: " + key);
    }

    private static void Write(RegistryKey key, RegistryValue value) => key.SetValue(value.Name, value.Data, value.Kind switch
    {
        RegistryKind.String => RegistryValueKind.String,
        RegistryKind.ExpandString => RegistryValueKind.ExpandString,
        RegistryKind.DWord => RegistryValueKind.DWord,
        RegistryKind.QWord => RegistryValueKind.QWord,
        RegistryKind.MultiString => RegistryValueKind.MultiString,
        RegistryKind.Binary => RegistryValueKind.Binary,
        _ => RegistryValueKind.None,
    });

    public void SetValue(string key, RegistryValue value)
    {
        using var open = Create(key);
        Write(open, value);
    }

    public RegistryTree Export(string key)
    {
        var (hive, path) = Split(key);
        using (hive)
        {
            try
            {
                using var open = hive.OpenSubKey(path) ?? throw new IOException("It is gone already.");
                return Export(open, key);
            }
            catch (System.Security.SecurityException ex) { throw new UnauthorizedAccessException("A part of it can't be read, so there would be no whole backup.", ex); }
        }
    }

    private static RegistryTree Export(RegistryKey open, string key)
    {
        var tree = new RegistryTree { Path = key };
        foreach (var name in open.GetValueNames())
        {
            // Some kinds that only drivers use can't be written again as they were.
            if (open.GetValueKind(name) == RegistryValueKind.Unknown)
                throw new IOException("A part of it can't be kept, so there would be no whole backup.");
            tree.Values.Add(Read(open, name) ?? throw new IOException("A part of it can't be read, so there would be no whole backup."));
        }

        foreach (var name in open.GetSubKeyNames())
        {
            using var child = open.OpenSubKey(name);
            if (child is not null)
                tree.Keys.Add(Export(child, key + "\\" + name));
        }

        return tree;
    }

    public void Restore(RegistryTree tree)
    {
        using (var key = Create(tree.Path))
            foreach (var value in tree.Values)
                Write(key, value);
        foreach (var child in tree.Keys)
            Restore(child);
    }
}
