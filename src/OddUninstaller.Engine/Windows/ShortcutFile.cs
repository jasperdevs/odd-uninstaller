using System.Buffers.Binary;
using System.Text;

namespace OddUninstaller.Engine.Windows;

/// <summary>Reads what a .lnk file opens, from the file itself: Windows would try to repair a broken one.</summary>
public static class ShortcutFile
{
    public static string? Target(string path)
    {
        try
        {
            var info = new FileInfo(path);
            return info.Length is < 76 or > 1 << 20 ? null : Target(File.ReadAllBytes(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    public static string? Target(ReadOnlySpan<byte> file)
    {
        try
        {
            if (file.Length < 76 || BinaryPrimitives.ReadInt32LittleEndian(file) != 0x4C)
                return null;
            uint flags = BinaryPrimitives.ReadUInt32LittleEndian(file[20..]);
            int at = 76;
            if ((flags & 1) != 0)
                at += 2 + BinaryPrimitives.ReadUInt16LittleEndian(file[at..]);
            if ((flags & 2) != 0)
            {
                var link = file[at..];
                int header = BinaryPrimitives.ReadInt32LittleEndian(link[4..]);
                uint parts = BinaryPrimitives.ReadUInt32LittleEndian(link[8..]);
                if ((parts & 1) != 0)
                {
                    if (header >= 0x24)
                    {
                        string start = Wide(link[BinaryPrimitives.ReadInt32LittleEndian(link[0x1C..])..]), end = Wide(link[BinaryPrimitives.ReadInt32LittleEndian(link[0x20..])..]);
                        if (start.Length > 0)
                            return start + end;
                    }

                    string ansi = Narrow(link[BinaryPrimitives.ReadInt32LittleEndian(link[0x10..])..]) + Narrow(link[BinaryPrimitives.ReadInt32LittleEndian(link[0x18..])..]);
                    // Letters it could not write down became question marks.
                    return ansi.Length == 0 || ansi.Contains('?') || ansi.Contains('\uFFFD') ? null : ansi;
                }
            }
        }
        catch (Exception ex) when (ex is ArgumentOutOfRangeException or IndexOutOfRangeException) { }
        return null;
    }

    private static string Wide(ReadOnlySpan<byte> text)
    {
        int length = 0;
        while (length + 1 < text.Length && (text[length] != 0 || text[length + 1] != 0))
            length += 2;
        return Encoding.Unicode.GetString(text[..length]);
    }

    private static string Narrow(ReadOnlySpan<byte> text)
    {
        int length = text.IndexOf((byte)0);
        return Encoding.ASCII.GetString(length < 0 ? text : text[..length]);
    }

    /// <summary>The smallest shortcut that says where it leads. For the tests.</summary>
    public static byte[] Make(string target)
    {
        var wide = Encoding.Unicode.GetBytes(target + "\0");
        var link = new byte[0x24 + 2 + 2 + wide.Length];
        BinaryPrimitives.WriteInt32LittleEndian(link, link.Length);
        BinaryPrimitives.WriteInt32LittleEndian(link.AsSpan(4), 0x24);
        BinaryPrimitives.WriteInt32LittleEndian(link.AsSpan(8), 1);
        BinaryPrimitives.WriteInt32LittleEndian(link.AsSpan(0x10), 0x24);
        BinaryPrimitives.WriteInt32LittleEndian(link.AsSpan(0x18), 0x25);
        BinaryPrimitives.WriteInt32LittleEndian(link.AsSpan(0x1C), 0x28);
        BinaryPrimitives.WriteInt32LittleEndian(link.AsSpan(0x20), 0x26);
        wide.CopyTo(link, 0x28);
        var file = new byte[76 + link.Length];
        BinaryPrimitives.WriteInt32LittleEndian(file, 0x4C);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(20), 2);
        link.CopyTo(file, 76);
        return file;
    }
}
