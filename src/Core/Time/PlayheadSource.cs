using Runwind.Core.Footage;

namespace Runwind.Core.Time;

/// <summary>What drives the Replay's playhead. A closed type: the registry picks the clock adapter by it.</summary>
public abstract record PlayheadSource
{
    private PlayheadSource() { }

    /// <summary>The clock runs on its own from <see cref="TimeProvider"/>: used when there is no Footage to follow.</summary>
    public sealed record Internal : PlayheadSource;

    /// <summary>
    /// The clock follows the video in the Footage player, through <paramref name="Sync"/>.
    /// <paramref name="Opened"/> completes when the video being opened is in the player, or can't be.
    /// </summary>
    public sealed record Footage(Sync Sync, Task<FootageOpenOutcome> Opened) : PlayheadSource;
}
