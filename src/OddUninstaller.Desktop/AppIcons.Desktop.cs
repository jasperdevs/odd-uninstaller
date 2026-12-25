using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using OddUninstaller.Engine;

namespace OddUninstaller.Services;

internal sealed partial class AppIcons
{
    private const int Pixels = 64;
    private static readonly string[] Sizes = ["64x64", "96x96", "128x128", "256x256", "48x48", "512x512", "scalable", "32x32"];

    private static partial ImageSource? Read(InstalledApp app)
    {
        if (app.IconPath is not { Length: > 0 } said)
            return null;
        if (OperatingSystem.IsMacOS())
        {
            string file = File.Exists(said) ? said : said + ".icns";
            return File.Exists(file) && FromIcns(File.ReadAllBytes(file)) is { } png ? Decode(png) : null;
        }

        return (Path.IsPathRooted(said) ? File.Exists(said) ? said : null : Find(Path.GetFileNameWithoutExtension(said) is { Length: > 0 } name && Path.GetExtension(said) is ".png" or ".svg" or ".xpm" ? Path.GetFileNameWithoutExtension(said) : said)) is { } found ? Load(found) : null;
    }

    private static BitmapFrame Decode(byte[] picture) => BitmapFrame.Create(new MemoryStream(picture));

    /// <summary>The picture in an .icns that is nearest to the size that is needed. Since 2009 they are PNG files.</summary>
    internal static byte[]? FromIcns(byte[] file)
    {
        if (file.Length < 8 || !file.AsSpan(0, 4).SequenceEqual("icns"u8))
            return null;
        byte[]? best = null;
        int bestWidth = 0;
        for (int at = 8; at + 8 <= file.Length;)
        {
            int length = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(at + 4));
            if (length < 8 || at + length > file.Length)
                break;
            var part = file.AsSpan(at + 8, length - 8);
            if (part.Length > 24 && part[0] == 0x89 && part[1] == 'P')
            {
                int width = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(part[16..]);
                if (best is null || (width >= Pixels ? bestWidth < Pixels || width < bestWidth : width > bestWidth))
                    (best, bestWidth) = (part.ToArray(), width);
            }

            at += length;
        }

        return best;
    }

    /// <summary>Where the icon themes of Linux have an icon with this name.</summary>
    private static string? Find(string name)
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string[] roots = [Path.Combine(home, ".local/share/icons"), "/usr/share/icons", "/usr/local/share/icons", "/var/lib/flatpak/exports/share/icons", "/var/lib/snapd/desktop/icons"];
        foreach (var root in roots)
            foreach (var theme in new[] { "hicolor", "Adwaita", "breeze" })
                foreach (var size in Sizes)
                    foreach (var kind in new[] { ".png", ".svg" })
                        if (Path.Combine(root, theme, size, "apps", name + kind) is var file && File.Exists(file))
                            return file;
        return new[] { ".png", ".svg", ".xpm" }.Select(kind => "/usr/share/pixmaps/" + name + kind).FirstOrDefault(File.Exists);
    }

    private static BitmapFrame? Load(string file)
    {
        if (Path.GetExtension(file) is ".png")
            return Decode(File.ReadAllBytes(file));
        // Skia reads no SVG. The library that every desktop of Linux has for its icons does.
        nint error = 0;
        nint picture = gdk_pixbuf_new_from_file_at_size(file, Pixels, Pixels, ref error);
        if (picture == 0)
        {
            if (error != 0)
                g_error_free(error);
            return null;
        }

        try
        {
            if (!gdk_pixbuf_save_to_bufferv(picture, out nint data, out nint length, "png", 0, 0, ref error))
                return null;
            var png = new byte[length];
            Marshal.Copy(data, png, 0, (int)length);
            g_free(data);
            return Decode(png);
        }
        finally
        {
            g_object_unref(picture);
        }
    }

    [DllImport("libgdk_pixbuf-2.0.so.0")]
    private static extern nint gdk_pixbuf_new_from_file_at_size([MarshalAs(UnmanagedType.LPUTF8Str)] string file, int width, int height, ref nint error);

    [DllImport("libgdk_pixbuf-2.0.so.0")]
    private static extern bool gdk_pixbuf_save_to_bufferv(nint picture, out nint data, out nint length, [MarshalAs(UnmanagedType.LPUTF8Str)] string kind, nint keys, nint values, ref nint error);

    [DllImport("libgobject-2.0.so.0")]
    private static extern void g_object_unref(nint what);

    [DllImport("libglib-2.0.so.0")]
    private static extern void g_free(nint what);

    [DllImport("libglib-2.0.so.0")]
    private static extern void g_error_free(nint what);
}
