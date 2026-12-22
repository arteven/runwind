using Microsoft.Extensions.Logging;
using Runwind.Core.Footage;
using Runwind.Core.Logs;
using Runwind.Core.Runs;
using Runwind.Core.Threading;
using Runwind.Core.Time;

namespace Runwind.Core.Library;

/// <summary>
/// The Library in memory: scanned from the store once at startup, newest first (the Run opened
/// last is the first row), and kept in step as Runs are added.
/// </summary>
/// <remarks>
/// Raises <see cref="Changed"/> on whatever thread ran the awaiting caller, which is the UI thread for a user action.
/// A Run added from another thread (the Recorder's) is put in the list and announced on the thread the Library was loaded on.
/// </remarks>
public sealed class RunLibrary(ILibraryStore store, ILogger<RunLibrary> logger) : IUiLoopBound
{
    private readonly List<RunRecord> _runs = [];

    private static readonly TimeSpan ContextWait = TimeSpan.FromSeconds(2);

    // One write of a Run at a time, so that a change can't be overwritten by one begun before it.
    private readonly SemaphoreSlim _writes = new(1, 1);

    // The Runs being removed for room: they can't be Saved any more. Touched on the context the Library was loaded on only.
    private readonly HashSet<RunId> _removing = [];

    // The context the Library was loaded on, the UI's: where a Run added from elsewhere is put in the list.
    private SynchronizationContext? _context;

    // Set once the UI's loop has ended: nothing runs what is posted to the context any more, so nothing is posted.
    private volatile bool _loopEnded;

    public event EventHandler? Changed;

    /// <inheritdoc/>
    public void UiLoopEnded() => _loopEnded = true;

    /// <summary>
    /// Raised, after <see cref="Changed"/>, with the Run's id when a Run that had a Log has been given another
    /// (or the same one downloaded again): whatever was built from the old copy is out of date.
    /// </summary>
    public event EventHandler<RunId>? LogReplaced;

    /// <summary>
    /// Raised, after <see cref="Changed"/>, with the Run's id when a Run has been given a new Raider.IO snapshot:
    /// whatever was built from the old one is out of date.
    /// </summary>
    public event EventHandler<RunId>? Refreshed;

    /// <summary>Every Run, newest first.</summary>
    public IReadOnlyList<RunRecord> Runs => _runs;

    /// <summary>True once <see cref="LoadAsync"/> has finished, whatever it found.</summary>
    public bool IsLoaded { get; private set; }

    /// <summary>True when the last <see cref="LoadAsync"/> could not read the Library, so the Runs shown may be missing some.</summary>
    public bool LoadFailed { get; private set; }

    /// <summary>Reads the Library from the store. A store that can't be read (a disk error, no access) leaves the Library empty and sets <see cref="LoadFailed"/>.</summary>
    public async Task LoadAsync(CancellationToken cancellationToken)
    {
        _context ??= SynchronizationContext.Current;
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
        IsLoaded = true;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The Run already kept for this origin, or null. Raider.IO season + id is the dedupe key.</summary>
    public RunRecord? Find(RunOrigin origin) => _runs.FirstOrDefault(run => run.Origin == origin);

    /// <summary>Keeps a new Run and puts it at the top.</summary>
    public Task AddAsync(RunRecord run, IReadOnlyList<RawFile> files, CancellationToken cancellationToken) => AddAsync(run, files, [], cancellationToken);

    /// <summary>Keeps a new Run with its Log files (a recorded Run's slice) and puts it at the top.</summary>
    public async Task AddAsync(RunRecord run, IReadOnlyList<RawFile> files, IReadOnlyList<LogFile> logFiles, CancellationToken cancellationToken)
    {
        await store.AddAsync(run, files, logFiles, cancellationToken);
        await OnLoadContextAsync(() =>
        {
            _runs.Insert(0, run);
            Changed?.Invoke(this, EventArgs.Empty);
        });
    }

    // Runs `action` on the context the Library was loaded on, and waits for it; at once when that is where this already is.
    // A loop that has ended (Runwind is closing: see UiLoopEnded) is not posted to. A context that is alive but doesn't run it within a few seconds is not waited for:
    // the action then runs here, once, whichever of the two gets to it first. That is the one case where the list is touched off its
    // own thread, and nothing else is using it by then.
    private Task OnLoadContextAsync(Action action) =>
        OnLoadContextAsync(() =>
        {
            action();
            return true;
        });

    private async Task<T> OnLoadContextAsync<T>(Func<T> action)
    {
        if (_context is null || _loopEnded || SynchronizationContext.Current == _context)
        {
            return action();
        }

        var claimed = 0;
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        _context.Post(
            _ =>
            {
                if (Interlocked.Exchange(ref claimed, 1) != 0)
                {
                    return;
                }

                try
                {
                    done.SetResult(action());
                }
                catch (Exception ex)
                {
                    done.SetException(ex);
                }
            },
            null);

        if (await Task.WhenAny(done.Task, Task.Delay(ContextWait)) != done.Task && Interlocked.Exchange(ref claimed, 1) == 0)
        {
            logger.LogWarning("The thread the Library was loaded on did not answer within {Seconds} s: using the Library here", ContextWait.TotalSeconds);
            return action();
        }

        return await done.Task;
    }

    /// <summary>The Runs as they are now, read on the thread the Library was loaded on: for what runs elsewhere (the pruner) and must not read the list as it changes.</summary>
    public Task<IReadOnlyList<RunRecord>> SnapshotAsync() => OnLoadContextAsync<IReadOnlyList<RunRecord>>(() => [.. _runs]);

    /// <summary>
    /// Removes a Run from the Library, deleting everything the store keeps of it. It waits for a write of
    /// the Run under way, so that none lands after it.
    /// </summary>
    /// <returns>False when it could not be deleted: the Run stays as it was.</returns>
    public async Task<bool> RemoveAsync(RunId id, CancellationToken cancellationToken) =>
        await RemoveCoreAsync(id, temporaryOnly: false, cancellationToken) is not null;

    /// <summary>
    /// Removes a Run to make room for Recordings, only if it still has a Recording and is still Temporary when its turn comes: a Run
    /// the user Saved since it was chosen stays. From the moment it is chosen it can't be Saved (<see cref="SetSavedAsync"/> says no).
    /// </summary>
    /// <returns>The Run as it was, which names its Recording's files; null when it stays.</returns>
    public Task<RunRecord?> RemoveTemporaryAsync(RunId id, CancellationToken cancellationToken) => RemoveCoreAsync(id, temporaryOnly: true, cancellationToken);

    private async Task<RunRecord?> RemoveCoreAsync(RunId id, bool temporaryOnly, CancellationToken cancellationToken)
    {
        await _writes.WaitAsync(cancellationToken);
        RunRecord? removed = null;
        try
        {
            removed = await OnLoadContextAsync(() =>
            {
                var run = Kept(id);
                if (run is null || (temporaryOnly && !run.IsTemporary))
                {
                    return null;
                }

                _removing.Add(id);
                return run;
            });
            if (removed is null)
            {
                logger.LogDebug("Run {RunId} is gone or no longer Temporary: left alone", id);
                return null;
            }

            await store.RemoveAsync(id, cancellationToken);
            // The list is the UI's: a Run removed from elsewhere (the pruner's thread) leaves it on the thread the Library was loaded on.
            await OnLoadContextAsync(() => _runs.RemoveAll(run => run.Id == id));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogError(ex, "Run {RunId} could not be removed from the Library", id);
            return null;
        }
        finally
        {
            await OnLoadContextAsync(() => _removing.Remove(id));
            _writes.Release();
        }

        logger.LogInformation("Removed Run {RunId} from the Library", id);
        await OnLoadContextAsync(() => Changed?.Invoke(this, EventArgs.Empty));
        return removed;
    }

    /// <summary>
    /// Keeps a Run's Log, and the Run as the Library lists it from now on: with its Log, in the same row.
    /// A Run that has a Log has it replaced, the Footage and their Syncs untouched: a Sync is tied to the Log's own
    /// clock (<c>dungeonstart</c>), which every upload of the same key shares.
    /// </summary>
    /// <returns>The Run as it is now.</returns>
    public async Task<RunRecord> AttachLogAsync(RunRecord run, LogLocator resolved, IReadOnlyList<LogFile> files, CancellationToken cancellationToken)
    {
        await _writes.WaitAsync(cancellationToken);
        try
        {
            // The Run may have changed since the download began: its Log goes on the Run as it is now.
            var hadLog = (Kept(run.Id) ?? run).Log is not null;
            var withLog = WithLog(Kept(run.Id) ?? run, resolved);
            await store.AttachLogAsync(withLog, files, cancellationToken);
            var index = IndexOf(run.Id);
            if (index >= 0)
            {
                // And a change made while the Log was being written stays.
                withLog = _runs[index] = WithLog(_runs[index], resolved);
            }

            Changed?.Invoke(this, EventArgs.Empty);
            if (hadLog)
            {
                LogReplaced?.Invoke(this, run.Id);
            }

            return withLog;
        }
        finally
        {
            _writes.Release();
        }
    }

    /// <summary>
    /// Keeps a Run's new raw files, as its origin's reader named them, and the Run as <see cref="RunRecord.Refreshed"/> makes it of the facts in it.
    /// </summary>
    /// <param name="checkedAgainst">The Log the Run had when the facts were checked against it; null for none.</param>
    /// <returns>
    /// Nothing is kept unless it is <see cref="SnapshotReplacement.Replaced"/>: the Run may have been removed, or
    /// have been given another Log than the one the facts were checked against.
    /// </returns>
    public async Task<SnapshotReplacement> ReplaceSnapshotAsync(RunId id, RunFacts facts, IReadOnlyList<RawFile> files, LogLocator? checkedAgainst, CancellationToken cancellationToken)
    {
        await _writes.WaitAsync(cancellationToken);
        try
        {
            if (Kept(id) is not { } before)
            {
                return new SnapshotReplacement.Removed();
            }

            if (before.Log != checkedAgainst)
            {
                return new SnapshotReplacement.LogChanged(before);
            }

            var refreshed = before.Refreshed(facts);
            await store.ReplaceFilesAsync(refreshed, files, cancellationToken);
            var index = IndexOf(id);
            if (index >= 0)
            {
                // A change made while the snapshot was being written stays.
                refreshed = _runs[index] = _runs[index].Refreshed(facts);
            }

            Changed?.Invoke(this, EventArgs.Empty);
            Refreshed?.Invoke(this, id);
            return new SnapshotReplacement.Replaced(refreshed, [.. refreshed.Footage.Where(footage => !before.Footage.Any(footage.IsSameVideo))]);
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
    public async Task<bool> SetSyncAsync(RunId id, FootageLocator locator, Sync sync, CancellationToken cancellationToken)
    {
        var saved = await ChangeFootageAsync(id, locator, footage => footage with { Sync = sync }, "Sync", cancellationToken);
        if (saved)
        {
            logger.LogInformation(
                "Kept the Sync of {Platform} Footage {VideoId} in Run {RunId}: video {FootageMs} ms is {LogMs} ms in the Log",
                locator.Platform, locator.Id, id, sync.Anchor.Footage.Milliseconds, sync.Anchor.Log.Milliseconds);
        }

        return saved;
    }

    /// <summary>
    /// Keeps what an availability check found about one of a Run's Footage. It applies at once, and is
    /// then written to the store.
    /// </summary>
    /// <returns>False when it could not be written: it then lasts only until Runwind closes.</returns>
    public async Task<bool> SetCheckAsync(RunId id, FootageLocator locator, FootageCheck check, CancellationToken cancellationToken)
    {
        var saved = await ChangeFootageAsync(id, locator, footage => footage with { Check = check }, "availability", cancellationToken);
        if (saved)
        {
            logger.LogDebug("Kept the availability of {Platform} Footage {VideoId} in Run {RunId}", locator.Platform, locator.Id, id);
        }

        return saved;
    }

    /// <summary>
    /// Keeps whether a player of one Run is a Tracked player, against their role's default for this Run alone. It applies
    /// at once, and is then written to the store.
    /// </summary>
    /// <returns>False when it could not be written: it then lasts only until Runwind closes.</returns>
    public async Task<bool> SetTrackedAsync(RunId id, RosterMember member, bool tracked, CancellationToken cancellationToken)
    {
        var saved = await ChangeAsync(id, run => TrackedPlayers.With(run, member, tracked), "Tracked players", cancellationToken);
        if (saved)
        {
            logger.LogInformation("Kept the Tracked players of Run {RunId}: the {Role} is now {Tracked}", id, member.Role, tracked ? "tracked" : "not tracked");
        }

        return saved;
    }

    /// <summary>
    /// Saves a Run's Recording, or makes it Temporary again. It applies at once, and is then written to the store. Only a Run
    /// that has a Recording can be either: a Run with no video is never Temporary, so there is nothing to keep.
    /// </summary>
    /// <returns>False when the Run has no Recording, or could not be written: it then lasts only until Runwind closes.</returns>
    public async Task<bool> SetSavedAsync(RunId id, bool saved, CancellationToken cancellationToken)
    {
        if (Kept(id) is not { } run || !run.HasRecording)
        {
            logger.LogWarning("Run {RunId} has no Recording to {Action}", id, saved ? "save" : "make temporary");
            return false;
        }

        if (_removing.Contains(id))
        {
            logger.LogWarning("Run {RunId} is being deleted to make room: it can't be {Action} now", id, saved ? "Saved" : "made Temporary");
            return false;
        }

        var kept = await ChangeAsync(id, change => change with { Saved = saved }, saved ? "Saved flag" : "Temporary flag", cancellationToken);
        if (kept)
        {
            logger.LogInformation("Run {RunId} is {State}", id, saved ? "Saved" : "Temporary");
        }

        return kept;
    }

    private Task<bool> ChangeFootageAsync(
        RunId id,
        FootageLocator locator,
        Func<RunFootage, RunFootage> change,
        string what,
        CancellationToken cancellationToken) =>
        ChangeAsync(
            id,
            run => run with { Footage = [.. run.Footage.Select(footage => footage.Locator == locator ? change(footage) : footage)] },
            $"{what} of {locator.Platform} Footage {locator.Id}",
            cancellationToken);

    // One change of a Run the Library has: in memory at once, then written to the store.
    private async Task<bool> ChangeAsync(RunId id, Func<RunRecord, RunRecord> change, string what, CancellationToken cancellationToken)
    {
        var index = IndexOf(id);
        if (index < 0)
        {
            // A Run removed while something of it was under way, as a check of its Footage.
            logger.LogWarning("The Library has no Run {RunId} to keep the {What} of", id, what);
            return false;
        }

        _runs[index] = change(_runs[index]);
        Changed?.Invoke(this, EventArgs.Empty);

        await _writes.WaitAsync(cancellationToken);
        try
        {
            // The Run as it is when its turn comes, with whatever changed while this waited.
            if (Kept(id) is not { } run)
            {
                logger.LogDebug("Run {RunId} was removed before its {What} was saved", id, what);
                return false;
            }

            await store.SaveAsync(run, cancellationToken);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogError(ex, "The {What} of Run {RunId} could not be saved", what, id);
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

/// <summary>What keeping a Run's new Raider.IO snapshot came to. A closed type.</summary>
public abstract record SnapshotReplacement
{
    private SnapshotReplacement() { }

    /// <summary>The snapshot is kept. <paramref name="Run"/> is the Run as it is now, <paramref name="Added"/> its new Footage.</summary>
    public sealed record Replaced(RunRecord Run, IReadOnlyList<RunFootage> Added) : SnapshotReplacement;

    /// <summary>The Run has another Log than the one checked against: <paramref name="Run"/> is the Run to check again.</summary>
    public sealed record LogChanged(RunRecord Run) : SnapshotReplacement;

    public sealed record Removed : SnapshotReplacement;
}
