using Runwind.Core.Library;
using Runwind.Core.Runs;

namespace Runwind.Testing;

/// <summary>A Library store that lives in memory. Set <see cref="AddFailure"/> to make keeping a Run fail.</summary>
public sealed class InMemoryLibraryStore : ILibraryStore
{
    private readonly Dictionary<RunId, (RunRecord Run, byte[] Snapshot)> _runs = [];

    /// <summary>Thrown by <see cref="AddAsync"/> while set.</summary>
    public Exception? AddFailure { get; set; }

    /// <summary>Thrown by <see cref="ScanAsync"/> while set.</summary>
    public Exception? ScanFailure { get; set; }

    /// <summary>The Runs kept so far.</summary>
    public IReadOnlyCollection<RunRecord> Runs => [.. _runs.Values.Select(entry => entry.Run)];

    /// <summary>Keeps a Run as if an earlier session had opened it.</summary>
    public void Seed(RunRecord run, byte[] snapshot) => _runs[run.Id] = (run, snapshot);

    public Task<IReadOnlyList<RunRecord>> ScanAsync(CancellationToken cancellationToken) =>
        ScanFailure is not null
            ? Task.FromException<IReadOnlyList<RunRecord>>(ScanFailure)
            : Task.FromResult<IReadOnlyList<RunRecord>>([.. _runs.Values.Select(entry => entry.Run)]);

    public Task AddAsync(RunRecord run, byte[] raiderIoSnapshot, CancellationToken cancellationToken)
    {
        if (AddFailure is not null)
        {
            return Task.FromException(AddFailure);
        }

        _runs[run.Id] = (run, raiderIoSnapshot);
        return Task.CompletedTask;
    }

    public Task<byte[]> ReadSnapshotAsync(RunId id, CancellationToken cancellationToken) =>
        _runs.TryGetValue(id, out var entry) ? Task.FromResult(entry.Snapshot) : Task.FromException<byte[]>(new FileNotFoundException($"No Run {id}"));
}
