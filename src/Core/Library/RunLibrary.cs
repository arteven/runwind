using Microsoft.Extensions.Logging;
using Runwind.Core.Runs;

namespace Runwind.Core.Library;

/// <summary>
/// The Library in memory: scanned from the store once at startup, newest first (the Run opened
/// last is the first row), and kept in step as Runs are added.
/// </summary>
/// <remarks>Raises <see cref="Changed"/> on whatever thread ran the awaiting caller, which is the UI thread for a user action.</remarks>
public sealed class RunLibrary(ILibraryStore store, ILogger<RunLibrary> logger)
{
    private readonly List<RunRecord> _runs = [];

    public event EventHandler? Changed;

    /// <summary>Every Run, newest first.</summary>
    public IReadOnlyList<RunRecord> Runs => _runs;

    public async Task LoadAsync(CancellationToken cancellationToken)
    {
        var scanned = await store.ScanAsync(cancellationToken);
        _runs.Clear();
        // ULIDs sort by the time they were made, so the newest sorts last.
        _runs.AddRange(scanned.OrderByDescending(run => run.Id.Value, StringComparer.Ordinal));
        logger.LogInformation("Library loaded with {RunCount} Runs", _runs.Count);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The Run already kept for this origin, or null. Raider.IO season + id is the dedupe key.</summary>
    public RunRecord? Find(RunOrigin origin) => _runs.FirstOrDefault(run => run.Origin == origin);

    /// <summary>Keeps a new Run and puts it at the top.</summary>
    public async Task AddAsync(RunRecord run, byte[] raiderIoSnapshot, CancellationToken cancellationToken)
    {
        await store.AddAsync(run, raiderIoSnapshot, cancellationToken);
        _runs.Insert(0, run);
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
