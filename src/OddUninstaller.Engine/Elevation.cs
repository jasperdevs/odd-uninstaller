using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace OddUninstaller.Engine;

/// <summary>Does the one step that needs an administrator, after the system has asked for the password.</summary>
public interface IElevation
{
    /// <summary>Null when the person said no.</summary>
    Task<List<JobResult>?> RunAsync(Job job, CancellationToken stop);
    /// <summary>A command of the package manager. Exit code 126 means that the person said no.</summary>
    Task<CommandResult> RunAsync(string command, IReadOnlyList<string> arguments, CancellationToken stop);
}

/// <summary>
/// Windows: starts OddUninstaller a second time as an administrator, only for this job. The job goes through a pipe and
/// its fingerprint is on the command line, which nobody can change after Windows has asked. The second one checks every
/// item again by itself.
/// </summary>
public sealed class WindowsElevation(string? program = null) : IElevation
{
    public const string Switch = "--as-administrator";

    public async Task<List<JobResult>?> RunAsync(Job job, CancellationToken stop)
    {
        byte[] text = JsonSerializer.SerializeToUtf8Bytes(job, History.Json);
        string name = "OddUninstaller-" + Guid.NewGuid().ToString("N"), hash = Convert.ToHexString(SHA256.HashData(text));
        using var pipe = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        Process? process;
        try
        {
            process = Process.Start(new ProcessStartInfo(program ?? Environment.ProcessPath!, $"{Switch} {name} {hash}") { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden });
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            return null;
        }

        using (process)
        using (var limit = CancellationTokenSource.CreateLinkedTokenSource(stop))
        {
            var connected = pipe.WaitForConnectionAsync(limit.Token);
            var ended = process?.WaitForExitAsync(limit.Token) ?? Task.Delay(Timeout.Infinite, limit.Token);
            if (await Task.WhenAny(connected, ended, Task.Delay(TimeSpan.FromMinutes(1), limit.Token)).ConfigureAwait(false) != connected)
            {
                limit.Cancel();
                throw new IOException("The part that runs as an administrator did not start.");
            }

            await connected.ConfigureAwait(false);
            await SendAsync(pipe, text, stop).ConfigureAwait(false);
            var answer = await ReceiveAsync(pipe, stop).ConfigureAwait(false);
            limit.Cancel();
            return JsonSerializer.Deserialize<List<JobResult>>(answer, History.Json) ?? [];
        }
    }

    public Task<CommandResult> RunAsync(string command, IReadOnlyList<string> arguments, CancellationToken stop) => throw new NotSupportedException();

    /// <summary>The other end: the process that Windows started as an administrator.</summary>
    public static async Task<int> ServeAsync(string pipeName, string hash, Computer computer)
    {
        using var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        await pipe.ConnectAsync(10_000).ConfigureAwait(false);
        byte[] text = await ReceiveAsync(pipe, default).ConfigureAwait(false);
        if (!CryptographicOperations.FixedTimeEquals(SHA256.HashData(text), Convert.FromHexString(hash)))
            return 2;
        var job = JsonSerializer.Deserialize<Job>(text, History.Json)!;
        var results = await new Cleaner(computer).RunAsync(job, default).ConfigureAwait(false);
        await SendAsync(pipe, JsonSerializer.SerializeToUtf8Bytes(results, History.Json), default).ConfigureAwait(false);
        return 0;
    }

    private static async Task SendAsync(Stream pipe, byte[] text, CancellationToken stop)
    {
        await pipe.WriteAsync(BitConverter.GetBytes(text.Length), stop).ConfigureAwait(false);
        await pipe.WriteAsync(text, stop).ConfigureAwait(false);
        await pipe.FlushAsync(stop).ConfigureAwait(false);
    }

    private static async Task<byte[]> ReceiveAsync(Stream pipe, CancellationToken stop)
    {
        var size = new byte[4];
        await pipe.ReadExactlyAsync(size, stop).ConfigureAwait(false);
        int length = BitConverter.ToInt32(size);
        if (length is < 0 or > 64 << 20)
            throw new IOException("The message is too long.");
        var text = new byte[length];
        await pipe.ReadExactlyAsync(text, stop).ConfigureAwait(false);
        return text;
    }
}

/// <summary>
/// macOS: the system's own question for the password, for moving files of the whole computer to the Trash of the person.
/// </summary>
public sealed class MacElevation(Computer computer) : IElevation
{
    public async Task<List<JobResult>?> RunAsync(Job job, CancellationToken stop)
    {
        var results = new List<JobResult>();
        var script = new StringBuilder("set -u\n");
        string trash = Path.Combine(computer.Paths.Home, ".Trash");
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var moves = new List<(JobItem Item, string From, string To)>();
        foreach (var (item, back) in job.Remove.Select(item => (item, false)).Concat(job.Restore.Select(item => (item, true))))
        {
            if (item.Kind is not (LeftoverKind.Folder or LeftoverKind.File or LeftoverKind.StartupEntry or LeftoverKind.Shortcut) || computer.Protection.Refuse(item.Path) is not null || back && (item.KeptAt is null || !computer.Protection.IsInside(item.KeptAt, trash)))
            {
                results.Add(new JobResult(item.Path, item.Kind, false, Error: "It belongs to the system."));
                continue;
            }

            string to = back ? item.Path : Path.Combine(trash, Moving.FreeName(trash, Path.GetFileName(item.Path), name => taken.Contains(name) || Files.Exists(Path.Combine(trash, name))));
            taken.Add(Path.GetFileName(to));
            moves.Add((item, back ? item.KeptAt! : item.Path, to));
        }

        foreach (var (item, from, to) in moves)
        {
            if (item.Kind == LeftoverKind.StartupEntry && !job.Restore.Contains(item))
                script.Append("/bin/launchctl bootout system ").Append(Quote(from)).Append(" >/dev/null 2>&1\n");
            // What macOS starts with all rights is only put back when it still belongs to the administrator: anybody can
            // put another file into the Trash.
            if (job.Restore.Contains(item) && Path.GetFileName(Path.GetDirectoryName(to)) is "LaunchDaemons" or "LaunchAgents" or "PrivilegedHelperTools")
                script.Append("[ -O ").Append(Quote(from)).Append(" ] && ");
            // -n: never over something that is there. The trailing test keeps mv from moving it into a folder of that name.
            script.Append("[ ! -e ").Append(Quote(to)).Append(" ] && /bin/mv -n ").Append(Quote(from)).Append(' ').Append(Quote(to)).Append('\n');
        }

        if (moves.Count > 0)
        {
            var answer = await RunScriptAsync(script.Append("exit 0").ToString(), stop).ConfigureAwait(false);
            if (answer.ExitCode == 126)
                return null;
            foreach (var (item, from, to) in moves)
                results.Add(!Files.Exists(from) && Files.Exists(to) ? new JobResult(item.Path, item.Kind, true, KeptAt: to) : new JobResult(item.Path, item.Kind, false, Error: answer.Error.Trim() is { Length: > 0 } error ? error : "macOS does not allow it."));
        }

        return results;
    }

    public Task<CommandResult> RunAsync(string command, IReadOnlyList<string> arguments, CancellationToken stop) =>
        RunScriptAsync(string.Join(' ', arguments.Prepend(command).Select(Quote)), stop);

    private async Task<CommandResult> RunScriptAsync(string script, CancellationToken stop)
    {
        string text = script.Replace("\\", "\\\\").Replace("\"", "\\\"");
        var answer = await computer.Commands.RunAsync("osascript", ["-e", $"do shell script \"{text}\" with prompt \"OddUninstaller wants to remove files that belong to the whole Mac.\" with administrator privileges"], stop, TimeSpan.FromMinutes(10)).ConfigureAwait(false);
        return answer.Error.Contains("-128", StringComparison.Ordinal) ? answer with { ExitCode = 126 } : answer;
    }

    internal static string Quote(string text) => "'" + text.Replace("'", "'\\''") + "'";
}

/// <summary>Linux: the question for the password that the desktop has, for one command of the package manager.</summary>
public sealed class LinuxElevation(Computer computer) : IElevation
{
    /// <summary>Nothing in the home folder needs this, and everything else is the package manager's.</summary>
    public Task<List<JobResult>?> RunAsync(Job job, CancellationToken stop) =>
        Task.FromResult<List<JobResult>?>([.. job.Remove.Concat(job.Restore).Select(item => new JobResult(item.Path, item.Kind, false, Error: "It belongs to the system."))]);

    public async Task<CommandResult> RunAsync(string command, IReadOnlyList<string> arguments, CancellationToken stop)
    {
        if (computer.IsAdmin())
            return await computer.Commands.RunAsync(command, arguments, stop, TimeSpan.FromMinutes(30)).ConfigureAwait(false);
        if (!computer.Commands.Has("pkexec"))
            return new CommandResult(127, "", "There is nothing here that can ask for the password. Install polkit, or remove it in a terminal.");
        string path = (computer.Commands as SystemCommands)?.Find(command) ?? command;
        return await computer.Commands.RunAsync("pkexec", ["env", "LC_ALL=C", "DEBIAN_FRONTEND=noninteractive", path, .. arguments], stop, TimeSpan.FromMinutes(30)).ConfigureAwait(false);
    }
}
