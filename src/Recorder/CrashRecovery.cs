using System.Text;
using Microsoft.Extensions.Logging;
using Runwind.Core.Library;
using Runwind.Core.Recording;
using Runwind.Core.Runs;
using Runwind.Core.Time;

namespace Runwind.Recorder;

/// <summary>
/// Finds the Recordings that Runwind didn't finish (it crashed or was killed) and keeps each as a Run with an Unknown Outcome,
/// "recovered after a crash". A Recording like that is a sidecar in the recordings folder with no Run to match it; it runs at launch,
/// once the Library has been scanned and before anything follows the log, so no Recording of this launch is ever taken for one.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>A capture child left running (found by the sidecar's process id) is stopped first, so its video is no longer being written.</item>
/// <item>The Log slice runs from the sidecar's file and offset to the end of what was written: where the key ended isn't known.</item>
/// <item>The video is taken as it is and named by the Run's id. It is "Recorded" with its Sync from the clocks: how much of the key it covers isn't known either.</item>
/// <item>The sidecar goes once the Run exists. One that can't be made into a Run stays, to be tried again at the next launch, and the pruner never lists its video.</item>
/// <item>A sidecar whose Run is already there (the crash fell between the two) is only removed.</item>
/// </list>
/// </remarks>
public sealed class CrashRecovery(
    IRecordingsFolder recordings,
    ILogTail tail,
    IFootageTrimmer trimmer,
    ILeftoverCaptureStopper leftovers,
    AddRecordedRunWorkflow addRun,
    RunLibrary library,
    ILogger<CrashRecovery> logger)
{
    private const string FirstFrameSuffix = ".ts";

    /// <summary>Makes a Run of every unfinished Recording in <paramref name="folder"/>, oldest first.</summary>
    public async Task RecoverAsync(string folder, CancellationToken cancellationToken)
    {
        IReadOnlyList<string> names;
        try
        {
            names = await recordings.ListFilesAsync(folder, cancellationToken);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "The recordings folder {Folder} could not be listed, so no Recording is recovered", folder);
            return;
        }

        var sidecars = names.Where(name => name.EndsWith(RecordingSidecar.Suffix, StringComparison.Ordinal)).ToList();
        logger.LogInformation("Crash recovery: {Count} unfinished Recording(s) in {Folder}", sidecars.Count, folder);
        foreach (var name in sidecars)
        {
            try
            {
                await RecoverOneAsync(folder, name, names, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // The edge of the workflow: one Recording that can't be recovered must not stop the others, or the app.
                logger.LogError(ex, "The Recording of {Sidecar} could not be recovered", name);
            }
        }
    }

    private async Task RecoverOneAsync(string folder, string sidecarName, IReadOnlyList<string> names, CancellationToken cancellationToken)
    {
        var bytes = await recordings.ReadFileAsync(folder, sidecarName, cancellationToken);
        if (bytes is null || RecordingSidecar.Decode(bytes, logger) is not { } sidecar || !RunId.TryParse(sidecar.RunId, out var id))
        {
            logger.LogWarning("{Sidecar} can't be read, so its Recording is left as it is", sidecarName);
            return;
        }

        if (library.Runs.Any(run => run.Id == id))
        {
            logger.LogInformation("Recording {RunId} already is a Run: its sidecar is removed", id);
            await recordings.DeleteFileAsync(folder, sidecarName, cancellationToken);
            return;
        }

        if (sidecar.CapturePid is { } processId)
        {
            var stop = await leftovers.StopAsync(processId, cancellationToken);
            logger.LogInformation("Leftover capture process {ProcessId} of Recording {RunId}: {Result}", processId, id, stop.GetType().Name);
            if (stop is LeftoverStop.Failed)
            {
                logger.LogWarning("The capture of Recording {RunId} is still running, so it stays unrecovered", id);
                return;
            }
        }

        // The slice comes before the video is touched, so a Recording that can't be recovered now is found whole at the next launch.
        var slice = await tail.ReadSliceAsync(new LogPosition(sidecar.LogFile, sidecar.StartOffset), LogPosition.EndOfFile, cancellationToken);
        if (slice is null)
        {
            logger.LogWarning("The Log slice of Recording {RunId} can't be read from {LogFile}, so it stays unrecovered", id, sidecar.LogFile);
            return;
        }

        var video = await KeepVideoAsync(folder, id, sidecar, names, cancellationToken);

        var recorded = new RecordedRun(
            id,
            slice,
            video.File,
            video.File is null ? new VideoState.NoVideo("The video was not found") : new VideoState.Recorded(),
            new Outcome.Unknown(UnknownReason.RecoveredAfterCrash),
            video.StartInVideo(sidecar.StartedAt));
        var result = await addRun.AddAsync(recorded, cancellationToken);
        logger.LogInformation("Recording {RunId} was recovered as {Result}", id, result.GetType().Name);
        if (result is AddRecordedRunOutcome.Created)
        {
            await recordings.DeleteFileAsync(folder, sidecarName, cancellationToken);
            if (video.FirstFrameFile is { } clockFile)
            {
                await recordings.DeleteFileAsync(folder, clockFile, cancellationToken);
            }
        }
    }

    // The video as the engine left it: given the Run's name, and its first frame's time from the sidecar or the engine's own file.
    private async Task<RecoveredVideo> KeepVideoAsync(string folder, RunId id, RecordingSidecar sidecar, IReadOnlyList<string> names, CancellationToken cancellationToken)
    {
        var wanted = id.Value + ".mp4";
        var written = new[] { sidecar.VideoFile, wanted }.FirstOrDefault(name => name is not null && names.Contains(name));
        if (written is null)
        {
            logger.LogWarning("Recording {RunId} has no video file in {Folder}", id, folder);
            return new RecoveredVideo(null, FirstFrameFromMark(sidecar.VideoClockMark), null);
        }

        var firstFrame = FirstFrameFromMark(sidecar.VideoClockMark);
        var clockFile = new[] { written + FirstFrameSuffix, Path.ChangeExtension(written, FirstFrameSuffix) }.FirstOrDefault(names.Contains);
        if (firstFrame is null && clockFile is not null && await recordings.ReadFileAsync(folder, clockFile, cancellationToken) is { } clock)
        {
            firstFrame = FirstFrameClock.Parse(Encoding.UTF8.GetString(clock));
        }

        var file = written;
        if (written != wanted)
        {
            await recordings.MoveFileAsync(folder, written, wanted, cancellationToken);
            file = wanted;
            if (clockFile is not null)
            {
                // The clock file follows its video, so a retry (the Run not saved) finds it where it looks.
                await recordings.MoveFileAsync(folder, clockFile, wanted + FirstFrameSuffix, cancellationToken);
                clockFile = wanted + FirstFrameSuffix;
            }
        }

        // Only for the log: a length that can't be told (no ffmpeg) doesn't make the video any less the Run's.
        var length = await trimmer.DurationOfAsync(Path.Combine(folder, file), cancellationToken);
        logger.LogInformation("Recording {RunId}: video {File} of {Length}, first frame at {FirstFrame}", id, file, length?.Milliseconds, firstFrame);
        return new RecoveredVideo(file, firstFrame, clockFile);
    }

    private static DateTimeOffset? FirstFrameFromMark(long? microseconds) =>
        microseconds is { } mark ? DateTimeOffset.UnixEpoch.AddTicks(mark * (TimeSpan.TicksPerMillisecond / 1000)) : null;

    private sealed record RecoveredVideo(string? File, DateTimeOffset? FirstFrame, string? FirstFrameFile)
    {
        /// <summary>The video time of the key's start stamp; negative when the video began after the key did; null when the video's clock is unknown.</summary>
        public FootageTime? StartInVideo(DateTimeOffset startedAt) =>
            File is not null && FirstFrame is { } first ? FootageTime.FromSeconds((startedAt - first).TotalSeconds) : null;
    }
}
