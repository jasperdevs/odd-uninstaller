using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using OddUninstaller.Engine;

namespace OddUninstaller.Services;

internal sealed partial class AppIcons
{
    private const int Pixels = 64;

    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "PrivateExtractIconsW")]
    private static extern uint PrivateExtractIcons(string file, int index, int width, int height, nint[] icons, uint[]? ids, uint count, uint flags);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(nint icon);

    private static partial ImageSource? Read(InstalledApp app)
    {
        if (app.IconPath is { Length: > 0 } said)
        {
            string text = Environment.ExpandEnvironmentVariables(said.Trim().Trim('"'));
            int index = 0, comma = text.LastIndexOf(',');
            if (comma > 0 && int.TryParse(text[(comma + 1)..], out int number))
                (text, index) = (text[..comma].Trim().Trim('"'), number);
            if (Path.GetExtension(text).ToLowerInvariant() is ".png" or ".jpg")
                return Picture(text);
            if (File.Exists(text) && Extract(text, index) is { } icon)
                return icon;
        }

        // Without one of its own it is that of the program.
        return app.Location is { } folder && app.Source != AppSource.Store
            ? app.Programs.Select(name => Path.Combine(folder, name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name : name + ".exe")).Where(File.Exists).Take(3).Select(file => Extract(file, 0)).FirstOrDefault(one => one is not null)
            : null;
    }

    private static BitmapImage? Picture(string file)
    {
        if (!File.Exists(file))
            return null;
        var picture = new BitmapImage();
        using var stream = File.OpenRead(file);
        picture.BeginInit();
        picture.CacheOption = BitmapCacheOption.OnLoad;
        picture.DecodePixelWidth = Pixels;
        picture.StreamSource = stream;
        picture.EndInit();
        picture.Freeze();
        return picture;
    }

    private static BitmapSource? Extract(string file, int index)
    {
        var icons = new nint[1];
        if (PrivateExtractIcons(file, index, Pixels, Pixels, icons, null, 1, 0) is 0 or uint.MaxValue || icons[0] == 0)
            return null;
        try
        {
            var picture = Imaging.CreateBitmapSourceFromHIcon(icons[0], Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            picture.Freeze();
            return picture;
        }
        finally
        {
            DestroyIcon(icons[0]);
        }
    }
}
