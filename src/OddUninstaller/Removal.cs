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
    public bool NeedsRestart { get; set; }
    /// <summary>When its uninstaller was started.</summary>
    public DateTime? Since { get; set; }
    public IReadOnlyList<Leftover> Leftovers { get; set; } = [];
    /// <summary>Its entry in the history. There from the moment its uninstaller is done.</summary>
    public HistoryEntry? Begun { get; set; }
    /// <summary>The same entry, once everything is cleaned up.</summary>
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

    /// <summary>For apps that are gone already. Only what is left of them is there to be chosen.</summary>
    public Removal(UninstallEngine engine, IReadOnlyList<(InstalledApp App, IReadOnlyList<Leftover> Leftovers)> gone) : this(engine, [.. gone.Select(one => one.App)], quiet: true)
    {
        foreach (var (item, found) in Items.Zip(gone))
            (item.State, item.Leftovers) = (RemovalState.Removed, found.Leftovers);
    }

    /// <summary>Leaves out the uninstallers from the beginning, because somebody asked for that.</summary>
    public bool Force { get; init; }
    public CancellationTokenSource Stop { get; } = new();
    private TaskCompletionSource _leave = new();

    /// <summary>
    /// Goes on without the uninstaller that runs now. It is not ended, because that leaves half an app. But one that hangs
    /// must not hold up everything else.
    /// </summary>
    public void StopWaiting() => _leave.TrySetResult();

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

                // Without an uninstaller only its files are left to remove, and they are shown before anything happens.
                if (Force || UninstallEngine.HasNoUninstaller(item.App))
                {
                    item.Force = true;
                    Set(item, RemovalState.Removed);
                    continue;
                }

                item.Since = DateTime.UtcNow;
                Set(item, RemovalState.Removing);
                // An uninstaller that is ended in the middle leaves half an app. So Stop is only for the ones after it.
                var work = Task.Run(() => engine.RemoveAsync(item.App, quiet, CancellationToken.None));
                _leave = new TaskCompletionSource();
                if (await Task.WhenAny(work, _leave.Task) != work)
                {
                    _ = work.ContinueWith(late => Services.Log.Error("removal.late", late.Exception!), CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
                    Set(item, RemovalState.Failed, "Its uninstaller may still be open. Look for its window and close it first.");
                    continue;
                }

                var outcome = await work;
                item.NeedsRestart = outcome.NeedsRestart;
                if (outcome.Removed && !UninstallEngine.IsItsFiles(item.App))
                    item.Begun = Begin(item.App);
                Set(item, outcome.Removed ? RemovalState.Removed : outcome.Cancelled ? RemovalState.Cancelled : item.App.IsProtected ? RemovalState.Refused : RemovalState.Failed, outcome.Message);
            }
            catch (OperationCanceledException)
            {
                Set(item, RemovalState.Cancelled);
            }
            catch (Exception ex)
            {
                // Whatever it is, the others still have their turn, and the page says what happened.
                Services.Log.Error("removal.uninstall", ex);
                Set(item, RemovalState.Failed, ex.Message);
            }
        }
    }

    private HistoryEntry? Begin(InstalledApp app)
    {
        try
        {
            return engine.Begin(app);
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
        {
            // It is said when something would be cleaned up, because that is not done without a history.
            Services.Log.Error("removal.history", ex);
            return null;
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
            await Task.Run(() => engine.CloseAsync(item.App, end));
        }
    }

    /// <summary>Goes on without the uninstaller of this one, because it is missing or does not work.</summary>
    public async Task<bool> ForceAsync(RemovalItem item)
    {
        item.Footprint ??= await Task.Run(() => engine.RememberAsync(item.App));
        if (!await CloseAsync(item))
            return false;
        item.Force = true;
        return true;
    }

    /// <summary>Looks for what those that are gone have left behind.</summary>
    public async Task<IReadOnlyList<InstalledApp>> SearchAsync(CancellationToken stop)
    {
        var installed = await Task.Run(() => engine.ListAsync(stop));
        var going = Items.Where(item => item.IsDone && item.Footprint is not null).ToList();
        var (found, others) = await Task.Run(() => engine.FindLeftoversAsync([.. going.Select(item => item.Footprint!)], installed, (i, all) => UninstallEngine.Goes(going[i].App, going[i].Force, UninstallEngine.Ticked(going[i].App, going[i].Force, all)), stop));
        for (int i = 0; i < going.Count; i++)
            going[i].Leftovers = found[i];
        return others;
    }

    /// <summary>Whether what is chosen for one of them is the app itself, and not only what it left behind.</summary>
    private static bool Goes(RemovalItem item, IReadOnlyList<Leftover> chosen) =>
        UninstallEngine.Goes(item.App, item.Force, chosen);

    /// <summary>All of them at once, so that Windows asks for an administrator only once.</summary>
    public async Task CleanAsync(IReadOnlyDictionary<RemovalItem, IReadOnlyList<Leftover>> chosen, IReadOnlyList<InstalledApp> installed, Action<string>? progress)
    {
        // One that stays as it is has nothing to be written down.
        var going = Items.Where(item => item.IsDone).Select(item => (Item: item, Chosen: chosen.GetValueOrDefault(item) ?? [])).Where(one => one.Chosen.Count > 0 || Goes(one.Item, one.Chosen)).ToList();
        var entries = await Task.Run(() => engine.CleanAsync([.. going.Select(one => new Cleaning(one.Item.App, one.Chosen, Goes(one.Item, one.Chosen), one.Item.Begun))], installed, default, progress));
        for (int i = 0; i < going.Count; i++)
            going[i].Item.Entry = entries[i];
    }
}
