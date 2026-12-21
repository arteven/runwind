using Microsoft.Extensions.Logging;
using Runwind.Core.Library;
using Runwind.Core.Recording;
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
/// <item>A Run that can't be deleted stays, is logged, and doesn't stop the others.</item>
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
            var listing = await ListAsync(folder, cancellationToken);
            if (listing is null)
            {
                return Publish(null);
            }

            var plan = StoragePolicy.Plan(listing, limits);
            foreach (var id in plan.Delete)
            {
                await DeleteAsync(id, folder, cancellationToken);
            }

            // What is there now, whatever the deletions came to.
            var after = plan.Delete.Count == 0 ? listing : await ListAsync(folder, cancellationToken);
            if (after is null)
            {
                return Publish(null);
            }

            var temporary = after.Runs.Where(run => run.Temporary).Sum(run => run.Bytes);
            return Publish(new RecorderStorage(temporary, limits, after.FreeBytes, FloorUnmet: after.FreeBytes < limits.FloorBytes));
        }
        finally
        {
            _one.Release();
        }
    }

    private async Task<StorageListing?> ListAsync(string folder, CancellationToken cancellationToken)
    {
        var free = await recordings.FreeSpaceAsync(folder, cancellationToken);
        if (free is not { } freeBytes)
        {
            return null;
        }

        var files = (await recordings.ListFileSizesAsync(folder, cancellationToken)).ToDictionary(file => file.Name, file => file.Bytes, StringComparer.Ordinal);
        var runs = new List<StoredRun>();
        foreach (var run in library.Runs.ToArray().Where(run => run.HasRecording))
        {
            var bytes = run.RecordingFiles.Distinct(StringComparer.Ordinal).Sum(name => files.GetValueOrDefault(name));
            runs.Add(new StoredRun(run.Id, run.Summary.CompletedAt, bytes, run.IsTemporary));
        }

        return new StorageListing(runs, freeBytes);
    }

    private async Task DeleteAsync(Runwind.Core.Runs.RunId id, string folder, CancellationToken cancellationToken)
    {
        var files = library.Runs.ToArray().FirstOrDefault(run => run.Id == id)?.RecordingFiles.ToArray() ?? [];
        try
        {
            if (!await library.RemoveAsync(id, cancellationToken))
            {
                logger.LogWarning("Run {RunId} could not be deleted to make room: it stays", id);
                return;
            }

            // The Library's store deletes the video with its Run; this makes sure of it, and does nothing when it is already gone.
            foreach (var file in files)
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
