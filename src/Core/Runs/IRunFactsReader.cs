using Runwind.Core.Logs;

namespace Runwind.Core.Runs;

/// <summary>
/// Reads a Run's <see cref="RunFacts"/> from the raw files kept with it, for the kinds of origin it
/// <see cref="Handles"/>. An extension point: <see cref="RunFactsReaderRegistry"/> picks the reader.
/// </summary>
public interface IRunFactsReader
{
    bool Handles(RunOrigin origin);

    /// <summary>The names of the raw files <see cref="Read"/> needs, as the Library keeps them.</summary>
    IReadOnlyList<string> RawFileNames(RunOrigin origin);

    /// <summary>The raw files that what the origin answered with is kept as.</summary>
    IReadOnlyList<RawFile> RawFilesFrom(RunOrigin origin, byte[] response);

    /// <summary>Reads the facts. Never throws on bad input: a file that is missing or not what was expected is <see cref="RunFactsResult.Unreadable"/>.</summary>
    RunFactsResult Read(RunOrigin origin, IReadOnlyList<RawFile> files);

    /// <summary>
    /// Reads the facts of a Run whose Log holds them: a recorded Run's facts and combat events come from the slice of the game's
    /// combat log, read once. A reader whose facts are in its raw files ignores the Log.
    /// </summary>
    RunFactsResult Read(RunOrigin origin, IReadOnlyList<RawFile> files, IReadOnlyList<LogFile> log) => Read(origin, files);
}
