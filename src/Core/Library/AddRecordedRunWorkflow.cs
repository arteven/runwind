using System.Collections.Immutable;
using Microsoft.Extensions.Logging;
using Runwind.Core.Footage;
using Runwind.Core.Logs;
using Runwind.Core.Runs;
using Runwind.Core.Time;

namespace Runwind.Core.Library;

/// <summary>
/// "Keep a recorded key as a Run": reads the facts from the slice of the combat log, builds the Run record with its own
/// id and keeps it, with the slice as its Log, in the Library. The Run is created once its Recording is finished, never before.
/// Every way it can fail is an <see cref="AddRecordedRunOutcome"/>; nothing is kept unless the Run was.
/// </summary>
public sealed class AddRecordedRunWorkflow(
    RunFactsReaderRegistry readers,
    RunLibrary library,
    ILogger<AddRecordedRunWorkflow> logger)
{
    public async Task<AddRecordedRunOutcome> AddAsync(RecordedRun recording, CancellationToken cancellationToken)
    {
        var id = recording.Id;
        var origin = new RunOrigin.Recorded(id);
        var log = new LogLocator.Local();
        LogFile[] logFiles = [new LogFile(LogRegistry.LocalSliceName, recording.Slice)];

        if (readers.Read(origin, [], logFiles) is not RunFactsResult.Parsed { Facts: var facts })
        {
            logger.LogError("The Log slice of {RunId} can't be read", id);
            return new AddRecordedRunOutcome.Unreadable();
        }

        var summary = RunSummary.From(facts) with { HasLog = true, Outcome = recording.Outcome ?? facts.Outcome };
        ImmutableArray<RunFootage> footage = recording.FootageFile is { } file
            ? [new RunFootage(new FootageLocator.Local(file), null, facts.PointOfView ?? string.Empty, recording.StartInVideo is { } start ? Sync.FromRecording(start) : null)]
            : [];
        var run = new RunRecord(id, origin, summary, footage, log) { Video = recording.Video, PlayedAs = facts.PointOfView };
        try
        {
            await library.AddAsync(run, [], logFiles, cancellationToken);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogError(ex, "Could not save recorded Run {RunId} to the Library", id);
            return new AddRecordedRunOutcome.NotSaved();
        }

        logger.LogInformation("Kept recorded Run {RunId}: {Dungeon} +{Level}, {Outcome}", id, summary.Dungeon, summary.Level, summary.Outcome);
        return new AddRecordedRunOutcome.Created(run);
    }
}

/// <summary>A finished Recording, as the Recorder hands it over.</summary>
/// <param name="Id">
/// The Run's own id, made when the Recording started: the recording's file is named by it, and so is the Run's folder. A recorded
/// Run's origin is that id, so it is never taken for a Raider.IO Run of the same key.
/// </param>
/// <param name="Slice">The slice of the combat log from the key's start line to its stop, with the file's version header first.</param>
/// <param name="FootageFile">The name of the recording's file in the recordings folder; null when there is no video.</param>
/// <param name="Video">What became of the video.</param>
/// <param name="Outcome">How the key ended as the stop rule saw it, when the Log doesn't say (Abandoned, Unknown); null to read it from the Log.</param>
/// <param name="StartInVideo">
/// The video time of the key's start stamp, from the recording's clock; negative when the Recording started after the key did.
/// It gives the Footage its Sync with no marking. Null when the clock is unknown: the Footage then has none.
/// </param>
public sealed record RecordedRun(RunId Id, byte[] Slice, string? FootageFile, VideoState Video, Outcome? Outcome = null, FootageTime? StartInVideo = null);

/// <summary>What keeping a recorded Run came to. A closed type.</summary>
public abstract record AddRecordedRunOutcome
{
    private AddRecordedRunOutcome() { }

    public sealed record Created(RunRecord Run) : AddRecordedRunOutcome;

    /// <summary>The slice holds no key the parser can read.</summary>
    public sealed record Unreadable : AddRecordedRunOutcome;

    /// <summary>The Library could not keep it.</summary>
    public sealed record NotSaved : AddRecordedRunOutcome;
}
