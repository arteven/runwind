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

    /// <summary>The availability check: whether the video can still be played, without keeping anything to play it with.</summary>
    Task<FootageAvailability> CheckAsync(FootageLocator locator, CancellationToken cancellationToken);
}

/// <summary>What resolving Footage came to. A closed type. The reasons are one line each, for the screen.</summary>
public abstract record FootageResolution
{
    private FootageResolution() { }

    /// <summary>
    /// The video streams from <paramref name="Stream"/>, a signed address that is never logged in full.
    /// Where the sound is served apart from the picture, it streams from <paramref name="Audio"/>.
    /// </summary>
    public sealed record Resolved(Uri Stream, Uri? Audio = null) : FootageResolution;

    /// <summary>The program the resolver runs is not installed.</summary>
    public sealed record ToolMissing(string Tool) : FootageResolution;

    /// <summary>There is no video to play: it was removed, is private, or could not be reached.</summary>
    public sealed record Unavailable(string Reason) : FootageResolution;
}

/// <summary>What an availability check found. A closed type. The reasons are one line each, for the screen.</summary>
public abstract record FootageAvailability
{
    private FootageAvailability() { }

    public sealed record Available : FootageAvailability;

    /// <summary>The video itself can't be played: it was removed, is private, or is kept from the public.</summary>
    public sealed record Gone(string Reason) : FootageAvailability;

    /// <summary>The program the resolver runs is not installed, so nothing was learnt about the video.</summary>
    public sealed record ToolMissing(string Tool) : FootageAvailability;

    /// <summary>The check could not find out, for example with the network down. Nothing was learnt about the video.</summary>
    public sealed record Unknown(string Reason) : FootageAvailability;
}
