using System.Net.Http;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using Velopack;
using Velopack.Sources;

namespace OddUninstaller.Services;

/// <summary>Looks on GitHub for a newer version, and installs it when it is asked to.</summary>
internal static class Updates
{
    public const string Website = "https://jasperdevs.github.io/odd-uninstaller/";
    public const string Repository = "https://github.com/jasperdevs/odd-uninstaller";
    public const string Discord = "https://discord.gg/SbqR2C2wBC";

    /// <summary>The files of the newest release, as plain downloads: GitHub's API only answers 60 times an hour.</summary>
    private static string Latest => Environment.GetEnvironmentVariable("ODDUNINSTALLER_UPDATES") is { Length: > 0 } test ? test : Repository + "/releases/latest/download";

    public static string Version { get; } = Assembly.GetExecutingAssembly().GetName().Version is { } version ? $"{version.Major}.{version.Minor}.{version.Build}" : "0.0.0";

    private static readonly HttpClient Http = CreateClient();

    /// <summary>As named by scripts/pack and .github/workflows/release.yml.</summary>
    public static string Channel => (OperatingSystem.IsWindows() ? "win" : OperatingSystem.IsMacOS() ? "osx" : "linux") + (RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "-arm64" : "-x64");

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("OddUninstaller/" + Version);
        return client;
    }

    private static UpdateManager Manager()
    {
        IUpdateSource source = Latest.StartsWith("http", StringComparison.Ordinal) ? new SimpleWebSource(Latest) : new SimpleFileSource(new System.IO.DirectoryInfo(Latest));
        return new UpdateManager(source, new UpdateOptions { ExplicitChannel = Channel });
    }

    /// <summary>Whether this copy was installed, and can replace itself.</summary>
    public static bool CanInstall
    {
        get
        {
            try { return Manager().IsInstalled; }
            catch (Exception ex) { Log.Error("updates.installed", ex); return false; }
        }
    }

    /// <summary>The number of a newer version, or null when this is the newest one.</summary>
    public static async Task<string?> CheckAsync(CancellationToken stop = default)
    {
        if (CanInstall)
            return (await Manager().CheckForUpdatesAsync().WaitAsync(TimeSpan.FromSeconds(20), stop))?.TargetFullRelease.Version.ToString();
        // A copy that was not installed can't update itself, but it can say that there is something new.
        using var feed = JsonDocument.Parse(await Http.GetStringAsync($"{Latest}/releases.{Channel}.json", stop));
        return Newest(feed.RootElement, System.Version.Parse(Version));
    }

    internal static string? Newest(JsonElement feed, Version current)
    {
        var newest = feed.GetProperty("Assets").EnumerateArray()
            .Select(asset => System.Version.TryParse(asset.GetProperty("Version").GetString(), out var version) ? version : null)
            .Max();
        return newest > current ? newest!.ToString() : null;
    }

    /// <summary>Downloads the newer version, and starts it in place of this one.</summary>
    public static async Task InstallAsync(Action<int> progress, CancellationToken stop)
    {
        var manager = Manager();
        if (await manager.CheckForUpdatesAsync().WaitAsync(TimeSpan.FromSeconds(20), stop) is not { } update)
            return;
        await manager.DownloadUpdatesAsync(update, progress, stop);
        OnlyOne();
        manager.ApplyUpdatesAndRestart(update);
    }

    /// <summary>The updater ends whatever runs from the folder of the app. Another window may be removing something.</summary>
    private static void OnlyOne()
    {
        foreach (var process in System.Diagnostics.Process.GetProcessesByName(System.IO.Path.GetFileNameWithoutExtension(Environment.ProcessPath)))
            using (process)
                try
                {
                    if (process.Id != Environment.ProcessId && process.MainModule?.FileName == Environment.ProcessPath)
                        throw new System.IO.IOException("OddUninstaller is open somewhere else. Close it and try again.");
                }
                // It ended just now, or belongs to somebody else.
                catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { }
    }

    /// <summary>The same from a terminal. The newer version is put in place when this one has ended.</summary>
    public static async Task<string> RunAsync(bool onlyLook, CancellationToken stop)
    {
        try
        {
            if (onlyLook)
                return await CheckAsync(stop) is { } newer ? $"There is version {newer}. odduninstaller update installs it." : $"{Version} is the newest version.";
            var manager = Manager();
            if (!manager.IsInstalled)
                throw new InvalidOperationException($"This copy was not installed, so it can't update itself. Get the newest one from {Website}");
            if (await manager.CheckForUpdatesAsync().WaitAsync(stop) is not { } update)
                return $"{Version} is the newest version.";
            OnlyOne();
            await manager.DownloadUpdatesAsync(update, null, stop);
            OnlyOne();
            manager.WaitExitThenApplyUpdates(update, silent: true, restart: false);
            return $"Version {update.TargetFullRelease.Version} is being installed.";
        }
        catch (System.Net.Http.HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            throw new InvalidOperationException("There is no release to compare with.", ex);
        }
    }

    /// <summary>What changed in this version, as written for its release. Null when there are no notes, or no network.</summary>
    public static async Task<string?> NotesAsync(CancellationToken stop = default)
    {
        using var answer = await Http.GetAsync($"{Repository}/releases/download/v{Version}/notes.md", stop);
        return answer.IsSuccessStatusCode && answer.Content.Headers.ContentLength is null or < 64 * 1024 ? (await answer.Content.ReadAsStringAsync(stop)).Trim() : null;
    }
}
