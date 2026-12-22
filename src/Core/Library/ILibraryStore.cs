using Runwind.Core.Logs;
using Runwind.Core.Runs;

namespace Runwind.Core.Library;

/// <summary>Where the Library's Runs are kept (ADR 0001: one folder per Run).</summary>
public interface ILibraryStore
{
    /// <summary>Every Run in the store. A Run that can't be read is left out and logged, never fatal.</summary>
    Task<IReadOnlyList<RunRecord>> ScanAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Keeps a new Run and its raw files, by name. The files are written first and the Run last, so that a failure
    /// leaves no Run. All or nothing: if this throws, the store has nothing of it. The store doesn't know what the
    /// files are; the Run's <see cref="IRunFactsReader"/> does.
    /// </summary>
    Task AddAsync(RunRecord run, IReadOnlyList<RawFile> files, CancellationToken cancellationToken);

    /// <summary>
    /// Keeps a new Run with its raw files and its Log files in one go: a recorded Run arrives with the slice of the
    /// combat log it is made of, which is its Log. <paramref name="run"/> names that Log. All or nothing, as the other overload.
    /// </summary>
    Task AddAsync(RunRecord run, IReadOnlyList<RawFile> files, IReadOnlyList<LogFile> logFiles, CancellationToken cancellationToken);

    /// <summary>
    /// Keeps a change to a Run the store already has, such as a Footage's Sync. All or nothing: if this
    /// throws, the Run is as it was.
    /// </summary>
    Task SaveAsync(RunRecord run, CancellationToken cancellationToken);

    /// <summary>
    /// Keeps these raw files with a Run the store already has: a file of the same name is replaced, one the Run
    /// didn't have is added, and the Run's other files stay. The Run itself is kept as <paramref name="run"/>.
    /// All or nothing: if this throws, the Run and its files are as they were.
    /// </summary>
    Task ReplaceFilesAsync(RunRecord run, IReadOnlyList<RawFile> files, CancellationToken cancellationToken);

    /// <summary>The bytes of the raw file <paramref name="name"/> kept with a Run. Throws an <see cref="IOException"/> when there is none, and an <see cref="ArgumentException"/> when <paramref name="name"/> is not a plain file name (see <see cref="RawFile"/>).</summary>
    Task<byte[]> ReadFileAsync(RunId id, string name, CancellationToken cancellationToken);

    /// <summary>
    /// Keeps a Run's Log: every raw response under the Run's folder, then the Run itself as
    /// <paramref name="run"/> (which names the Log). All or nothing: if this throws, the Run is as
    /// it was and no part of the Log is left in its folder.
    /// </summary>
    Task AttachLogAsync(RunRecord run, IReadOnlyList<LogFile> files, CancellationToken cancellationToken);

    /// <summary>
    /// The raw responses of the Log <paramref name="run"/> names, as <see cref="AttachLogAsync"/> kept them.
    /// Throws an <see cref="IOException"/> when they can't be read.
    /// </summary>
    Task<IReadOnlyList<LogFile>> ReadLogAsync(RunRecord run, CancellationToken cancellationToken);

    /// <summary>
    /// Deletes a Run and everything kept with it, for good. All or nothing: if this throws, the Run is as
    /// it was. Removing a Run the store doesn't have does nothing.
    /// </summary>
    Task RemoveAsync(RunId id, CancellationToken cancellationToken);
}
