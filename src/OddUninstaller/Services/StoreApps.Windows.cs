using System.IO;
using System.Runtime.InteropServices;
using OddUninstaller.Engine;
using OddUninstaller.Engine.Windows;
using Windows.ApplicationModel;
using Windows.Management.Deployment;

namespace OddUninstaller.Services;

/// <summary>Apps from the Microsoft Store, and others that are packaged like them, of the person who is signed in.</summary>
internal sealed class StoreApps : IStoreApps
{
    public IReadOnlyList<InstalledApp> List()
    {
        var apps = new List<InstalledApp>();
        IEnumerable<Package> packages;
        try
        {
            packages = new PackageManager().FindPackagesForUser("");
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or COMException)
        {
            Log.Error("store.list", ex);
            return apps;
        }

        foreach (var package in packages)
            try
            {
                if (Read(package) is { } app)
                    apps.Add(app);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or COMException or IOException or ArgumentException)
            {
                // A package that is half removed answers nothing about itself.
                Log.Write("INFO", "store.list", ex.Message, null);
            }

        return apps;
    }

    private static InstalledApp? Read(Package package)
    {
        // Parts of other apps, and what belongs to Windows and has no entry for people.
        if (package.IsFramework || package.IsResourcePackage || package.IsBundle || package.SignatureKind == PackageSignatureKind.System)
            return null;
        string name = package.DisplayName;
        if (string.IsNullOrWhiteSpace(name) || name.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase))
            return null;
        // Without an entry in the Start menu it is something that another app needs.
        if (package.GetAppListEntries().Count == 0)
            return null;
        var version = package.Id.Version;
        string? folder = package.InstalledLocation?.Path;
        return new InstalledApp
        {
            Id = "store:" + package.Id.FullName,
            Name = name,
            Source = AppSource.Store,
            Publisher = package.PublisherDisplayName is { Length: > 0 } publisher && !publisher.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase) ? publisher : null,
            Version = $"{version.Major}.{version.Minor}.{version.Build}.{version.Revision}",
            InstalledOn = package.InstalledDate.LocalDateTime is { Year: > 1980 } date ? date : null,
            Location = folder,
            IconPath = package.Logo is { IsFile: true } logo ? Largest(logo.LocalPath) : null,
            SystemName = package.Id.FamilyName,
        };
    }

    /// <summary>The logo comes in several sizes, named like Logo.scale-200.png, and often there is no plain one.</summary>
    private static string? Largest(string logo)
    {
        if (Path.GetDirectoryName(logo) is not { } folder || !Directory.Exists(folder))
            return null;
        string name = Path.GetFileNameWithoutExtension(logo), kind = Path.GetExtension(logo);
        return Directory.EnumerateFiles(folder, name + "*" + kind).Where(file => !Path.GetFileName(file).Contains("contrast", StringComparison.OrdinalIgnoreCase)).OrderByDescending(file => new FileInfo(file).Length).FirstOrDefault();
    }

    public async Task<UninstallOutcome> RemoveAsync(string packageFullName, CancellationToken stop)
    {
        try
        {
            var result = await new PackageManager().RemovePackageAsync(packageFullName).AsTask(stop);
            return result.ExtendedErrorCode is { } error ? new UninstallOutcome(false, error.HResult, result.ErrorText) : new UninstallOutcome(true, 0, null);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or COMException or ArgumentException)
        {
            return new UninstallOutcome(false, ex.HResult, ex.Message);
        }
    }
}
