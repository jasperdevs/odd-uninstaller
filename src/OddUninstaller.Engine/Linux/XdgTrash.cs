using System.Globalization;
using System.Runtime.InteropServices;

namespace OddUninstaller.Engine.Linux;

/// <summary>
/// The Trash of Linux desktops, as freedesktop.org describes it, so that Files, Dolphin and the others show what is in
/// it and can put it back too.
/// </summary>
public sealed class XdgTrash(SystemPaths paths) : ITrash
{
    [DllImport("libc")]
    private static extern uint getuid();

    /// <summary>The Trash in the home folder, and after it the one on the drive the file is on.</summary>
    private IEnumerable<(string Trash, string? Drive)> Places(string path)
    {
        yield return (Path.Combine(paths.DataHome, "Trash"), null);
        if (!OperatingSystem.IsLinux() || paths.Root != "/")
            yield break;
        string drive = DriveInfo.GetDrives().Select(found => found.Name).Where(name => name != "/" && path.StartsWith(name.TrimEnd('/') + "/", StringComparison.Ordinal)).MaxBy(name => name.Length) ?? "/";
        if (drive != "/")
            yield return (Path.Combine(drive, ".Trash-" + getuid().ToString(CultureInfo.InvariantCulture)), drive);
    }

    public string Move(string path)
    {
        path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        Exception? last = null;
        foreach (var (trash, drive) in Places(path))
        {
            string files = Path.Combine(trash, "files"), info = Path.Combine(trash, "info");
            string? note = null;
            try
            {
                Directory.CreateDirectory(files);
                Directory.CreateDirectory(info);
                string name = Moving.FreeName(files, Path.GetFileName(path), candidate => Files.Exists(Path.Combine(files, candidate)) || File.Exists(Path.Combine(info, candidate + ".trashinfo")));
                note = Path.Combine(info, name + ".trashinfo");
                string written = drive is null ? path : Path.GetRelativePath(drive, path);
                using (var stream = new FileStream(note, FileMode.CreateNew))
                using (var writer = new StreamWriter(stream))
                    writer.Write($"[Trash Info]\nPath={string.Join('/', written.Split('/').Select(Uri.EscapeDataString))}\nDeletionDate={DateTime.Now:yyyy-MM-ddTHH:mm:ss}\n");
                Moving.Rename(path, Path.Combine(files, name));
                return Path.Combine(files, name);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (note is not null)
                    try { File.Delete(note); } catch (IOException) { }
                last = ex;
            }
        }

        throw new IOException("It could not be moved to the Trash. " + last?.Message, last);
    }

    public bool Holds(string keptAt) => Path.GetFullPath(keptAt).Split(Path.DirectorySeparatorChar) is [.., var trash, "files", _] && (trash == "Trash" || trash.StartsWith(".Trash-", StringComparison.Ordinal));

    public void Restore(string keptAt, string originalPath)
    {
        Moving.PutBack(keptAt, originalPath);
        string note = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(keptAt))!, "info", Path.GetFileName(keptAt) + ".trashinfo");
        try { File.Delete(note); } catch (IOException) { }
    }
}
