namespace Runwind.Core.Time;

/// <summary>Picks the <see cref="IPlayheadClockFactory"/> for a <see cref="PlayheadSource"/> and makes the clock.</summary>
public sealed class PlayheadClockRegistry(IEnumerable<IPlayheadClockFactory> factories)
{
    private readonly IPlayheadClockFactory[] _factories = [.. factories];

    /// <exception cref="InvalidOperationException">No adapter makes a clock for this source.</exception>
    public IPlayheadClock Create(PlayheadSource source, LogTime start, LogTime end) =>
        (_factories.FirstOrDefault(factory => factory.Handles(source))
            ?? throw new InvalidOperationException($"No playhead clock for {source.GetType().Name}."))
        .Create(source, start, end);
}
