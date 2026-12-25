using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using OddUninstaller.Engine;

namespace OddUninstaller.Services;

internal enum SortBy { Name, Size, Installed, LastUsed }

/// <summary>What can be changed. A file that is missing or broken means the settings of a new computer.</summary>
internal sealed class Settings
{
    public string Language { get; set; } = "auto";
    public double UiScale { get; set; } = 1;
    public bool DisableAnimations { get; set; }
    /// <summary>Uninstallers that can do without questions are told to. Several at once are always asked for that.</summary>
    public bool QuietUninstallers { get; set; }
    public bool CheckForUpdates { get; set; } = true;
    public bool ShowNewsAfterUpdate { get; set; } = true;
    public string LastNewsSeen { get; set; } = "";
    public SortBy Sort { get; set; } = SortBy.Name;
    /// <summary>The first start was there. Settings that were written before there was one belong to somebody who knows the app.</summary>
    public bool Welcomed { get; set; } = true;

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static Settings Load()
    {
        try
        {
            if (File.Exists(AppPaths.SettingsFile))
            {
                var settings = JsonSerializer.Deserialize<Settings>(Files.ReadWhole(AppPaths.SettingsFile), Json) ?? new Settings();
                settings._before = settings.Values();
                if (!Enum.IsDefined(settings.Sort))
                    settings.Sort = SortBy.Name;
                return settings;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Log.Error("settings.load", ex);
        }

        var fresh = new Settings { IsNew = true, Welcomed = false };
        fresh._before = fresh.Values();
        return fresh;
    }

    private JsonObject? _before;

    private JsonObject Values() => JsonSerializer.SerializeToNode(this, Json)!.AsObject();

    /// <summary>There were no settings yet: somebody is here for the first time.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool IsNew { get; private set; }

    private static JsonObject OnDisk()
    {
        try { return File.Exists(AppPaths.SettingsFile) && JsonNode.Parse(Files.ReadWhole(AppPaths.SettingsFile)) is JsonObject all ? all : []; }
        catch (JsonException) { return []; }
    }

    /// <summary>Throws when it can't be written, for a command that says so.</summary>
    public void Write()
    {
        // A command can have changed something while the window was open. Only what changed here is written over it.
        var (all, now) = (OnDisk(), Values());
        foreach (var (name, value) in now)
            if (!all.ContainsKey(name) || _before is null || !JsonNode.DeepEquals(value, _before[name]))
                all[name] = value?.DeepClone();
        Files.WriteWhole(AppPaths.SettingsFile, all.ToJsonString(Json));
        _before = now;
    }

    public void Save()
    {
        try
        {
            Write();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Error("settings.save", ex);
        }
    }
}
