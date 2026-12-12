namespace Runwind.Core.Time;

/// <summary>What drives the Replay's playhead. A closed type: the registry picks the clock adapter by it.</summary>
public abstract record PlayheadSource
{
    private PlayheadSource() { }

    /// <summary>The clock runs on its own from <see cref="TimeProvider"/>: used when there is no Footage to follow.</summary>
    public sealed record Internal : PlayheadSource;
}
