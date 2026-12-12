using Microsoft.Extensions.Logging;
using Runwind.Core.Footage;
using Runwind.Core.Logs;
using Runwind.Core.Runs;
using Runwind.Core.Time;

namespace Runwind.Core.Library;

/// <summary>
/// The Library in memory: scanned from the store once at startup, newest first (the Run opened
/// last is the first row), and kept in step as Runs are added.
/// </summary>
/// <remarks>Raises <see cref="Changed"/> on whatever thread ran the awaiting caller, which is the UI thread for a user action.</remarks>
public sealed class RunLibrary(ILibraryStore store, ILogger<RunLibrary> logger)
{
    private readonly List<RunRecord> _runs = [];

    // One write of a Run at a time, so that a change can't be overwritten by one begun before it.
    private readonly SemaphoreSlim _writes = new(1, 1);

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
        await _writes.WaitAsync(cancellationToken);
        try
        {
            // The Run may have changed since the download began: its Log goes on the Run as it is now.
            var withLog = WithLog(Kept(run.Id) ?? run, resolved);
            await store.AttachLogAsync(withLog, files, cancellationToken);
            var index = IndexOf(run.Id);
            if (index >= 0)
            {
                // And a change made while the Log was being written stays.
                withLog = _runs[index] = WithLog(_runs[index], resolved);
            }

            Changed?.Invoke(this, EventArgs.Empty);
            return withLog;
        }
        finally
        {
            _writes.Release();
        }
    }

    /// <summary>
    /// Gives one of a Run's Footage a new Sync. It applies at once, and is then written to the store.
    /// </summary>
    /// <returns>False when it could not be written: it then lasts only until Runwind closes.</returns>
    public async Task<bool> SetSyncAsync(RunId id, FootagePlatform platform, string videoId, Sync sync, CancellationToken cancellationToken)
    {
        var index = IndexOf(id);
        if (index < 0)
        {
            logger.LogError("The Library has no Run {RunId} to keep a Sync of", id);
            return false;
        }

        _runs[index] = _runs[index] with
        {
            Footage = [.. _runs[index].Footage.Select(footage => footage.Platform == platform && footage.VideoId == videoId ? footage with { Sync = sync } : footage)],
        };
        Changed?.Invoke(this, EventArgs.Empty);

        await _writes.WaitAsync(cancellationToken);
        try
        {
            // The Run as it is when its turn comes, with whatever changed while this waited.
            await store.SaveAsync(Kept(id)!, cancellationToken);
            logger.LogInformation(
                "Kept the Sync of {Platform} Footage {VideoId} in Run {RunId}: video {FootageMs} ms is {LogMs} ms in the Log",
                platform, videoId, id, sync.Anchor.Footage.Milliseconds, sync.Anchor.Log.Milliseconds);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogError(ex, "The Sync of {Platform} Footage {VideoId} in Run {RunId} could not be saved", platform, videoId, id);
            return false;
        }
        finally
        {
            _writes.Release();
        }
    }

    private static RunRecord WithLog(RunRecord run, LogLocator log) => run with { Log = log, Summary = run.Summary with { HasLog = true } };

    private RunRecord? Kept(RunId id) => _runs.FirstOrDefault(run => run.Id == id);

    private int IndexOf(RunId id) => _runs.FindIndex(run => run.Id == id);
}
