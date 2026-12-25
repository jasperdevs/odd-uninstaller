namespace OddUninstaller.Engine;

/// <summary>A setting that a command can read and change.</summary>
/// <param name="Values">What it can be.</param>
/// <param name="Write">False when the value can't be used.</param>
public sealed record CommandSetting(string Name, string About, IReadOnlyList<string> Values, Func<string> Read, Func<string, bool> Write);

/// <summary>What the commands need from the program around the engine.</summary>
public sealed class CommandHost
{
    public string Version { get; init; } = "";
    public string DataFolder { get; init; } = "";
    public string Website { get; init; } = "";
    public Func<IReadOnlyList<CommandSetting>> Settings { get; init; } = () => [];
    /// <summary>Installs the newest version, or only looks for it. Gives what there is to say.</summary>
    public Func<bool, CancellationToken, Task<string>>? Update { get; init; }
    /// <summary>What changed in this version.</summary>
    public Func<CancellationToken, Task<string?>>? News { get; init; }
    /// <summary>Opens the window, with something to remove or without.</summary>
    public Action<string?>? Open { get; init; }
}
