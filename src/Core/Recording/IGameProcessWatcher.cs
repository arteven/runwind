namespace Runwind.Core.Recording;

/// <summary>
/// Tells when the game is running. The capture engine starts when it appears and stops when it goes, and its going away is the
/// "game closed" stop. An extension point with one production adapter (the Linux <c>/proc</c> watcher in the Recorder), and a
/// scripted fake for tests.
/// </summary>
public interface IGameProcessWatcher
{
    /// <summary>
    /// What happens to the retail game, until cancelled. The first item says whether it is running now (nothing if it isn't);
    /// after that each appearance and disappearance. Other game versions (PTR, Classic) are never reported.
    /// </summary>
    IAsyncEnumerable<GameProcessChange> WatchAsync(CancellationToken cancellationToken);
}

/// <summary>What <see cref="IGameProcessWatcher.WatchAsync"/> gives. A closed type.</summary>
public abstract record GameProcessChange
{
    private GameProcessChange() { }

    /// <summary>The game is running. <paramref name="GameFolder"/> is its <c>_retail_</c> folder when that could be read.</summary>
    public sealed record Appeared(int ProcessId, string? GameFolder) : GameProcessChange;

    /// <summary>The game is gone.</summary>
    public sealed record Gone : GameProcessChange;
}
