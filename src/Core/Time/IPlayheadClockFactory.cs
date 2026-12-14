namespace Runwind.Core.Time;

/// <summary>Makes the <see cref="IPlayheadClock"/> for one kind of <see cref="PlayheadSource"/>.</summary>
public interface IPlayheadClockFactory
{
    /// <summary>True when this adapter makes clocks for <paramref name="source"/>.</summary>
    bool Handles(PlayheadSource source);

    /// <param name="start">Where the playhead begins.</param>
    /// <param name="end">The end of the Run. The playhead never goes past it.</param>
    IPlayheadClock Create(PlayheadSource source, LogTime start, LogTime end);
}
