namespace OddUninstaller.Engine;

/// <summary>The Recycle Bin or Trash of the system.</summary>
public interface ITrash
{
    /// <summary>
    /// Moves a file or folder there and returns where it is now. Throws when that is not possible: nothing is deleted
    /// for good instead.
    /// </summary>
    string Move(string path);

    /// <summary>Puts it back where it was. Throws when something else is there by now.</summary>
    void Restore(string keptAt, string originalPath);

    /// <summary>Whether something is in there, and not anywhere else on the computer.</summary>
    bool Holds(string keptAt);
}

/// <summary>What the Trash of Linux and macOS have in common: moving something is only renaming it.</summary>
public static class Moving
{
    /// <summary>Renames, and never copies: a copy that stops halfway would leave two halves.</summary>
    public static void Rename(string from, string to)
    {
        // A link to a folder counts as one here on every system, and only the link itself is renamed. File.Move does not
        // find such a link on Linux and macOS.
        bool isFolder = OperatingSystem.IsWindows() ? (File.GetAttributes(from) & FileAttributes.Directory) != 0 : Directory.Exists(from);
        if (!isFolder)
            File.Move(from, to, overwrite: false);
        else
            Directory.Move(from, to);
    }

    public static void PutBack(string keptAt, string originalPath)
    {
        if (!Files.Exists(keptAt))
            throw new IOException("It is no longer in the Trash.");
        if (Files.Exists(originalPath))
        {
            // An app that was opened in the meantime makes its empty folder again.
            if (!Files.IsEmptyFolder(originalPath))
                throw new IOException("There is something else in its place now.");
            Directory.Delete(originalPath, recursive: false);
        }

        Directory.CreateDirectory(Path.GetDirectoryName(originalPath)!);
        Rename(keptAt, originalPath);
    }

    /// <summary>"name", "name 2", "name 3": the first that is free.</summary>
    public static string FreeName(string folder, string name, Func<string, bool>? taken = null)
    {
        taken ??= candidate => Files.Exists(Path.Combine(folder, candidate));
        string stem = Path.GetFileNameWithoutExtension(name), ending = Path.GetExtension(name), free = name;
        for (int i = 2; taken(free); i++)
            free = $"{stem} {i}{ending}";
        return free;
    }
}

/// <summary>A folder that stands in for the Recycle Bin, for tests.</summary>
public sealed class FolderTrash(string folder) : ITrash
{
    public string Move(string path)
    {
        Directory.CreateDirectory(folder);
        string to = Path.Combine(folder, Moving.FreeName(folder, Path.GetFileName(path)));
        Moving.Rename(path, to);
        return to;
    }

    public void Restore(string keptAt, string originalPath) => Moving.PutBack(keptAt, originalPath);
    public bool Holds(string keptAt) => Path.GetFullPath(keptAt).StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.Ordinal);
}
