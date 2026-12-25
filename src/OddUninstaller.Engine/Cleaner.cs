using OddUninstaller.Engine.Windows;

namespace OddUninstaller.Engine;

/// <summary>
/// Work that is done in one go: remove these, or put these back. The same class runs in the app and in the part that is
/// started as an administrator, and checks everything again in both.
/// </summary>
public sealed record Job
{
    public List<JobItem> Remove { get; init; } = [];
    public List<JobItem> Restore { get; init; } = [];
}

/// <param name="Backup">The content of the backup, for what is put back from one.</param>
public sealed record JobItem(LeftoverKind Kind, string Path, string? KeptAt = null, RegistryTree? Tree = null, ValueBackup? Value = null, TaskBackup? Task = null, string? Detail = null);

/// <param name="Denied">Only an administrator may do it.</param>
public sealed record JobResult(string Path, LeftoverKind Kind, bool Done, string? KeptAt = null, string? Error = null, bool Denied = false);

public sealed class Cleaner(Computer computer)
{
    private const string ServicesKey = @"HKLM\SYSTEM\CurrentControlSet\Services\";

    public async Task<List<JobResult>> RunAsync(Job job, CancellationToken stop, Action<JobItem>? starting = null)
    {
        var results = new List<JobResult>();
        // Services and tasks first, so that nothing starts again or is in use when its files go.
        foreach (var item in job.Remove.OrderBy(item => item.Kind switch { LeftoverKind.Service => 0, LeftoverKind.ScheduledTask => 1, LeftoverKind.StartupEntry => 2, _ => 3 }))
        {
            starting?.Invoke(item);
            results.Add(stop.IsCancellationRequested ? new JobResult(item.Path, item.Kind, false, Error: "It was stopped.") : await TryAsync(item, () => RemoveAsync(item)).ConfigureAwait(false));
        }

        foreach (var item in job.Restore)
        {
            starting?.Invoke(item);
            results.Add(await TryAsync(item, () => RestoreAsync(item)).ConfigureAwait(false));
        }

        return results;
    }

    private static async Task<JobResult> TryAsync(JobItem item, Func<Task<string?>> work)
    {
        try
        {
            return new JobResult(item.Path, item.Kind, true, KeptAt: await work().ConfigureAwait(false));
        }
        catch (UnauthorizedAccessException)
        {
            return new JobResult(item.Path, item.Kind, false, Error: "It needs an administrator.", Denied: true);
        }
        catch (RefusedException ex)
        {
            return new JobResult(item.Path, item.Kind, false, Error: ex.Message);
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or InvalidOperationException or NotSupportedException or System.ComponentModel.Win32Exception or System.Runtime.InteropServices.COMException)
        {
            return new JobResult(item.Path, item.Kind, false, Error: ex.Message, Denied: ex.Message == "Windows does not allow it.");
        }
    }

    private sealed class RefusedException(string reason) : Exception(reason);

    private static void Check(string? refusal)
    {
        if (refusal is not null)
            throw new RefusedException(refusal);
    }

    internal static (string Key, string Name) SplitValue(string path) => path.IndexOf("::", StringComparison.Ordinal) is > 0 and var at ? (path[..at], path[(at + 2)..]) : throw new ArgumentException("Not a value: " + path);

    private async Task<string?> RemoveAsync(JobItem item)
    {
        switch (item.Kind)
        {
            case LeftoverKind.StartupEntry when item.Path.StartsWith("HK", StringComparison.Ordinal):
            case LeftoverKind.RegistryValue:
                var (key, name) = SplitValue(item.Path);
                Check(computer.Protection.RefuseValue(key, name));
                computer.Registry.DeleteValue(key, name);
                return null;
            case LeftoverKind.RegistryKey:
                Check(computer.Protection.RefuseKey(item.Path));
                computer.Registry.DeleteKey(item.Path);
                return null;
            case LeftoverKind.Service:
                Check(computer.Protection.RefuseKey(ServicesKey + item.Path));
                // Services of Windows are never the leftovers of an app.
                if (computer.Registry.Text(ServicesKey + item.Path, "ImagePath") is not { } image || image.Contains("svchost", StringComparison.OrdinalIgnoreCase) || image.Contains(@"\System32\", StringComparison.OrdinalIgnoreCase) || image.StartsWith("System32", StringComparison.OrdinalIgnoreCase))
                    throw new RefusedException("It belongs to the system.");
                await computer.Commands.RunAsync("sc", ["stop", item.Path]).ConfigureAwait(false);
                var deleted = await computer.Commands.RunAsync("sc", ["delete", item.Path]).ConfigureAwait(false);
                if (deleted.ExitCode == 5)
                    throw new UnauthorizedAccessException();
                // 1060: it was gone already. 1072: it goes with the next restart.
                return deleted.ExitCode is 0 or 1060 or 1072 ? null : throw new IOException((deleted.Output + deleted.Error).Trim());
            case LeftoverKind.ScheduledTask:
                if (item.Path.StartsWith(@"\Microsoft\", StringComparison.OrdinalIgnoreCase))
                    throw new RefusedException("It belongs to the system.");
                if (await ScheduledTasks.DeleteAsync(computer.Commands, item.Path, default).ConfigureAwait(false) is { } problem)
                    throw computer.IsAdmin() ? new IOException(problem) : new UnauthorizedAccessException();
                return null;
            case LeftoverKind.PackageSettings:
                throw new NotSupportedException("The package manager does this.");
            default:
                Check(computer.Protection.Refuse(item.Path));
                if (!Files.Exists(item.Path))
                    return null;
                string kept = computer.Trash.Move(item.Path);
                // The folder of a publisher that this left empty.
                if (Path.GetDirectoryName(item.Path) is { } parent && Files.IsEmptyFolder(parent) && computer.Protection.Refuse(parent) is null)
                    try { Directory.Delete(parent, recursive: false); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                return kept;
        }
    }

    private async Task<string?> RestoreAsync(JobItem item)
    {
        if (item.Tree is { } tree)
        {
            Check(tree.Path.StartsWith(ServicesKey, StringComparison.OrdinalIgnoreCase) || computer.Protection.RefuseKey(tree.Path) is null ? null : "It belongs to the system.");
            if (computer.Registry.KeyExists(tree.Path))
                throw new IOException("There is something else in its place now.");
            computer.Registry.Restore(tree);
        }
        else if (item.Value is { } value)
        {
            Check(computer.Protection.RefuseValue(value.Key, value.Value.Name));
            computer.Registry.SetValue(value.Key, value.Value);
        }
        else if (item.Task is { } task)
        {
            if (await ScheduledTasks.CreateAsync(computer.Commands, task.Name, task.Xml, default).ConfigureAwait(false) is { } problem)
                throw computer.IsAdmin() ? new IOException(problem) : new UnauthorizedAccessException();
        }
        else if (item.KeptAt is { } kept)
        {
            Check(computer.Protection.Refuse(item.Path));
            computer.Trash.Restore(kept, item.Path);
        }
        else
            throw new IOException("There is no backup of it.");
        return null;
    }
}
