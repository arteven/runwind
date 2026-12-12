namespace Runwind.Core.Footage;

/// <summary>
/// Turns a <see cref="FootageLocator"/> into something a player can open. It runs on every Replay:
/// stream addresses are signed and short-lived, so they are never kept.
/// </summary>
public interface IFootageResolver
{
    /// <summary>True when this adapter resolves <paramref name="locator"/>.</summary>
    bool Handles(FootageLocator locator);

    Task<FootageResolution> ResolveAsync(FootageLocator locator, CancellationToken cancellationToken);
}

/// <summary>What resolving Footage came to. A closed type. The reasons are one line each, for the screen.</summary>
public abstract record FootageResolution
{
    private FootageResolution() { }

    /// <summary>The video streams from <paramref name="Stream"/>, a signed address that is never logged in full.</summary>
    public sealed record Resolved(Uri Stream) : FootageResolution;

    /// <summary>The program the resolver runs is not installed.</summary>
    public sealed record ToolMissing(string Tool) : FootageResolution;

    /// <summary>There is no video to play: it was removed, is private, or could not be reached.</summary>
    public sealed record Unavailable(string Reason) : FootageResolution;
}
