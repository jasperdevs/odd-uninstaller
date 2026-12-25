using System.IO;
using System.Text.Json;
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

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static Settings Load()
    {
        try
        {
            if (File.Exists(AppPaths.SettingsFile))
            {
                var settings = JsonSerializer.Deserialize<Settings>(File.ReadAllText(AppPaths.SettingsFile), Json) ?? new Settings();
                if (!Enum.IsDefined(settings.Sort))
                    settings.Sort = SortBy.Name;
                return settings;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Log.Error("settings.load", ex);
        }

        return new Settings { IsNew = true };
    }

    /// <summary>There were no settings yet: somebody is here for the first time.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool IsNew { get; private set; }

    public void Save()
    {
        try
        {
            Files.WriteWhole(AppPaths.SettingsFile, JsonSerializer.Serialize(this, Json));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Error("settings.save", ex);
        }
    }
}
