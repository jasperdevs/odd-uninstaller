using OddUninstaller.Engine;
using Xunit;

namespace OddUninstaller.Tests;

/// <summary>What must never be removed, whatever asks for it.</summary>
public class ProtectionTests
{
    [Theory]
    [InlineData("Program Files")]
    [InlineData("Program Files (x86)")]
    [InlineData("ProgramData")]
    [InlineData("Program Files/Microsoft")]
    [InlineData("Program Files/Common Files")]
    [InlineData("Program Files/Common Files/Microsoft Shared/x")]
    [InlineData("Program Files/WindowsApps/Foo")]
    [InlineData("Windows")]
    [InlineData("Windows/System32")]
    [InlineData("Windows/System32/foo.dll")]
    [InlineData("home")]
    [InlineData("home/me")]
    [InlineData("home/other/AppData/Local/Foo")]
    [InlineData("home/me/Documents")]
    [InlineData("home/me/Documents/Foo")]
    [InlineData("home/me/Desktop")]
    [InlineData("home/me/Desktop/notes.txt")]
    [InlineData("home/me/Downloads/setup.exe")]
    [InlineData("home/me/AppData")]
    [InlineData("home/me/AppData/Local")]
    [InlineData("home/me/AppData/Roaming")]
    [InlineData("home/me/AppData/Roaming/Microsoft")]
    [InlineData("home/me/AppData/Roaming/Microsoft/Protect/x")]
    [InlineData("home/me/AppData/Roaming/Adobe")]
    [InlineData("home/me/AppData/Local/Google")]
    [InlineData("home/me/AppData/Local/Temp")]
    [InlineData("home/me/AppData/Local/Packages")]
    [InlineData("home/me/AppData/Local/OddUninstaller")]
    [InlineData("home/me/AppData/Local/OddUninstaller/History/x.json")]
    public void KeepsOnWindows(string path)
    {
        using var system = new StandIn(SystemKind.Windows);
        // Something in it: an empty folder of a company is nobody's.
        system.Write(path + "/file");
        Assert.NotNull(system.Computer.Protection.Refuse(system.At(path)));
    }

    [Theory]
    [InlineData("Applications")]
    [InlineData("Library")]
    [InlineData("Library/LaunchDaemons")]
    [InlineData("System/Applications/Mail.app")]
    [InlineData("usr/local/bin/tool")]
    [InlineData("home/me/Library")]
    [InlineData("home/me/Library/Preferences")]
    [InlineData("home/me/Library/Keychains/login.keychain-db")]
    [InlineData("home/me/Library/Mobile Documents/x")]
    [InlineData("home/me/Library/Application Support")]
    [InlineData("home/me/Library/Application Support/Google")]
    [InlineData("home/me/Pictures/Photos.photoslibrary")]
    public void KeepsOnMac(string path)
    {
        using var system = new StandIn(SystemKind.Mac);
        system.Write(path + "/file");
        Assert.NotNull(system.Computer.Protection.Refuse(system.At(path)));
    }

    [Theory]
    [InlineData("usr/bin/foo")]
    [InlineData("etc/foo.conf")]
    [InlineData("var/lib/foo")]
    [InlineData("home/me/.config")]
    [InlineData("home/me/.config/dconf")]
    [InlineData("home/me/.config/systemd")]
    [InlineData("home/me/.local/share")]
    [InlineData("home/me/.local/share/applications")]
    [InlineData("home/me/.local/share/keyrings/x")]
    [InlineData("home/me/.ssh/id")]
    [InlineData("home/me/Downloads/holiday.zip")]
    public void KeepsOnLinux(string path)
    {
        using var system = new StandIn(SystemKind.Linux);
        system.Write(path + "/file");
        Assert.NotNull(system.Computer.Protection.Refuse(system.At(path)));
    }

    [Fact]
    public void RefusesPathsThatAreNotOne()
    {
        using var system = new StandIn(SystemKind.Windows);
        var protection = system.Computer.Protection;
        foreach (var path in new[] { "", " ", "Foo", Path.GetPathRoot(system.Folder)!, system.Folder, system.At("home/me/AppData/Roaming/Foo") + Path.DirectorySeparatorChar + ".." })
            Assert.NotNull(protection.Refuse(path));
        Assert.Null(protection.Refuse(system.At("home/me/AppData/Roaming/Foo")));
    }

    [Fact]
    public void RefusesWhatIsBehindALink()
    {
        using var system = new StandIn(SystemKind.Windows);
        string photos = system.Write("photos/holiday/1.jpg");
        string link = system.At("home/me/AppData/Roaming/Foo");
        if (!Links.Make(link, system.At("photos")))
            Assert.Skip("This account may not make links.");
        Assert.Null(system.Computer.Protection.Refuse(link)); // The link itself is only a link.
        Assert.NotNull(system.Computer.Protection.Refuse(Path.Combine(link, "holiday")));
        Assert.Equal(0, Files.Size(link));
        Assert.Empty(Files.AllFiles(link));
        Assert.True(File.Exists(photos));
    }

    [Theory]
    [InlineData(@"HKCU\Software")]
    [InlineData(@"HKLM\Software")]
    [InlineData(@"HKCU\Software\Microsoft")]
    [InlineData(@"HKCU\Software\Microsoft\Windows")]
    [InlineData(@"HKCU\Software\Microsoft\Office")]
    [InlineData(@"HKLM\Software\Classes")]
    [InlineData(@"HKLM\Software\Classes\.txt")]
    [InlineData(@"HKLM\Software\Classes\CLSID")]
    [InlineData(@"HKLM\Software\Classes\CLSID\{0}")]
    [InlineData(@"HKLM\Software\WOW6432Node")]
    [InlineData(@"HKLM\Software\Google")]
    [InlineData(@"HKLM\Software\Policies\Foo")]
    [InlineData(@"HKLM\SYSTEM")]
    [InlineData(@"HKLM\SYSTEM\CurrentControlSet\Services")]
    [InlineData(@"HKLM\SYSTEM\CurrentControlSet\Services\Foo\Parameters")]
    [InlineData(@"HKLM\Software\Microsoft\Windows\CurrentVersion\Uninstall")]
    [InlineData(@"HKLM\Software\Microsoft\Windows\CurrentVersion\Run")]
    [InlineData(@"HKCU\Software\Foo\Bar\Baz")]
    [InlineData(@"HKCU\Software\Foo\")]
    [InlineData(@"HKCU\Software\\Foo")]
    [InlineData(@"HKU\S-1-5\Software\Foo")]
    [InlineData("HKCU")]
    [InlineData("")]
    public void KeepsKeys(string key)
    {
        using var system = new StandIn(SystemKind.Windows);
        Assert.NotNull(system.Computer.Protection.RefuseKey(key));
    }

    [Theory]
    [InlineData(@"HKCU\Software\Foo")]
    [InlineData(@"HKLM\Software\Google\Foo")]
    [InlineData(@"HKLM\Software\Microsoft\Windows\CurrentVersion\Uninstall\Foo")]
    [InlineData(@"HKLM\SYSTEM\CurrentControlSet\Services\Foo")]
    [InlineData(@"HKCU\Software\Classes\Foo.Document")]
    public void LetsKeysOfAppsGo(string key)
    {
        using var system = new StandIn(SystemKind.Windows);
        Assert.Null(system.Computer.Protection.RefuseKey(key));
    }

    [Fact]
    public void KeepsWhatLinuxNeeds()
    {
        foreach (var name in new[] { "systemd", "linux-image-6.8.0-generic", "gnome-shell", "libc6", "sudo", "bash", "kernel-core", "grub2-common" })
            Assert.True(Protection.IsSystemPackage(name), name);
        Assert.False(Protection.IsSystemPackage("gimp"));
    }

    /// <summary>The last check does not trust the search: a job that asks for something else is refused too.</summary>
    [Fact]
    public async Task TheCleanerRefusesByItself()
    {
        using var system = new StandIn(SystemKind.Windows);
        string note = system.Write("home/me/Documents/note.txt");
        system.Registry.Add(@"HKCU\Software\Microsoft\Office");
        system.Registry.Add(@"HKLM\SYSTEM\CurrentControlSet\Services\Dnscache", ("ImagePath", @"%SystemRoot%\system32\svchost.exe -k NetworkService"));
        var results = await new Cleaner(system.Computer).RunAsync(new Job
        {
            Remove = [new JobItem(LeftoverKind.File, note), new JobItem(LeftoverKind.Folder, system.At("home/me/Documents")), new JobItem(LeftoverKind.RegistryKey, @"HKCU\Software\Microsoft\Office"), new JobItem(LeftoverKind.Service, "Dnscache"), new JobItem(LeftoverKind.ScheduledTask, @"\Microsoft\Windows\Defrag\ScheduledDefrag"), new JobItem(LeftoverKind.RegistryValue, @"HKCU\Environment::PATH")],
        }, default);
        Assert.All(results, result => Assert.False(result.Done));
        Assert.True(File.Exists(note));
        Assert.True(system.Registry.KeyExists(@"HKCU\Software\Microsoft\Office"));
        Assert.Empty(system.Commands.Ran);
    }
}

internal static class Links
{
    /// <summary>A junction on Windows, which needs no special rights, and a symbolic link elsewhere.</summary>
    public static bool Make(string link, string target)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(link)!);
        try
        {
            if (OperatingSystem.IsWindows())
            {
                var start = new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"") { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true };
                using var process = System.Diagnostics.Process.Start(start)!;
                process.StandardOutput.ReadToEnd();
                process.WaitForExit();
                return process.ExitCode == 0;
            }

            Directory.CreateSymbolicLink(link, target);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }
}
