using Runwind.Core.Library;
using Runwind.Core.Logs;
using Runwind.Core.Runs;

namespace Runwind.Testing;

/// <summary>A Library store that lives in memory. Set <see cref="AddFailure"/> to make keeping a Run fail.</summary>
public sealed class InMemoryLibraryStore : ILibraryStore
{
    private readonly Dictionary<RunId, (RunRecord Run, byte[] Snapshot)> _runs = [];

    /// <summary>Thrown by <see cref="AddAsync"/> while set.</summary>
    public Exception? AddFailure { get; set; }

    /// <summary>Thrown by <see cref="SaveAsync"/> while set, after nothing has been kept.</summary>
    public Exception? SaveFailure { get; set; }

    /// <summary>Thrown by <see cref="ReplaceSnapshotAsync"/> while set, after nothing has been kept.</summary>
    public Exception? ReplaceSnapshotFailure { get; set; }

    /// <summary>Thrown by <see cref="ScanAsync"/> while set.</summary>
    public Exception? ScanFailure { get; set; }

    /// <summary>Thrown by <see cref="AttachLogAsync"/> while set, after nothing has been kept.</summary>
    public Exception? AttachLogFailure { get; set; }

    /// <summary>Thrown by <see cref="ReadLogAsync"/> while set.</summary>
    public Exception? ReadLogFailure { get; set; }

    /// <summary>Thrown by <see cref="RemoveAsync"/> while set, after nothing has been removed.</summary>
    public Exception? RemoveFailure { get; set; }

    /// <summary>While set, <see cref="ReadLogAsync"/> waits for this task, so a test can look at the app while a Replay is loading.</summary>
    public Task? ReadLogGate { get; set; }

    /// <summary>How many times a Log was read.</summary>
    public int LogReads { get; private set; }

    /// <summary>The Log files kept with each Run, by name.</summary>
    public Dictionary<RunId, IReadOnlyList<LogFile>> LogFiles { get; } = [];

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

    public Task SaveAsync(RunRecord run, CancellationToken cancellationToken)
    {
        if (SaveFailure is not null)
        {
            return Task.FromException(SaveFailure);
        }

        if (!_runs.TryGetValue(run.Id, out var entry))
        {
            return Task.FromException(new FileNotFoundException($"No Run {run.Id}"));
        }

        _runs[run.Id] = (run, entry.Snapshot);
        return Task.CompletedTask;
    }

    public Task ReplaceSnapshotAsync(RunRecord run, byte[] raiderIoSnapshot, CancellationToken cancellationToken)
    {
        if (ReplaceSnapshotFailure is not null)
        {
            return Task.FromException(ReplaceSnapshotFailure);
        }

        if (!_runs.ContainsKey(run.Id))
        {
            return Task.FromException(new FileNotFoundException($"No Run {run.Id}"));
        }

        _runs[run.Id] = (run, raiderIoSnapshot);
        return Task.CompletedTask;
    }

    public Task<byte[]> ReadSnapshotAsync(RunId id, CancellationToken cancellationToken) =>
        _runs.TryGetValue(id, out var entry) ? Task.FromResult(entry.Snapshot) : Task.FromException<byte[]>(new FileNotFoundException($"No Run {id}"));

    public Task AttachLogAsync(RunRecord run, IReadOnlyList<LogFile> files, CancellationToken cancellationToken)
    {
        if (AttachLogFailure is not null)
        {
            return Task.FromException(AttachLogFailure);
        }

        if (!_runs.TryGetValue(run.Id, out var entry))
        {
            return Task.FromException(new FileNotFoundException($"No Run {run.Id}"));
        }

        _runs[run.Id] = (run, entry.Snapshot);
        LogFiles[run.Id] = files;
        return Task.CompletedTask;
    }

    public async Task<IReadOnlyList<LogFile>> ReadLogAsync(RunRecord run, CancellationToken cancellationToken)
    {
        LogReads++;
        if (ReadLogGate is not null)
        {
            await ReadLogGate.WaitAsync(cancellationToken);
        }

        if (ReadLogFailure is not null)
        {
            throw ReadLogFailure;
        }

        return LogFiles.TryGetValue(run.Id, out var files) ? files : throw new DirectoryNotFoundException($"No Log for {run.Id}");
    }

    public Task RemoveAsync(RunId id, CancellationToken cancellationToken)
    {
        if (RemoveFailure is not null)
        {
            return Task.FromException(RemoveFailure);
        }

        _runs.Remove(id);
        LogFiles.Remove(id);
        return Task.CompletedTask;
    }
}
