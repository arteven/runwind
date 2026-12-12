using Runwind.Core.Runs;

namespace Runwind.Core.Library;

/// <summary>Where the Library's Runs are kept (ADR 0001: one folder per Run).</summary>
public interface ILibraryStore
{
    /// <summary>Every Run in the store. A Run that can't be read is left out and logged, never fatal.</summary>
    Task<IReadOnlyList<RunRecord>> ScanAsync(CancellationToken cancellationToken);

    /// <summary>Keeps a new Run and its Raider.IO snapshot (the raw response body).</summary>
    Task AddAsync(RunRecord run, byte[] raiderIoSnapshot, CancellationToken cancellationToken);

    /// <summary>The Raider.IO snapshot kept with a Run.</summary>
    Task<byte[]> ReadSnapshotAsync(RunId id, CancellationToken cancellationToken);
}
