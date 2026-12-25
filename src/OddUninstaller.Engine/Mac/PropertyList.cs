using System.Buffers.Binary;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace OddUninstaller.Engine.Mac;

/// <summary>Reads Info.plist and other property lists of macOS, written as XML or in the binary form.</summary>
public static class PropertyList
{
    public static Dictionary<string, object>? Read(string path)
    {
        try
        {
            var info = new FileInfo(path);
            return !info.Exists || info.Length > 8 << 20 ? null : Parse(File.ReadAllBytes(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    public static Dictionary<string, object>? Parse(byte[] data)
    {
        try
        {
            if (data.AsSpan().StartsWith("bplist00"u8))
                return new Binary(data).Read() as Dictionary<string, object>;
            using var stream = new MemoryStream(data);
            using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null });
            return XDocument.Load(reader).Root?.Elements().FirstOrDefault() is { } first ? FromXml(first) as Dictionary<string, object> : null;
        }
        catch (Exception ex) when (ex is XmlException or FormatException or ArgumentException or IndexOutOfRangeException or OverflowException or InvalidOperationException) { return null; }
    }

    private static object FromXml(XElement element)
    {
        switch (element.Name.LocalName)
        {
            case "dict":
                var all = new Dictionary<string, object>(StringComparer.Ordinal);
                var parts = element.Elements().ToList();
                for (int i = 0; i + 1 < parts.Count; i += 2)
                    all[parts[i].Value] = FromXml(parts[i + 1]);
                return all;
            case "array": return element.Elements().Select(FromXml).ToList();
            case "true": return true;
            case "false": return false;
            case "integer": return long.TryParse(element.Value, out var number) ? number : 0L;
            default: return element.Value;
        }
    }

    private sealed class Binary(byte[] data)
    {
        private int _offsetSize, _refSize;
        private long _table;
        private int _depth;

        public object? Read()
        {
            var end = data.AsSpan(data.Length - 32);
            _offsetSize = end[6];
            _refSize = end[7];
            long top = BinaryPrimitives.ReadInt64BigEndian(end[16..]);
            _table = BinaryPrimitives.ReadInt64BigEndian(end[24..]);
            return Item(top);
        }

        private long Number(long at, int size)
        {
            long value = 0;
            for (int i = 0; i < size; i++)
                value = value << 8 | data[at + i];
            return value;
        }

        private object? Item(long index)
        {
            if (++_depth > 64)
                throw new FormatException();
            try
            {
                long at = Number(_table + index * _offsetSize, _offsetSize);
                int kind = data[at] >> 4, low = data[at] & 15;
                long length = low;
                long body = at + 1;
                if (low == 15 && kind is >= 4 and not 8)
                {
                    int size = 1 << (data[body] & 15);
                    length = Number(body + 1, size);
                    body += 1 + size;
                }

                switch (kind)
                {
                    case 0: return low == 9;
                    case 1: return Number(body, 1 << low);
                    case 5: return Encoding.ASCII.GetString(data, checked((int)body), checked((int)length));
                    case 6: return Encoding.BigEndianUnicode.GetString(data, checked((int)body), checked((int)length * 2));
                    case 10:
                        var list = new List<object>();
                        for (long i = 0; i < length; i++)
                            if (Item(Number(body + i * _refSize, _refSize)) is { } one)
                                list.Add(one);
                        return list;
                    case 13:
                        var all = new Dictionary<string, object>(StringComparer.Ordinal);
                        for (long i = 0; i < length; i++)
                            if (Item(Number(body + i * _refSize, _refSize)) is string key && Item(Number(body + (length + i) * _refSize, _refSize)) is { } value)
                                all[key] = value;
                        return all;
                    default: return "";
                }
            }
            finally
            {
                _depth--;
            }
        }
    }

    public static string? Text(this Dictionary<string, object> list, string key) => list.TryGetValue(key, out var value) && value is string { Length: > 0 } text ? text : null;
}
