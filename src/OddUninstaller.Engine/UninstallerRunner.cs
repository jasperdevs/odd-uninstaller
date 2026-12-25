using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace OddUninstaller.Engine;

/// <summary>Starts an app's own uninstaller and waits until all of it has ended.</summary>
public interface IUninstallerRunner
{
    /// <param name="show">Whether it may show its windows. A quiet one runs without.</param>
    Task<UninstallOutcome> RunAsync(string program, string arguments, bool show, CancellationToken stop);
}

/// <summary>
/// Many uninstallers copy themselves somewhere else, start that copy and end at once. So this follows the whole family:
/// what it starts, and what that starts, until none of them is left.
/// </summary>
public sealed class UninstallerRunner : IUninstallerRunner
{
    private const int Cancelled = 1223;

    public async Task<UninstallOutcome> RunAsync(string program, string arguments, bool show, CancellationToken stop)
    {
        var start = new ProcessStartInfo(program, arguments);
        if (OperatingSystem.IsWindows())
        {
            // Through the shell, because only that asks for an administrator when the uninstaller needs one.
            start.UseShellExecute = true;
            start.WindowStyle = show ? ProcessWindowStyle.Normal : ProcessWindowStyle.Hidden;
            string? folder = Path.IsPathFullyQualified(program) ? Path.GetDirectoryName(program) : null;
            // Not its own folder: a program can't delete the folder it is working in.
            start.WorkingDirectory = folder is null ? "" : Path.GetTempPath();
        }
        else
        {
            start.UseShellExecute = false;
            start.CreateNoWindow = true;
        }

        Process? process;
        try
        {
            process = Process.Start(start);
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == Cancelled)
        {
            return new UninstallOutcome(false, null, null, Cancelled: true);
        }
        catch (Exception ex) when (ex is Win32Exception or FileNotFoundException or InvalidOperationException)
        {
            return new UninstallOutcome(false, null, ex.Message);
        }

        // Windows gives none when the request was handed to a program that was running already.
        if (process is null)
            return new UninstallOutcome(true, null, null);
        using (process)
        {
            await WaitForFamilyAsync(process, program, stop).ConfigureAwait(false);
            int? code = null;
            try { code = process.ExitCode; }
            catch (InvalidOperationException) { }
            return new UninstallOutcome(true, code, null);
        }
    }

    /// <summary>
    /// Whether it does a part of the work: the copy of the uninstaller, or a tool that carries out a script. A browser
    /// that shows a page with questions at the end is none, and stays open for hours.
    /// </summary>
    private static bool Works(int id, string? home)
    {
        if (ProgramOf(id) is not { } path)
            return true;
        if (Path.GetFileNameWithoutExtension(path).ToLowerInvariant() is "msiexec" or "cmd" or "powershell" or "pwsh" or "wscript" or "cscript" or "rundll32" or "regsvr32" or "sc" or "net" or "taskkill" or "reg" or "schtasks")
            return true;
        return new[] { Path.GetTempPath(), home, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp") }.Any(folder => folder is { Length: > 3 } && path.StartsWith(Path.TrimEndingDirectorySeparator(folder) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
    }

    [DllImport("kernel32", SetLastError = true)] private static extern IntPtr OpenProcess(uint access, bool inherit, int id);
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool QueryFullProcessImageNameW(IntPtr process, uint flags, char[] name, ref int length);

    /// <summary>Its file. Windows also says this of programs that run as an administrator.</summary>
    private static string? ProgramOf(int id)
    {
        IntPtr process = OpenProcess(0x1000, false, id);
        if (process == IntPtr.Zero)
            return null;
        try
        {
            var name = new char[1024];
            int length = name.Length;
            return QueryFullProcessImageNameW(process, 0, name, ref length) ? Path.GetFullPath(new string(name, 0, length)) : null;
        }
        finally
        {
            CloseHandle(process);
        }
    }

    private static async Task WaitForFamilyAsync(Process first, string program, CancellationToken stop)
    {
        DateTime began;
        try { began = first.StartTime; }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException) { began = DateTime.Now; }

        string? home = Path.IsPathFullyQualified(program) && !program.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ? Path.GetDirectoryName(program) : null;
        var family = new HashSet<int> { first.Id };
        // A little pause at the end, since the next one may only just be starting.
        int quiet = 0;
        while (quiet < 4)
        {
            await Task.Delay(120, stop).ConfigureAwait(false);
            var alive = Snapshot();
            bool grew;
            do
            {
                grew = false;
                foreach (var (id, parent) in alive)
                    if (family.Contains(parent) && !family.Contains(id) && StartedAfter(id, began) && Works(id, home))
                        grew |= family.Add(id);
            }
            while (grew);

            bool running = !HasEnded(first) || alive.Any(one => one.Id != first.Id && family.Contains(one.Id) && StartedAfter(one.Id, began));
            quiet = running ? 0 : quiet + 1;
        }
    }

    private static bool HasEnded(Process process)
    {
        try { return process.HasExited; }
        catch (Win32Exception)
        {
            // It runs as an administrator and may not be asked. Then it counts as long as the number is taken.
            try { using var again = Process.GetProcessById(process.Id); return false; }
            catch (ArgumentException) { return true; }
        }
    }

    /// <summary>Numbers are used again, so an old process with the same one is not part of this.</summary>
    private static bool StartedAfter(int id, DateTime began)
    {
        try
        {
            using var process = Process.GetProcessById(id);
            return process.StartTime >= began.AddSeconds(-1);
        }
        catch (Win32Exception) { return true; }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { return false; }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Entry
    {
        public int Size, Usage, Id;
        public IntPtr Heap;
        public int Module, Threads, Parent, Priority, Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string File;
    }

    [DllImport("kernel32", SetLastError = true)] private static extern IntPtr CreateToolhelp32Snapshot(uint flags, int id);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] private static extern bool Process32FirstW(IntPtr snapshot, ref Entry entry);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] private static extern bool Process32NextW(IntPtr snapshot, ref Entry entry);
    [DllImport("kernel32")] private static extern bool CloseHandle(IntPtr handle);

    private static List<(int Id, int Parent)> Snapshot()
    {
        var all = new List<(int, int)>();
        if (!OperatingSystem.IsWindows())
            return all; // Only Windows uninstallers do this. The commands elsewhere wait by themselves.
        IntPtr snapshot = CreateToolhelp32Snapshot(2, 0);
        if (snapshot == new IntPtr(-1))
            return all;
        try
        {
            var entry = new Entry { Size = Marshal.SizeOf<Entry>() };
            for (bool more = Process32FirstW(snapshot, ref entry); more; more = Process32NextW(snapshot, ref entry))
                all.Add((entry.Id, entry.Parent));
        }
        finally
        {
            CloseHandle(snapshot);
        }

        return all;
    }
}
