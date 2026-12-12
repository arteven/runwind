using Microsoft.Extensions.Logging;
using Runwind.Core.Logs;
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

    /// <summary>True when the last <see cref="LoadAsync"/> could not read the Library, so the Runs shown may be missing some.</summary>
    public bool LoadFailed { get; private set; }

    /// <summary>Reads the Library from the store. A store that can't be read (a disk error, no access) leaves the Library empty and sets <see cref="LoadFailed"/>.</summary>
    public async Task LoadAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<RunRecord> scanned;
        try
        {
            scanned = await store.ScanAsync(cancellationToken);
            LoadFailed = false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogError(ex, "The Library could not be read");
            scanned = [];
            LoadFailed = true;
        }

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

    /// <summary>Keeps a Run's Log, and the Run as the Library lists it from now on: with its Log, in the same row.</summary>
    /// <returns>The Run as it is now.</returns>
    public async Task<RunRecord> AttachLogAsync(RunRecord run, LogLocator resolved, IReadOnlyList<LogFile> files, CancellationToken cancellationToken)
    {
        var withLog = run with { Log = resolved, Summary = run.Summary with { HasLog = true } };
        await store.AttachLogAsync(withLog, files, cancellationToken);
        var index = _runs.FindIndex(kept => kept.Id == run.Id);
        if (index >= 0)
        {
            _runs[index] = withLog;
        }

        Changed?.Invoke(this, EventArgs.Empty);
        return withLog;
    }
}
