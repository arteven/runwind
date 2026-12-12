namespace Runwind.Core.GameData;

/// <summary>What is going on with one source of game data.</summary>
public enum GameDataActivity
{
    Idle,

    /// <summary>Waiting for the sources ahead of it.</summary>
    Queued,

    /// <summary>Reading the cache, asking which version is out, or checking a download.</summary>
    Checking,

    Downloading,
}

/// <summary>Why the last update of a source left its copy as it was.</summary>
public enum GameDataProblemKind
{
    /// <summary>The source couldn't be reached.</summary>
    Unreachable,

    /// <summary>What it sent failed its sanity check.</summary>
    FailedCheck,

    /// <summary>The new copy couldn't be written to the cache.</summary>
    NotSaved,

    /// <summary>Something unexpected. The log has the detail.</summary>
    Broke,
}

/// <param name="Reason">A few words on what was wrong, empty when the log has all there is.</param>
public sealed record GameDataProblem(GameDataProblemKind Kind, string Reason);

/// <summary>One source of game data as it is now.</summary>
/// <param name="Copy">The copy in use, or null when there is none.</param>
/// <param name="Progress">How much of a download is in, from 0 to 1.</param>
/// <param name="Problem">Why the last update failed, or null. It lasts until the next attempt or a restart.</param>
public sealed record GameDataStatus(
    GameDataSourceId Source,
    GameDataCopyInfo? Copy,
    GameDataActivity Activity,
    double Progress,
    GameDataProblem? Problem);
