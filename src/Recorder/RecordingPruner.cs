using Microsoft.Extensions.Logging;
using Runwind.Core.Library;
using Runwind.Core.Recording;
using Runwind.Core.Runs;
using Runwind.Core.Settings;

namespace Runwind.Recorder;

/// <summary>
/// Keeps the recordings within their limits: lists the Library's Runs against the files in the recordings folder, asks
/// <see cref="StoragePolicy"/> what goes, and deletes each such Run, whole, through the Library and the recordings folder. It is
/// silent: no notice, no trace in the Library.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Only files a Run of the Library names are counted or deleted. A video with no Run (a Recording in progress, one a crash left,
/// a file the user put there) and the sidecars are never listed.</item>
/// <item>One pass at a time; every pass ends by saying what the Temporary recordings and the disk come to now (<see cref="Storage"/>).</item>
/// <item>A Run that can't be deleted stays, is logged, and doesn't stop the others; one the user Saved meanwhile is not deleted.</item>
/// <item>Without the disk's free space the cap is still enforced; the floor is not judged, and there is no <see cref="Storage"/>.</item>
/// </list>
/// </remarks>
public sealed class RecordingPruner(RecorderSettingsSession settings, RunLibrary library, IRecordingsFolder recordings, ILogger<RecordingPruner> logger)
{
    private readonly SemaphoreSlim _one = new(1, 1);

    /// <summary>What the last pass found; null before it, or when the disk's free space can't be told.</summary>
    public RecorderStorage? Storage { get; private set; }

    /// <summary>Raised, on the thread of the pass, when <see cref="Storage"/> changed.</summary>
    public event EventHandler? Changed;

    /// <summary>Deletes what the limits say goes, and returns what is left.</summary>
    public async Task<RecorderStorage?> PruneAsync(CancellationToken cancellationToken)
    {
        await _one.WaitAsync(cancellationToken);
        try
        {
            var folder = settings.RecordingsFolder;
            var limits = settings.Storage;
            var free = await recordings.FreeSpaceAsync(folder, cancellationToken);
            // Without the free space the floor can't be judged, but the cap needs none: it applies alone.
            var judged = free is null ? limits with { FloorBytes = 0 } : limits;
            var listing = await ListAsync(folder, free ?? 0, cancellationToken);
            var plan = StoragePolicy.Plan(listing, judged);
            foreach (var id in plan.Delete)
            {
                await DeleteAsync(id, folder, cancellationToken);
            }

            // What is there now, whatever the deletions came to.
            var freeNow = plan.Delete.Count == 0 ? free : await recordings.FreeSpaceAsync(folder, cancellationToken);
            if (freeNow is not { } freeBytes)
            {
                return Publish(null);
            }

            var after = plan.Delete.Count == 0 ? listing : await ListAsync(folder, freeBytes, cancellationToken);
            var temporary = after.Runs.Where(run => run.Temporary).Sum(run => run.Bytes);
            return Publish(new RecorderStorage(temporary, limits, after.FreeBytes, FloorUnmet: StoragePolicy.IsFloorUnmet(after, limits)));
        }
        finally
        {
            _one.Release();
        }
    }

    private async Task<StorageListing> ListAsync(string folder, long freeBytes, CancellationToken cancellationToken)
    {
        var files = (await recordings.ListFileSizesAsync(folder, cancellationToken)).ToDictionary(file => file.Name, file => file.Bytes, StringComparer.Ordinal);
        var runs = new List<StoredRun>();
        foreach (var run in (await library.SnapshotAsync()).Where(run => run.HasRecording))
        {
            var bytes = run.RecordingFiles.Distinct(StringComparer.Ordinal).Sum(name => files.GetValueOrDefault(name));
            runs.Add(new StoredRun(run.Id, run.Summary.CompletedAt, bytes, run.IsTemporary));
        }

        return new StorageListing(runs, freeBytes);
    }

    private async Task DeleteAsync(RunId id, string folder, CancellationToken cancellationToken)
    {
        try
        {
            // The Library says whether the Run is still Temporary now: it may have been Saved since the plan was made.
            if (await library.RemoveTemporaryAsync(id, cancellationToken) is not { } removed)
            {
                logger.LogInformation("Run {RunId} was not deleted to make room: it stays", id);
                return;
            }

            // The Library's store deletes the video with its Run; this makes sure of it, and does nothing when it is already gone.
            foreach (var file in removed.RecordingFiles)
            {
                await recordings.DeleteFileAsync(folder, file, cancellationToken);
            }

            logger.LogInformation("Deleted Run {RunId} and its Recording to make room", id);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Run {RunId} could not be fully deleted to make room", id);
        }
    }

    private RecorderStorage? Publish(RecorderStorage? storage)
    {
        if (storage != Storage)
        {
            Storage = storage;
            Changed?.Invoke(this, EventArgs.Empty);
        }

        return storage;
    }
}
