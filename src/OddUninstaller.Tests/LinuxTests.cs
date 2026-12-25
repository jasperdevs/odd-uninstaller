using OddUninstaller.Engine;
using OddUninstaller.Engine.Linux;
using Xunit;

namespace OddUninstaller.Tests;

public class LinuxTests
{
    private static string Entry(string name, string exec, string more = "") => $"[Desktop Entry]\nType=Application\nName={name}\nName[de]=Anders\nExec={exec}\nIcon=x\n{more}\n[Desktop Action New]\nName=New window\n";

    private static StandIn Debian()
    {
        var system = new StandIn(SystemKind.Linux);
        system.Write("usr/share/applications/inkwell.desktop", Entry("Inkwell", "inkwell %U"));
        system.Write("usr/share/applications/org.gnome.Shell.desktop", Entry("Shell", "gnome-shell"));
        system.Write("usr/share/applications/hidden.desktop", Entry("Hidden", "x", "NoDisplay=true"));
        system.Commands.Installed.UnionWith(["apt-get", "dpkg-query"]);
        system.Commands.Answer("dpkg-query -S", "inkwell: /usr/share/applications/inkwell.desktop\ngnome-shell: /usr/share/applications/org.gnome.Shell.desktop\n");
        system.Commands.Answer("dpkg-query -W -f ${Package}", "inkwell\t1.2-3\t2048\tno\toptional\tinstalled\ngnome-shell\t46\t100\tno\toptional\tinstalled\n");
        system.Commands.Answer("apt-get -s remove inkwell", "NOTE\nRemv inkwell [1.2-3]\n");
        return system;
    }

    [Fact]
    public async Task RemovesAPackageWithTheCommandOfTheSystem()
    {
        using var system = Debian();
        system.Commands.Answer("admin apt-get remove -y -- inkwell", "");
        system.Commands.Answer("dpkg-query -W -f ${db:Status-Status} inkwell", "config-files");
        system.Commands.Answer("admin apt-get purge -y -- inkwell", "");
        system.Write("home/me/.config/inkwell/x");
        system.Write("home/me/.cache/Inkwell/x");
        system.Write("home/me/.config/inkwell-theme/x");
        system.Write("home/me/.config/autostart/inkwell.desktop", Entry("Inkwell", "/usr/bin/inkwell --hidden"));
        var apps = await system.Engine.ListAsync();
        Assert.Equal(["Inkwell", "Shell"], apps.Select(app => app.Name));
        Assert.Equal("Your system needs it.", apps[1].ProtectedBecause);
        var app = apps[0];
        Assert.Equal(2048 * 1024, app.SizeBytes);
        Assert.Empty((await system.Engine.PlanAsync(app)).AlsoRemoved);
        Assert.True((await system.Engine.RemoveAsync(app, false)).Removed);
        var found = await system.Engine.FindLeftoversAsync(await system.Engine.RememberAsync(app), apps);
        var sure = found.Where(one => one.Confidence == Confidence.Sure).ToList();
        Assert.Equal([LeftoverKind.Folder, LeftoverKind.Folder, LeftoverKind.StartupEntry], sure.Select(one => one.Kind));
        // The settings for the whole computer are deleted for good, so somebody has to choose them.
        var settings = found.Single(one => one.Kind == LeftoverKind.PackageSettings);
        Assert.Equal("inkwell-theme", Path.GetFileName(Assert.Single(found.Except(sure), one => one != settings).Path));
        var entry = await system.Engine.CleanAsync(app, [.. sure, settings], true, apps);
        Assert.All(entry.Items, item => Assert.Null(item.Error));
        Assert.Equal(["inkwell"], entry.Items.Where(item => !UninstallEngine.CanUndo(item)).Select(item => item.Path));
        Assert.Contains("admin apt-get purge -y -- inkwell", system.Commands.Ran);
        Assert.True(Directory.Exists(system.At("home/me/.config/inkwell-theme")));
    }

    [Fact]
    public async Task NeverBreaksTheSystem()
    {
        using var system = Debian();
        system.Commands.Answer("apt-get -s remove inkwell", "Remv ubuntu-extras [1]\nRemv systemd [255]\nRemv inkwell [1.2-3]\n");
        var app = (await system.Engine.ListAsync())[0];
        var outcome = await system.Engine.RemoveAsync(app, false);
        Assert.False(outcome.Removed);
        Assert.Contains("systemd", outcome.Message);
        Assert.False((await system.Engine.RemoveAsync((await system.Engine.ListAsync())[1], false)).Removed);
        Assert.DoesNotContain(system.Commands.Ran, line => line.StartsWith("admin", StringComparison.Ordinal));
        system.Commands.Answer("apt-get -s remove inkwell", "Remv inkwell-plugins [1]\nRemv inkwell [1.2-3]\n");
        Assert.Equal(["inkwell-plugins"], (await system.Engine.PlanAsync(app)).AlsoRemoved);
    }

    [Fact]
    public async Task ListsPackagesOfFedoraAndArch()
    {
        using var fedora = new StandIn(SystemKind.Linux);
        fedora.Write("usr/share/applications/inkwell.desktop", Entry("Inkwell", "inkwell"));
        fedora.Commands.Installed.UnionWith(["rpm", "dnf"]);
        fedora.Commands.Answer("rpm -qf", "inkwell\t/usr/bin/inkwell\ninkwell\t/usr/share/applications/inkwell.desktop\n");
        fedora.Commands.Answer("rpm -q --qf", "inkwell\t1.2-3.fc40\t5000\t1700000000\tFedora Project\n");
        fedora.Commands.Answer("rpm -e --test inkwell", "", 1, "error: Failed dependencies:\n\tinkwell is needed by (installed) inkwell-extras-1.0\n");
        var app = Assert.Single(await fedora.Engine.ListAsync());
        Assert.Equal((5000L, "Fedora Project"), (app.SizeBytes!.Value, app.Publisher));
        Assert.Equal("Other packages need it: inkwell-extras-1.0", (await fedora.Engine.PlanAsync(app)).Refused);

        using var arch = new StandIn(SystemKind.Linux);
        arch.Write("usr/share/applications/inkwell.desktop", Entry("Inkwell", "inkwell"));
        arch.Commands.Answer("pacman -Qo", "/usr/share/applications/inkwell.desktop is owned by inkwell 1.2-3\n");
        arch.Commands.Answer("pacman -Qi", "Name            : inkwell\nVersion         : 1.2-3\nInstalled Size  : 12.50 MiB\nInstall Date    : Mon 02 Jun 2025 10:00:00 AM UTC\n\n");
        arch.Commands.Answer("pacman -Rp", "inkwell\n");
        arch.Commands.Answer("admin pacman -R --noconfirm -- inkwell", "");
        app = Assert.Single(await arch.Engine.ListAsync());
        Assert.Equal((long)(12.5 * 1024 * 1024), app.SizeBytes);
        Assert.True((await arch.Engine.RemoveAsync(app, false)).Removed);
    }

    [Fact]
    public async Task ListsFlatpaksAndSnaps()
    {
        using var system = new StandIn(SystemKind.Linux);
        system.Commands.Answer("flatpak list", "org.inklabs.Inkwell\tInkwell\t1.2\t12.5\u00A0MB\tuser\tflathub\n");
        system.Commands.Answer("flatpak uninstall -y --user org.inklabs.Inkwell", "");
        system.Commands.Answer("snap list", "Name    Version  Rev  Tracking  Publisher  Notes\ncore22  2024  1  latest/stable  canonical**  base\nsketch  1.0  12  latest/stable  someone  -\nsnapd  2.6  1  latest/stable  canonical**  snapd\n");
        system.Write("home/me/.var/app/org.inklabs.Inkwell/data/x");
        system.Write("home/me/.config/Inkwell/x");
        var apps = await system.Engine.ListAsync();
        Assert.Equal(["Inkwell", "sketch"], apps.Select(app => app.Name));
        Assert.Equal(12_500_000, apps[0].SizeBytes);
        Assert.True((await system.Engine.RemoveAsync(apps[0], false)).Removed);
        // The settings outside of its place are those of another Inkwell.
        Assert.Equal("org.inklabs.Inkwell", Path.GetFileName(Assert.Single(await system.Engine.FindLeftoversAsync(await system.Engine.RememberAsync(apps[0]), apps)).Path));
    }

    [Fact]
    public async Task RemovesAnAppImageWithItsMenuEntry()
    {
        using var system = new StandIn(SystemKind.Linux);
        string file = system.Write("home/me/Downloads/Inkwell-1.2.3-x86_64.AppImage");
        system.Write("home/me/.local/share/applications/inkwell.desktop", Entry("Inkwell", $"\"{file.Replace("\\", "\\\\")}\" %U"));
        var app = Assert.Single(await system.Engine.ListAsync());
        Assert.Equal(("Inkwell", "1.2.3"), (app.Name, app.Version));
        var found = system.Leftovers(app);
        Assert.Equal([LeftoverKind.File, LeftoverKind.Shortcut], found.Select(one => one.Kind));
        var entry = await system.Engine.CleanAsync(app, found, true, [app]);
        Assert.False(File.Exists(file));
        await system.Engine.UndoAsync(entry);
        Assert.True(File.Exists(file));
    }

    [Theory]
    [InlineData("env A=b /opt/x/y --z", "/opt/x/y")]
    [InlineData("\"/opt/a b/y\" %U", "/opt/a b/y")]
    [InlineData("y", "y")]
    public void ReadsCommands(string exec, string program) => Assert.Equal(program, new DesktopEntry("", "", exec, null, false).Program);

    [Fact]
    public void WritesTheTrashAsTheDesktopReadsIt()
    {
        using var system = new StandIn(SystemKind.Linux);
        var trash = new XdgTrash(system.Paths);
        string file = system.Write("home/me/.config/Ink well/ü.txt", "a");
        string kept = trash.Move(Path.GetDirectoryName(file)!);
        Assert.False(File.Exists(file));
        string note = Path.Combine(system.Paths.DataHome, "Trash", "info", "Ink well.trashinfo");
        Assert.Contains("Ink%20well", File.ReadAllText(note));
        system.Write("home/me/.config/Ink well/ü.txt", "b");
        Assert.EndsWith("Ink well 2", trash.Move(Path.GetDirectoryName(file)!));
        trash.Restore(kept, Path.GetDirectoryName(file)!);
        Assert.Equal("a", File.ReadAllText(file));
        Assert.False(File.Exists(note));
    }

    [Theory, InlineData(true), InlineData(false)]
    public void TheTrashTakesALinkAsItIs(bool leadsSomewhere)
    {
        using var system = new StandIn(SystemKind.Linux);
        string photo = system.Write("photos/1.jpg"), link = system.At("home/me/.config/inkwell");
        Directory.CreateDirectory(Path.GetDirectoryName(link)!);
        if (OperatingSystem.IsWindows() || !Links.Make(link, system.At(leadsSomewhere ? "photos" : "nowhere")))
            Assert.Skip("Links of Linux and macOS.");
        var trash = new XdgTrash(system.Paths);
        string kept = trash.Move(link);
        Assert.False(Files.Exists(link));
        Assert.True(Files.IsLink(kept));
        trash.Restore(kept, link);
        Assert.True(Files.IsLink(link));
        Assert.True(File.Exists(photo));
    }
}
