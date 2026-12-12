namespace Runwind.Core.Time;

/// <summary>Makes <see cref="InternalPlayheadClock"/>s for <see cref="PlayheadSource.Internal"/>.</summary>
public sealed class InternalPlayheadClockFactory(TimeProvider timeProvider) : IPlayheadClockFactory
{
    public bool Handles(PlayheadSource source) => source is PlayheadSource.Internal;

    public IPlayheadClock Create(PlayheadSource source, LogTime start, LogTime end) => new InternalPlayheadClock(timeProvider, start, end);
}
