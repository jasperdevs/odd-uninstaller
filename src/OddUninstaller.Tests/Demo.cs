using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using OddUninstaller.Engine;

namespace OddUninstaller.Tests;

/// <summary>A made-up computer with made-up apps, for the pictures of the windows. Nothing in it exists.</summary>
internal static class Demo
{
    public static DateTime Now { get; } = new(2026, 12, 18, 14, 30, 0);

    public sealed record App(string Name, string Publisher, string Version, double Megabytes, int InstalledDaysAgo, int? UsedDaysAgo, uint Color);

    public static IReadOnlyList<App> Apps { get; } =
    [
        new("Aperture Notes", "Northwind Studio", "4.2.1", 214, 41, 0, 0xF2B632),
        new("Bluebird Mail", "Bluebird Software", "12.0.3", 388, 320, 1, 0x2F7BEA),
        new("Cadence Player", "Halftone Audio", "2.8", 96, 512, 34, 0x9B59E0),
        new("Driftwood", "Tidepool Games", "1.14.2", 18_430, 88, 61, 0x1F8A70),
        new("Fieldbook", "Granite Labs", "3.6.0", 142, 7, 3, 0xD9534F),
        new("Hexagon CAD", "Hexagon Tools", "2026.1", 6_912, 190, 122, 0x3D4F66),
        new("Inkwell", "Inkwell Labs", "2.1.0", 327, 604, 288, 0x24435C),
        new("Kiln Editor", "Potter & Co", "5.0.8", 451, 26, 0, 0xE2703A),
        new("Lantern VPN", "Lantern Networks", "1.9.4", 58, 233, null, 0x0FA3B1),
        new("Meridian Maps", "Meridian", "7.3", 1_240, 402, 199, 0x4C9F38),
        new("Papercut Scanner", "Papercut Imaging", "3.1.7", 76, 710, 455, 0x7A5C46),
        new("Quillstone", "Quillstone Press", "0.9.2", 183, 12, 2, 0xB8336A),
        new("Sundial", "Brass & Glass", "6.4", 24, 830, 15, 0xC9952B),
    ];

    public static StandIn Create(SystemKind kind)
    {
        var system = new StandIn(kind, Now);
        switch (kind)
        {
            case SystemKind.Windows: Windows(system); break;
            case SystemKind.Mac: Mac(system); break;
            default: Linux(system); break;
        }

        return system;
    }

    /// <summary>Where the app keeps its things on a real computer.</summary>
    public static string Data(SystemKind kind) => kind switch
    {
        SystemKind.Windows => @"C:\Users\Sam\AppData\Local\OddUninstaller",
        SystemKind.Mac => "~/Library/Application Support/OddUninstaller",
        _ => "~/.local/share/OddUninstaller",
    };

    /// <summary>A path as it would be on a real computer.</summary>
    public static string Shown(StandIn system, string path)
    {
        if (!path.StartsWith(system.Folder, StringComparison.OrdinalIgnoreCase))
            return path;
        string inside = path[system.Folder.Length..];
        return system.Paths.Kind == SystemKind.Windows ? "C:" + inside.Replace(@"\home\me\", @"\Users\Sam\") : inside.Replace('\\', '/').Replace("/home/me/", "~/");
    }

    private static void Windows(StandIn system)
    {
        foreach (var app in Apps)
        {
            string place = system.Make("Program Files/" + app.Name);
            system.Write($"Program Files/{app.Name}/{app.Name.Replace(" ", "")}.exe");
            system.Write($"Program Files/{app.Name}/uninstall.exe");
            system.Registry.Add($@"HKLM\{StandIn.Uninstall}{app.Name}", ("DisplayName", app.Name), ("Publisher", app.Publisher), ("InstallLocation", place), ("UninstallString", $"\"{Path.Combine(place, "uninstall.exe")}\""),
                ("DisplayVersion", app.Version), ("EstimatedSize", (int)(app.Megabytes * 1024)), ("InstallDate", Now.AddDays(-app.InstalledDaysAgo).ToString("yyyyMMdd", CultureInfo.InvariantCulture)));
            if (app.UsedDaysAgo is { } days)
            {
                var record = new byte[72];
                BitConverter.TryWriteBytes(record.AsSpan(60), Now.AddDays(-days).ToFileTimeUtc());
                system.Registry.Add(@"HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\UserAssist\{1}\Count", (Engine.Windows.WindowsApps.Rot13(Path.Combine(place, app.Name.Replace(" ", "") + ".exe")), record));
            }
        }

        system.Runner.Uninstall = (program, _) =>
        {
            string folder = Path.GetDirectoryName(program)!, name = Path.GetFileName(folder);
            Directory.Delete(folder, true);
            system.Registry.DeleteKey($@"HKLM\{StandIn.Uninstall}{name}");
            return new UninstallOutcome(true, 0, null);
        };
        Large(system, "home/me/AppData/Local/Inkwell/Cache/data.bin", 214);
        Large(system, "home/me/AppData/Roaming/Inkwell Labs/Inkwell/library.db", 38);
        Large(system, "home/me/AppData/Roaming/Inkwell Themes/themes.zip", 4);
        Large(system, "ProgramData/Inkwell/updates.bin", 61);
        system.Write("home/me/AppData/Local/Inkwell Labs/Inkwell/log.txt");
        system.Registry.Add(@"HKCU\Software\Inkwell Labs\Inkwell", ("Theme", "dark"));
        system.Registry.Add(@"HKCU\Software\Microsoft\Windows\CurrentVersion\Run", ("Inkwell", $"\"{system.At("Program Files/Inkwell/Inkwell.exe")}\" --hidden"));
        system.WriteShortcut("home/me/AppData/Roaming/Microsoft/Windows/Start Menu/Programs/Inkwell.lnk", system.At("Program Files/Inkwell/Inkwell.exe"));

        // Two that somebody just deleted.
        string saltmarsh = system.At("Program Files/Saltmarsh/Saltmarsh.exe"), wren = system.At("home/me/AppData/Local/Programs/Wren Chat/Wren.exe");
        system.WriteShortcut("home/me/Desktop/Saltmarsh.lnk", saltmarsh);
        system.Registry.Add(@"HKCU\Software\Microsoft\Windows\CurrentVersion\Run", ("Saltmarsh", $"\"{saltmarsh}\" --tray"));
        foreach (var kind in new[] { "Map", "Tide", "Chart", "Log", "Route" })
            system.Registry.Add($@"HKCU\Software\Classes\Saltmarsh.{kind}\shell\open\command", ("", $"\"{saltmarsh}\" \"%1\""));
        Large(system, "home/me/AppData/Roaming/Saltmarsh/tides.db", 126);
        system.Make("home/me/AppData/Local/Programs");
        system.WriteShortcut("home/me/AppData/Roaming/Microsoft/Windows/Start Menu/Programs/Wren Chat.lnk", wren);
        Large(system, "home/me/AppData/Roaming/Wren Chat/history.db", 41);
    }

    private static void Mac(StandIn system)
    {
        foreach (var app in Apps)
        {
            string id = "com." + Key(app.Publisher) + "." + Key(app.Name);
            system.Write($"Applications/{app.Name}.app/Contents/Info.plist", $"""<?xml version="1.0"?><plist version="1.0"><dict><key>CFBundleIdentifier</key><string>{id}</string><key>CFBundleShortVersionString</key><string>{app.Version}</string></dict></plist>""");
            Large(system, $"Applications/{app.Name}.app/Contents/MacOS/{app.Name}", app.Megabytes);
            Directory.SetCreationTime(system.At($"Applications/{app.Name}.app"), Now.AddDays(-app.InstalledDaysAgo));
        }

        // In the order it was asked, which is that of the folder and another one on every system.
        system.Commands.Answering = (command, arguments) => command == "mdfind" ? arguments[0].Contains("saltmarsh", StringComparison.OrdinalIgnoreCase) || arguments[0].Contains("wren", StringComparison.OrdinalIgnoreCase) ? "" : "/Applications/Here.app" : command != "mdls" ? null : string.Join('\0', arguments.Skip(3).Select(path =>
            Apps.FirstOrDefault(app => app.Name == Path.GetFileNameWithoutExtension(path))?.UsedDaysAgo is { } days ? Now.AddDays(-days).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " +0000" : "(null)"));
        const string library = "home/me/Library/";
        Large(system, library + "Application Support/Inkwell/library.db", 38);
        Large(system, library + "Caches/com.inkwelllabs.inkwell/Cache.db", 214);
        Large(system, library + "Application Support/Inkwell Themes/themes.zip", 4);
        system.Write(library + "Preferences/com.inkwelllabs.inkwell.plist");
        system.Write(library + "Saved Application State/com.inkwelllabs.inkwell.savedState/window.data");
        system.Write(library + "Logs/Inkwell/today.log");
        system.Write(library + "LaunchAgents/com.inkwelllabs.inkwell.helper.plist");
        Large(system, library + "Containers/org.tidewater.saltmarsh/Data/tides.db", 126);
        system.Write(library + "Saved Application State/org.tidewater.saltmarsh.savedState/window.data");
        Large(system, library + "WebKit/chat.wren.Wren/data.db", 41);
    }

    private static void Linux(StandIn system)
    {
        var owners = new StringBuilder();
        var details = new StringBuilder();
        foreach (var app in Apps)
        {
            string name = app.Name.ToLowerInvariant().Replace(' ', '-');
            system.Write($"usr/share/applications/{name}.desktop", $"[Desktop Entry]\nType=Application\nName={app.Name}\nExec={name} %U\nIcon={name}\n");
            owners.Append($"{name}: /usr/share/applications/{name}.desktop\n");
            details.Append($"{name}\t{app.Version}\t{(long)(app.Megabytes * 1024)}\tno\toptional\tinstalled\n");
            system.Commands.Answer($"apt-get -s remove {name}", $"Remv {name} [{app.Version}]\n");
            system.Commands.Answer($"admin apt-get remove -y -- {name}", "");
        }

        system.Commands.Installed.UnionWith(["apt-get", "dpkg-query"]);
        system.Commands.Answer("dpkg-query -S", owners.ToString());
        system.Commands.Answer("dpkg-query -W -f ${Package}", details.ToString());
        system.Commands.Answer("dpkg-query -W -f ${db:Status-Status} inkwell", "config-files");
        system.Commands.Answer("admin apt-get purge -y -- inkwell", "");
        system.Commands.Running = line =>
        {
            if (line == "admin apt-get remove -y -- inkwell")
                File.Delete(system.At("usr/share/applications/inkwell.desktop"));
        };
        Large(system, "home/me/.local/share/inkwell/library.db", 38);
        Large(system, "home/me/.cache/inkwell/cache.db", 214);
        Large(system, "home/me/.config/inkwell-themes/themes.zip", 4);
        system.Write("home/me/.config/inkwell/settings.toml");
        system.Make("home/me/Apps");
        system.Write("home/me/Apps/Tide Table.AppImage", "something else");
        system.Write("home/me/.local/share/applications/saltmarsh.desktop", $"[Desktop Entry]\nType=Application\nName=Saltmarsh\nExec={system.At("home/me").Replace('\\', '/')}/Apps/Saltmarsh.AppImage %U\n");
        system.Write("home/me/.config/autostart/saltmarsh.desktop", $"[Desktop Entry]\nType=Application\nName=Saltmarsh\nExec={system.At("home/me").Replace('\\', '/')}/Apps/Saltmarsh.AppImage --tray\n");
        Large(system, "home/me/.local/share/saltmarsh/tides.db", 126);
        system.Write("home/me/.config/autostart/inkwell.desktop", "[Desktop Entry]\nType=Application\nName=Inkwell\nExec=/usr/bin/inkwell --hidden\n");
    }

    private static string Key(string name) => new([.. name.ToLowerInvariant().Where(char.IsLetterOrDigit)]);

    /// <summary>A file that says it is this large, and takes no room.</summary>
    private static void Large(StandIn system, string file, double megabytes)
    {
        string path = system.Write(file, "");
        using var stream = File.OpenWrite(path);
        if (OperatingSystem.IsWindows() && !DeviceIoControl(stream.SafeFileHandle, 0x900C4, 0, 0, 0, 0, out _, 0))
            return; // rather too small than really gigabytes
        stream.SetLength((long)(megabytes * 1000 * 1000));
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool DeviceIoControl(Microsoft.Win32.SafeHandles.SafeFileHandle file, uint code, nint input, int inputLength, nint output, int outputLength, out int returned, nint overlapped);
}
