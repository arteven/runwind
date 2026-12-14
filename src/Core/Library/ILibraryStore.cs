using Runwind.Core.Logs;
using Runwind.Core.Runs;

namespace Runwind.Core.Library;

/// <summary>Where the Library's Runs are kept (ADR 0001: one folder per Run).</summary>
public interface ILibraryStore
{
    /// <summary>Every Run in the store. A Run that can't be read is left out and logged, never fatal.</summary>
    Task<IReadOnlyList<RunRecord>> ScanAsync(CancellationToken cancellationToken);

    /// <summary>Keeps a new Run and its Raider.IO snapshot (the raw response body).</summary>
    Task AddAsync(RunRecord run, byte[] raiderIoSnapshot, CancellationToken cancellationToken);

    /// <summary>
    /// Keeps a change to a Run the store already has, such as a Footage's Sync. All or nothing: if this
    /// throws, the Run is as it was.
    /// </summary>
    Task SaveAsync(RunRecord run, CancellationToken cancellationToken);

    /// <summary>
    /// Keeps a Run's new Raider.IO snapshot in place of the one it has, and the Run itself as <paramref name="run"/>.
    /// All or nothing: if this throws, the Run and its snapshot are as they were.
    /// </summary>
    Task ReplaceSnapshotAsync(RunRecord run, byte[] raiderIoSnapshot, CancellationToken cancellationToken);

    /// <summary>The Raider.IO snapshot kept with a Run.</summary>
    Task<byte[]> ReadSnapshotAsync(RunId id, CancellationToken cancellationToken);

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
