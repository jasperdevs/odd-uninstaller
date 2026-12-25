using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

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

    /// <summary>The path with every link in it followed, the last part too.</summary>
    public static string Real(string folder) => Real(Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)), 0);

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

    /// <summary>
    /// Whether it is certain that this is not there any more. A drive that is not connected and a folder that may not be
    /// read don't say that.
    /// </summary>
    public static bool IsGone(string path)
    {
        try
        {
            string name = Path.GetFileName(path);
            return !Exists(path) && Path.GetDirectoryName(path) is { } parent && Directory.Exists(parent)
                && !Directory.EnumerateFileSystemEntries(parent, "*", new EnumerationOptions { IgnoreInaccessible = false, AttributesToSkip = 0 }).Any(entry => Path.GetFileName(entry).Equals(name, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Whether a path is on a drive that does not come and go. A stick or a share can be another one tomorrow.</summary>
    public static bool StaysConnected(string path)
    {
        if (!OperatingSystem.IsWindows())
            return true;
        try
        {
            return !path.StartsWith(@"\\", StringComparison.Ordinal) && Path.GetPathRoot(path) is { Length: > 0 } root && new DriveInfo(root).DriveType == DriveType.Fixed;
        }
        catch (ArgumentException) { return false; }
    }

    /// <summary>
    /// Whether it is on the drive that Windows is on. Any other could be a disk that was changed for another one, so what is
    /// missing there is not surely gone.
    /// </summary>
    public static bool IsOnSystemDrive(string path) =>
        !OperatingSystem.IsWindows() || string.Equals(Path.GetPathRoot(path), Path.GetPathRoot(Environment.SystemDirectory), StringComparison.OrdinalIgnoreCase);

    /// <summary>The highest folder on the way to a file that is gone. Null when its folder is there, or nobody can say.</summary>
    public static string? GoneFolder(string file)
    {
        string? gone = null;
        for (var folder = Path.GetDirectoryName(file); folder is not null; folder = Path.GetDirectoryName(folder))
        {
            if (Directory.Exists(folder))
                return gone is not null && IsGone(gone) ? gone : null;
            gone = folder;
        }

        return null;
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

    /// <summary>In bytes, without what links lead to and what can't be read. Null when it isn't there. Rust does it, see SPEED.md.</summary>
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
            return Odd.Core.Engine.Run("size", new Odd.Core.Ask().Path(Path.GetFullPath(path)), static (ref Odd.Core.Answer answer) => answer.Number(), cancel: stop);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct Information
    {
        public uint Attributes;
        public long Made, Read, Written;
        public uint Volume, SizeHigh, SizeLow, Links, IdHigh, IdLow;
    }

    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string path, uint access, uint share, IntPtr security, uint how, uint flags, IntPtr template);
    [DllImport("kernel32", SetLastError = true)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle file, out Information information);

    /// <summary>
    /// The number Windows gave a file or folder. It keeps it when it is moved on its drive, and no other one ever gets it.
    /// Only Windows has a part with administrator rights that needs this.
    /// </summary>
    public static string? Identity(string path)
    {
        if (!OperatingSystem.IsWindows())
            return "";
        // To look at a folder, and at a link itself instead of where it leads.
        using var file = CreateFileW(path, 0, 7, IntPtr.Zero, 3, 0x02000000 | 0x00200000, IntPtr.Zero);
        return !file.IsInvalid && GetFileInformationByHandle(file, out var known) ? $"{known.Volume:x8}-{known.IdHigh:x8}{known.IdLow:x8}" : null;
    }

    /// <summary>Reads a file that <see cref="WriteWhole"/> may just be replacing, here or in another process.</summary>
    public static string ReadWhole(string path)
    {
        for (int tries = 0; ; tries++)
            try
            {
                using var reader = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
                return reader.ReadToEnd();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && tries < 5)
            {
                Thread.Sleep(10);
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
