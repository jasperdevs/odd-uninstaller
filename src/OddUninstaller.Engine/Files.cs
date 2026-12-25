namespace OddUninstaller.Engine;

/// <summary>Looks at files and folders without ever going through a link.</summary>
public static class Files
{
    private static readonly EnumerationOptions Quiet = new() { IgnoreInaccessible = true, AttributesToSkip = 0, RecurseSubdirectories = false, ReturnSpecialDirectories = false };

    /// <summary>A symbolic link, or a junction or mount point of Windows.</summary>
    public static bool IsLink(FileSystemInfo item)
    {
        try
        {
            return (item.Attributes & FileAttributes.ReparsePoint) != 0 && item.LinkTarget is not null;
        }
        catch (IOException)
        {
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return true;
        }
    }

    public static bool IsLink(string path) => IsLink(new DirectoryInfo(path));

    public static bool Exists(string path)
    {
        if (File.Exists(path) || Directory.Exists(path))
            return true;
        // A link to something that is gone is still there itself.
        try { return new FileInfo(path).LinkTarget is not null; }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return true; }
    }

    /// <summary>The path with every link among its parents followed. The last part stays what it is.</summary>
    public static string? RealParent(string path)
    {
        path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        if (Path.GetDirectoryName(path) is not { } parent)
            return path;
        return Path.Combine(Real(parent, 0), Path.GetFileName(path));
    }

    private static string Real(string folder, int depth)
    {
        if (depth > 40)
            throw new IOException("There are links that lead to each other.");
        if (Path.GetDirectoryName(folder) is not { } parent)
            return folder;
        var info = new DirectoryInfo(folder);
        if (info.Exists && IsLink(info) && info.LinkTarget is { } target)
            return Real(Path.GetFullPath(target, parent), depth + 1);
        return Path.Combine(Real(parent, depth), Path.GetFileName(folder));
    }

    public static IEnumerable<string> Folders(string folder) => Safe(folder, static path => Directory.EnumerateDirectories(path, "*", Quiet));
    public static IEnumerable<string> FilesIn(string folder) => Safe(folder, static path => Directory.EnumerateFiles(path, "*", Quiet));

    private static List<string> Safe(string folder, Func<string, IEnumerable<string>> list)
    {
        try
        {
            return folder.Length > 0 && Directory.Exists(folder) ? [.. list(folder)] : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    public static bool IsEmptyFolder(string folder)
    {
        try
        {
            return Directory.Exists(folder) && !IsLink(folder) && !Directory.EnumerateFileSystemEntries(folder).Any();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Every file in there. Links are passed over, and so is what can't be read.</summary>
    public static IEnumerable<FileInfo> AllFiles(string folder, CancellationToken stop = default, int limit = int.MaxValue)
    {
        var open = new Stack<string>();
        if (Directory.Exists(folder) && !IsLink(folder))
            open.Push(folder);
        int count = 0;
        while (open.TryPop(out var next))
        {
            stop.ThrowIfCancellationRequested();
            foreach (var file in FilesIn(next))
            {
                if (++count > limit)
                    yield break;
                yield return new FileInfo(file);
            }

            foreach (var child in Folders(next))
                if (!IsLink(child))
                    open.Push(child);
        }
    }

    public static long? Size(string path, CancellationToken stop = default)
    {
        try
        {
            if (IsLink(path))
                return 0;
            if (File.Exists(path))
                return new FileInfo(path).Length;
            if (!Directory.Exists(path))
                return null;
            long total = 0;
            foreach (var file in AllFiles(path, stop))
            {
                try { total += file.Length; }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }

            return total;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Writes a file so that it is either the old one or the new one, never half of it.</summary>
    public static void WriteWhole(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string draft = path + ".new";
        File.WriteAllText(draft, text);
        for (int tries = 0; ; tries++)
            try
            {
                File.Move(draft, path, overwrite: true);
                return;
            }
            // Virus scanners and indexers open a new file for a moment.
            catch (Exception ex) when ((ex is IOException or UnauthorizedAccessException) && tries < 20)
            {
                Thread.Sleep(25);
            }
    }
}
