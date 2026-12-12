using Microsoft.Extensions.Logging;

namespace Runwind.Core.GameData;

/// <summary>
/// The game data the running app goes by: the cache's copies read at start, and "Update game data", the
/// workflow that downloads what is missing or old. A download replaces a copy only once it has passed its
/// check; every way it can fail leaves the copy there was and says why in the source's status. Each source
/// is on its own, and the catalog is built from whatever is available. Used from one thread, the UI's, and
/// its events are raised on it.
/// </summary>
public sealed class GameDataSession
{
    /// <summary>A copy last found current longer ago than this is checked again at start.</summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromDays(7);

    private readonly Entry[] _entries;
    private readonly IGameDataStore _store;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<GameDataSession> _logger;

    public GameDataSession(
        IEnumerable<IGameDataSource> sources,
        GameDataReaderRegistry readers,
        IGameDataStore store,
        TimeProvider timeProvider,
        ILogger<GameDataSession> logger)
    {
        _entries = [.. sources.Select(source => new Entry(source, readers.ReaderFor(source.Id)))];
        _store = store;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    /// <summary>Raised when a source's status changes, and when an update begins or ends.</summary>
    public event EventHandler? Changed;

    /// <summary>Raised when <see cref="Catalog"/> is a new one: an open Run needs building again.</summary>
    public event EventHandler? CatalogChanged;

    /// <summary>One for each source, in the order they update.</summary>
    public IReadOnlyList<GameDataStatus> Statuses => [.. _entries.Select(entry => entry.Status)];

    /// <summary>What there is of the game data, or null when there is none.</summary>
    public GameDataCatalog? Catalog { get; private set; }

    public bool IsUpdating { get; private set; }

    /// <summary>The running update, or the last one.</summary>
    public Task UpdateTask { get; private set; } = Task.CompletedTask;

    /// <summary>Reads the copies the cache has. One that can't be read is none.</summary>
    public async Task LoadAsync(CancellationToken cancellationToken)
    {
        var loaded = false;
        foreach (var entry in _entries)
        {
            try
            {
                if (await _store.LoadAsync(entry.Source.Id, cancellationToken) is { } copy)
                {
                    if (copy.Info.Format == entry.Reader.Format)
                    {
                        entry.Part = await Task.Run(() => entry.Reader.Load(copy.Content), cancellationToken);
                        entry.Status = entry.Status with { Copy = copy.Info };
                        loaded = true;
                        _logger.LogInformation("Loaded {Source} game data {Version}", entry.Source.Id, copy.Info.Version);
                    }
                    else
                    {
                        _logger.LogInformation("The cached {Source} game data {Version} has an older shape and is left out", entry.Source.Id, copy.Info.Version);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "The cached {Source} game data can't be read", entry.Source.Id);
            }

            entry.Status = entry.Status with { Activity = GameDataActivity.Idle };
        }

        if (loaded)
        {
            NewCatalog();
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Updates the sources with no copy, or one not checked for <see cref="MaxAge"/>: what start-up does.</summary>
    public Task UpdateIfDueAsync(CancellationToken cancellationToken) => Start(
        entry => entry.Status.Copy is not { } copy || _timeProvider.GetUtcNow() - copy.CheckedAt > MaxAge,
        cancellationToken);

    /// <summary>"Update game data": checks every source. While an update runs, this is that one.</summary>
    public Task UpdateAsync(CancellationToken cancellationToken) => Start(_ => true, cancellationToken);

    private Task Start(Func<Entry, bool> due, CancellationToken cancellationToken)
    {
        if (IsUpdating)
        {
            return UpdateTask;
        }

        var entries = _entries.Where(due).ToList();
        if (entries.Count == 0)
        {
            return Task.CompletedTask;
        }

        IsUpdating = true;
        foreach (var entry in entries)
        {
            entry.Status = entry.Status with { Activity = GameDataActivity.Queued, Progress = 0 };
        }

        Changed?.Invoke(this, EventArgs.Empty);
        return UpdateTask = UpdateAsync(entries, cancellationToken);
    }

    private async Task UpdateAsync(List<Entry> entries, CancellationToken cancellationToken)
    {
        try
        {
            foreach (var entry in entries)
            {
                await UpdateAsync(entry, cancellationToken);
            }
        }
        finally
        {
            IsUpdating = false;
            foreach (var entry in entries)
            {
                entry.Status = entry.Status with { Activity = GameDataActivity.Idle };
            }

            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    // The edge of the workflow for one source: whatever goes wrong ends in its status.
    private async Task UpdateAsync(Entry entry, CancellationToken cancellationToken)
    {
        var source = entry.Source.Id;
        var started = _timeProvider.GetTimestamp();
        Set(entry, entry.Status with { Activity = GameDataActivity.Checking, Problem = null });
        try
        {
            var release = await entry.Source.FetchReleaseAsync(cancellationToken);
            if (release is GameDataRelease.Unavailable unreachable)
            {
                Failed(entry, GameDataProblemKind.Unreachable, unreachable.Reason);
                return;
            }

            if (entry.Reader.VersionOf(((GameDataRelease.Fetched)release).Response) is not { } version)
            {
                Failed(entry, GameDataProblemKind.FailedCheck, "it names no version");
                return;
            }

            if (entry.Status.Copy is { } have && have.Version == version)
            {
                await MarkCheckedAsync(entry, have with { CheckedAt = _timeProvider.GetUtcNow() }, cancellationToken);
                return;
            }

            await DownloadAsync(entry, version, cancellationToken);
            if (entry.Status.Problem is null)
            {
                _logger.LogInformation(
                    "Updated {Source} game data to {Version} in {ElapsedMs} ms",
                    source,
                    version,
                    (long)_timeProvider.GetElapsedTime(started).TotalMilliseconds);
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Updating {Source} game data failed", source);
            Set(entry, entry.Status with { Activity = GameDataActivity.Idle, Problem = new GameDataProblem(GameDataProblemKind.Broke, string.Empty) });
        }
    }

    private async Task MarkCheckedAsync(Entry entry, GameDataCopyInfo checkedCopy, CancellationToken cancellationToken)
    {
        try
        {
            await _store.MarkCheckedAsync(entry.Source.Id, checkedCopy, cancellationToken);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The copy is current all the same; it is only asked about again at the next start.
            _logger.LogWarning(ex, "Noting the check of {Source} game data failed", entry.Source.Id);
        }

        _logger.LogInformation("{Source} game data {Version} is current: cache {Cache}", entry.Source.Id, checkedCopy.Version, "hit");
        Set(entry, entry.Status with { Activity = GameDataActivity.Idle, Copy = checkedCopy });
    }

    private async Task DownloadAsync(Entry entry, string version, CancellationToken cancellationToken)
    {
        Set(entry, entry.Status with { Activity = GameDataActivity.Downloading, Progress = 0 });
        var download = await entry.Source.DownloadAsync(version, entry.Reader.Files, ProgressOf(entry), cancellationToken);
        if (download is GameDataDownload.Unavailable unreachable)
        {
            Failed(entry, GameDataProblemKind.Unreachable, unreachable.Reason);
            return;
        }

        using var files = ((GameDataDownload.Downloaded)download).Files;
        Set(entry, entry.Status with { Activity = GameDataActivity.Checking });

        // Megabytes of tables: off the caller's thread, which is the UI's.
        var (read, part) = await Task.Run(
            () =>
            {
                var result = entry.Reader.Read(files);
                return (result, result is GameDataRead.Copy copy ? entry.Reader.Load(copy.Content) : null);
            },
            cancellationToken);
        if (read is GameDataRead.Rejected rejected)
        {
            Failed(entry, GameDataProblemKind.FailedCheck, rejected.Reason);
            return;
        }

        var now = _timeProvider.GetUtcNow();
        var info = new GameDataCopyInfo(version, entry.Reader.Format, now, now);
        try
        {
            await _store.SaveAsync(entry.Source.Id, new GameDataCopy(info, ((GameDataRead.Copy)read).Content), cancellationToken);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "Saving {Source} game data {Version} failed", entry.Source.Id, version);
            Set(entry, entry.Status with { Activity = GameDataActivity.Idle, Problem = new GameDataProblem(GameDataProblemKind.NotSaved, string.Empty) });
            return;
        }

        entry.Part = part;
        NewCatalog();
        Set(entry, entry.Status with { Activity = GameDataActivity.Idle, Copy = info });
        CatalogChanged?.Invoke(this, EventArgs.Empty);
    }

    private void Failed(Entry entry, GameDataProblemKind kind, string reason)
    {
        if (kind == GameDataProblemKind.FailedCheck)
        {
            _logger.LogWarning("The new {Source} game data failed its sanity check: {Reason}", entry.Source.Id, reason);
        }
        else
        {
            _logger.LogWarning("{Source} game data was not updated, the source can't be reached: {Reason}", entry.Source.Id, reason);
        }

        Set(entry, entry.Status with { Activity = GameDataActivity.Idle, Problem = new GameDataProblem(kind, reason) });
    }

    // A download may tell from any thread how far it is; the status changes on the caller's, a percent at a time.
    private IProgress<double> ProgressOf(Entry entry)
    {
        var context = SynchronizationContext.Current;
        void Take(double fraction)
        {
            var percent = Math.Floor(Math.Clamp(fraction, 0, 1) * 100) / 100;
            if (entry.Status.Activity == GameDataActivity.Downloading && percent > entry.Status.Progress)
            {
                Set(entry, entry.Status with { Progress = percent });
            }
        }

        return new Told(fraction =>
        {
            if (context is null)
            {
                Take(fraction);
            }
            else
            {
                context.Post(_ => Take(fraction), null);
            }
        });
    }

    private void Set(Entry entry, GameDataStatus status)
    {
        entry.Status = status;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void NewCatalog() => Catalog = new GameDataCatalog(_entries.Select(entry => entry.Part).OfType<GameDataPart>());

    private sealed class Entry(IGameDataSource source, IGameDataReader reader)
    {
        public IGameDataSource Source { get; } = source;

        public IGameDataReader Reader { get; } = reader;

        public GameDataPart? Part { get; set; }

        // Checking until the cache has been read.
        public GameDataStatus Status { get; set; } = new(source.Id, Copy: null, GameDataActivity.Checking, Progress: 0, Problem: null);
    }

    private sealed class Told(Action<double> tell) : IProgress<double>
    {
        public void Report(double value) => tell(value);
    }
}
