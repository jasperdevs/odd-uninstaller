namespace OddUninstaller.Engine;

/// <summary>A setting that a command can read and change.</summary>
/// <param name="Values">What it can be, or empty when it is free.</param>
/// <param name="Write">False when the value can't be used.</param>
public sealed record CommandSetting(string Name, string About, IReadOnlyList<string> Values, Func<string> Read, Func<string, bool> Write);

/// <summary>What the commands need from the program around the engine.</summary>
public sealed class CommandHost
{
    public string Version { get; init; } = typeof(CommandHost).Assembly.GetName().Version?.ToString(3) ?? "";
    public string DataFolder { get; init; } = "";
    public string Website { get; init; } = "https://jasperdevs.github.io/odd-uninstaller/";
    public Func<IReadOnlyList<CommandSetting>> Settings { get; init; } = () => [];
    /// <summary>Whether somebody can answer a question. A script can't, and is never made to wait.</summary>
    public bool CanAsk { get; init; } = true;
    /// <summary>Installs the newest version, or only looks for it.</summary>
    public Func<bool, TextWriter, Task<int>>? Update { get; init; }
    /// <summary>What changed in this version.</summary>
    public Func<CancellationToken, Task<string?>>? News { get; init; }
    /// <summary>Opens the window, with something to remove or without.</summary>
    public Action<string?>? Open { get; init; }
    /// <summary>Ctrl+C.</summary>
    public CancellationToken Stop { get; init; }
}
