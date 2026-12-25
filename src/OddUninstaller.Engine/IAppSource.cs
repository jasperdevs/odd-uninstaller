namespace OddUninstaller.Engine;

/// <summary>One place apps come from.</summary>
public interface IAppSource
{
    Task<IReadOnlyList<InstalledApp>> ListAsync(CancellationToken stop);
}

/// <summary>What a removal would do beyond the app itself.</summary>
public sealed record RemovalPlan
{
    /// <summary>Set when it can't or must not be removed, in plain words.</summary>
    public string? Refused { get; init; }
    /// <summary>Other packages that go with it, because they need it.</summary>
    public IReadOnlyList<string> AlsoRemoved { get; init; } = [];
}
