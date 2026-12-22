namespace Runwind.Core.Runs;

/// <summary>
/// Where a Run comes from. A closed type: a new origin is a new case here, plus an
/// <see cref="IRunOriginSource"/> adapter. Equal origins are the same Run, so an origin is the
/// Library's dedupe key.
/// </summary>
public abstract record RunOrigin
{
    private RunOrigin() { }

    /// <summary>A Raider.IO run: the season slug and the run's id in it.</summary>
    public sealed record RaiderIo(string Season, long Id) : RunOrigin
    {
        public override string ToString() => $"raiderio:{Season}/{Id}";
    }

    /// <summary>
    /// A key the Recorder recorded from the player's own game. It carries the Run's own id, so it is never equal to
    /// another origin: a recorded Run is not deduplicated against a Raider.IO Run of the same key.
    /// </summary>
    public sealed record Recorded(RunId Id) : RunOrigin
    {
        public override string ToString() => $"recorded:{Id}";
    }
}
