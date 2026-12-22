using Runwind.Core.Logs;

namespace Runwind.Core.Runs;

/// <summary>
/// Picks the <see cref="IRunFactsReader"/> for a Run's <see cref="RunOrigin"/>. Every place that reads a Run's
/// facts goes through it, so none of them knows what an origin's raw files are.
/// </summary>
public sealed class RunFactsReaderRegistry(IEnumerable<IRunFactsReader> readers)
{
    private readonly IRunFactsReader[] _readers = [.. readers];

    /// <remarks>The first reader that handles the origin is the one, so a reader for a narrower kind of origin goes before a broader one.</remarks>
    /// <exception cref="InvalidOperationException">No reader handles this kind of origin.</exception>
    public IRunFactsReader ReaderFor(RunOrigin origin) =>
        _readers.FirstOrDefault(reader => reader.Handles(origin))
        ?? throw new InvalidOperationException($"No Run facts reader for {origin.GetType().Name} ({origin}).");

    /// <summary>The raw files a Run of this origin keeps its facts in.</summary>
    public IReadOnlyList<string> RawFileNames(RunOrigin origin) => ReaderFor(origin).RawFileNames(origin);

    /// <summary>The raw files what the origin answered with is kept as.</summary>
    public IReadOnlyList<RawFile> RawFilesFrom(RunOrigin origin, byte[] response) => ReaderFor(origin).RawFilesFrom(origin, response);

    public RunFactsResult Read(RunOrigin origin, IReadOnlyList<RawFile> files) => ReaderFor(origin).Read(origin, files);

    /// <summary>Reads the facts of a Run whose Log may hold them (see <see cref="IRunFactsReader"/>).</summary>
    public RunFactsResult Read(RunOrigin origin, IReadOnlyList<RawFile> files, IReadOnlyList<LogFile> log) => ReaderFor(origin).Read(origin, files, log);
}
