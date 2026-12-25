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
    /// <summary>The places and paths the history still has. What the administrator kept for others can go.</summary>
    public List<string>? Known { get; init; }
}

/// <param name="Tree">Like Value and Task the content of a backup, for what is put back from one.</param>
/// <param name="Place">Where an administrator keeps what is needed to put it back.</param>
public sealed record JobItem(LeftoverKind Kind, string Path, string? KeptAt = null, RegistryTree? Tree = null, ValueBackup? Value = null, TaskBackup? Task = null, string? Detail = null, string? Place = null);

/// <param name="Denied">Only an administrator may do it.</param>
public sealed record JobResult(string Path, LeftoverKind Kind, bool Done, string? KeptAt = null, string? Error = null, bool Denied = false);

public sealed class Cleaner(Computer computer)
{
    internal const string ServicesKey = @"HKLM\SYSTEM\CurrentControlSet\Services\";
    private readonly AdminBackups _backups = new(computer.Registry);

    public async Task<List<JobResult>> RunAsync(Job job, CancellationToken stop, Action<JobItem>? starting = null)
    {
        var results = new List<JobResult>();
        if (job.Known is { } known && computer.Kind == SystemKind.Windows && computer.IsAdmin())
            try { _backups.Tidy(known); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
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

    /// <summary>
    /// Whether this is done with the rights of an administrator in a place where the person has none. Then nothing is
    /// believed that a program of the person could have written.
    /// </summary>
    private bool IsGuarded(JobItem item) => computer.Kind == SystemKind.Windows && computer.IsAdmin()
        && !item.Path.StartsWith(@"HKCU\", StringComparison.OrdinalIgnoreCase)
        && !(Path.IsPathFullyQualified(item.Path) && computer.Protection.IsInside(item.Path, computer.Paths.Home));

    private async Task<string?> RemoveAsync(JobItem item)
    {
        if (!IsGuarded(item))
            return await TakeAwayAsync(item).ConfigureAwait(false);
        if (IsFile(item) && !Files.Exists(item.Path))
            return null;
        string place = AdminBackups.IsPlace(item.Place) ? item.Place! : AdminBackups.NewPlace();
        _backups.Keep(place, new AdminBackups.Kept(item.Kind, item.Path,
            Tree: item.Kind switch { LeftoverKind.RegistryKey => computer.Registry.Export(item.Path), LeftoverKind.Service => computer.Registry.Export(ServicesKey + item.Path), _ => null },
            Value: IsValue(item) ? ValueOf(computer, item.Path) : null,
            Task: item.Kind == LeftoverKind.ScheduledTask ? await TaskAsync(computer, item.Path, default).ConfigureAwait(false) : null,
            Identity: IsFile(item) ? Files.Identity(item.Path) : null));
        string? kept = await TakeAwayAsync(item).ConfigureAwait(false);
        if (kept is null)
            return place;
        _backups.NoteWhere(place, kept);
        return kept;
    }

    private static bool IsValue(JobItem item) => item.Kind == LeftoverKind.RegistryValue || item.Kind == LeftoverKind.StartupEntry && item.Path.StartsWith("HK", StringComparison.Ordinal);
    private static bool IsFile(JobItem item) => item.Kind is LeftoverKind.Folder or LeftoverKind.File or LeftoverKind.Shortcut || item.Kind == LeftoverKind.StartupEntry && !IsValue(item);

    internal static ValueBackup ValueOf(Computer computer, string path)
    {
        var (key, name) = SplitValue(path);
        return new ValueBackup(key, computer.Registry.Value(key, name) ?? throw new IOException("It is gone already."));
    }

    internal static async Task<TaskBackup> TaskAsync(Computer computer, string name, CancellationToken stop)
    {
        var task = (await ScheduledTasks.ListAsync(computer.Commands, stop).ConfigureAwait(false)).FirstOrDefault(one => one.Name == name) ?? throw new IOException("It is gone already.");
        return new TaskBackup(task.Name, task.Xml);
    }

    private async Task<string?> TakeAwayAsync(JobItem item)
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
        if (AdminBackups.IsPlace(item.KeptAt))
        {
            if (!computer.IsAdmin())
                throw new UnauthorizedAccessException();
            var own = _backups.Read(item.KeptAt!);
            if (own.Kind != item.Kind || !own.Path.Equals(item.Path, StringComparison.OrdinalIgnoreCase))
                throw new RefusedException("Its backup is of something else.");
            item = item with { KeptAt = own.KeptAt, Tree = own.Tree, Value = own.Value, Task = own.Task };
        }
        else if (IsGuarded(item) && !(IsFile(item) && item.KeptAt is { } moved && computer.Trash.Holds(moved) && _backups.Moved(item.Path, Files.Identity(moved))))
            throw new RefusedException("An administrator only puts back what an administrator removed.");

        if (item.Tree is { } tree)
        {
            Check(tree.Path.Equals(item.Kind == LeftoverKind.Service ? ServicesKey + item.Path : item.Path, StringComparison.OrdinalIgnoreCase) ? null : "Its backup is of something else.");
            Check(item.Kind == LeftoverKind.Service || computer.Protection.RefuseKey(tree.Path) is null ? null : "It belongs to the system.");
            if (computer.Registry.KeyExists(tree.Path))
                throw new IOException("There is something else in its place now.");
            computer.Registry.Restore(tree);
        }
        else if (item.Value is { } value)
        {
            Check(computer.Protection.RefuseValue(value.Key, value.Value.Name));
            // A new copy of the app may have written another one since.
            if (computer.Registry.Value(value.Key, value.Value.Name) is { } now && !now.IsSame(value.Value))
                throw new IOException("There is something else in its place now.");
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
            Check(computer.Trash.Holds(kept) ? null : "It is no longer in the Trash.");
            computer.Trash.Restore(kept, item.Path);
        }
        else
            throw new IOException("There is no backup of it.");
        return null;
    }
}
