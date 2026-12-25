using OddUninstaller.Engine;

namespace OddUninstaller;

internal enum RemovalState { Waiting, Closing, Removing, Removed, Cancelled, Failed, Refused }

/// <summary>One of the apps that are being removed.</summary>
internal sealed class RemovalItem(InstalledApp app)
{
    public InstalledApp App { get; } = app;
    public RemovalState State { get; set; }
    /// <summary>Why it did not go as it should, in plain words.</summary>
    public string? Message { get; set; }
    public Footprint? Footprint { get; set; }
    public IReadOnlyList<Leftover> Leftovers { get; set; } = [];
    public HistoryEntry? Entry { get; set; }

    /// <summary>Its uninstaller is left out, and its files are among the leftovers.</summary>
    public bool Force { get; set; }
    public bool IsDone => State is RemovalState.Removed || Force;
}

/// <summary>
/// Removing one or several apps, step by step: the programs that are open, the uninstallers one after the other, and what
/// they left behind. The window shows it and asks the questions; nothing here knows of a window.
/// </summary>
internal sealed class Removal(UninstallEngine engine, IReadOnlyList<InstalledApp> apps, bool quiet)
{
    public IReadOnlyList<RemovalItem> Items { get; } = [.. apps.Select(app => new RemovalItem(app))];
    public CancellationTokenSource Stop { get; } = new();

    /// <summary>An item has another state now. May come from any thread.</summary>
    public event Action<RemovalItem>? Changed;

    /// <summary>Asks whether open programs may be closed, and then whether those that did not may be ended.</summary>
    public required Func<InstalledApp, IReadOnlyList<RunningProgram>, bool, Task<bool>> MayClose { get; init; }

    private void Set(RemovalItem item, RemovalState state, string? message = null)
    {
        item.State = state;
        item.Message = message;
        Changed?.Invoke(item);
    }

    /// <summary>Runs the uninstallers. Two at once would get in each other's way, so it is one after the other.</summary>
    /// <param name="only">Only this one, to try it again.</param>
    public async Task UninstallAsync(RemovalItem? only = null)
    {
        foreach (var item in Items.Where(item => !item.IsDone && (only is null || item == only)).ToList())
        {
            if (Stop.IsCancellationRequested)
            {
                Set(item, RemovalState.Cancelled);
                continue;
            }

            try
            {
                item.Footprint ??= await Task.Run(() => engine.RememberAsync(item.App, Stop.Token));
                if (!await CloseAsync(item))
                {
                    Set(item, RemovalState.Cancelled, "It is still open.");
                    continue;
                }

                Set(item, RemovalState.Removing);
                var outcome = await Task.Run(() => engine.RemoveAsync(item.App, quiet, Stop.Token));
                Set(item, outcome.Removed ? RemovalState.Removed : outcome.Cancelled ? RemovalState.Cancelled : item.App.IsProtected ? RemovalState.Refused : RemovalState.Failed, outcome.Message);
            }
            catch (OperationCanceledException)
            {
                Set(item, RemovalState.Cancelled);
            }
            catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or InvalidOperationException)
            {
                Services.Log.Error("removal.uninstall", ex);
                Set(item, RemovalState.Failed, ex.Message);
            }
        }
    }

    private async Task<bool> CloseAsync(RemovalItem item)
    {
        for (bool end = false; ; end = true)
        {
            var running = await Task.Run(() => engine.Running(item.App));
            if (running.Count == 0)
                return true;
            Set(item, RemovalState.Closing);
            if (!await MayClose(item.App, running, end))
                return false;
            await Task.Run(() => engine.CloseAsync(item.App, end, Stop.Token));
        }
    }

    /// <summary>Goes on without the uninstaller of this one, because it is missing or does not work.</summary>
    public async Task<bool> ForceAsync(RemovalItem item)
    {
        item.Footprint ??= await Task.Run(() => engine.RememberAsync(item.App, Stop.Token));
        if (!await CloseAsync(item))
            return false;
        item.Force = true;
        return true;
    }

    /// <summary>Looks for what those that are gone have left behind.</summary>
    public async Task<IReadOnlyList<InstalledApp>> SearchAsync()
    {
        var installed = await Task.Run(() => engine.ListAsync(Stop.Token));
        // Those that go together do not protect each other's folders.
        var others = installed.Where(app => !Items.Any(item => item.IsDone && item.App.Id == app.Id)).ToList();
        foreach (var item in Items.Where(item => item.IsDone && item.Footprint is not null))
            item.Leftovers = await Task.Run(() => engine.FindLeftoversAsync(item.Footprint!, others, Stop.Token));
        return others;
    }

    public async Task CleanAsync(RemovalItem item, IReadOnlyList<Leftover> chosen, IReadOnlyList<InstalledApp> installed, Action<string>? progress)
    {
        bool itself = !UninstallEngine.IsItsFiles(item.App) && !item.Force || chosen.Any(one => one.Path == item.App.Location);
        item.Entry = await Task.Run(() => engine.CleanAsync(item.App, chosen, itself, installed, default, progress));
    }
}
