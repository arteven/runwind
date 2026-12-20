using Microsoft.Extensions.Logging;
using Runwind.Core.Logs;
using Runwind.Core.Replay;
using Runwind.Core.Runs;
using Runwind.Core.WarcraftLogs;

namespace Runwind.Core.Library;

/// <summary>
/// "Refresh from Raider.IO": asks the Run's origin for it again, to pick up Footage linked since the Run was first
/// opened. The new snapshot replaces the old only once it has arrived, still matches the Run's Log and builds with it;
/// whatever else happens, the Run keeps the one it has. Every way it can end is a <see cref="RefreshRunOutcome"/>.
/// </summary>
/// <remarks>
/// When the origin is limiting requests, the workflow waits as long as it was told and asks again, a few times.
/// The Log may be replaced or attached while a refresh runs: what is kept has been checked against the Log the Run
/// has when it is kept.
/// </remarks>
public sealed class RefreshRunWorkflow(
    RunOriginRegistry origins,
    RunFactsReaderRegistry readers,
    RunLibrary library,
    ILibraryStore store,
    LoadReplayWorkflow replays,
    TimeProvider timeProvider,
    ILogger<RefreshRunWorkflow> logger)
{
    // Refused this many times in a row, the refresh stops waiting and says so.
    private const int MaxWaits = 3;

    // How long to wait when the answer doesn't say.
    private static readonly TimeSpan UnknownWait = TimeSpan.FromMinutes(1);

    // A wait of nothing must not become a loop of instant retries.
    private static readonly TimeSpan MinimumWait = TimeSpan.FromSeconds(1);

    /// <summary>True when the Run's origin can be asked for it again: a recorded Run has no origin to ask.</summary>
    public bool CanRefresh(RunRecord run) => origins.CanFetch(run.Origin);

    /// <param name="run">The Run to refresh.</param>
    /// <param name="waiting">Told when the next request will be made while the origin is limiting them, and null when it is being made.</param>
    public async Task<RefreshRunOutcome> RefreshAsync(RunRecord run, IProgress<DateTimeOffset?>? waiting, CancellationToken cancellationToken)
    {
        logger.LogInformation("Refreshing {RunId} from {Origin}", run.Id, run.Origin);
        RefreshRunOutcome outcome;
        try
        {
            outcome = await RefreshCoreAsync(run, waiting, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            // The edge of the refresh workflow: whatever went wrong ends as a message, not a crash.
            logger.LogError(ex, "Refreshing {RunId} failed", run.Id);
            outcome = new RefreshRunOutcome.NotRefreshed();
        }

        logger.LogInformation("Refreshing {RunId} ended as {Outcome}", run.Id, outcome.GetType().Name);
        return outcome;
    }

    private async Task<RefreshRunOutcome> RefreshCoreAsync(RunRecord run, IProgress<DateTimeOffset?>? waiting, CancellationToken cancellationToken)
    {
        var response = await FetchAsync(run.Origin, waiting, cancellationToken);
        switch (response)
        {
            case RunOriginResponse.Fetched:
                break;
            case RunOriginResponse.NotFound:
                logger.LogWarning("{Origin} is gone", run.Origin);
                return new RefreshRunOutcome.UnknownRun();
            case RunOriginResponse.RateLimited limited:
                logger.LogWarning("{Origin} is still limiting requests after waiting, retry after {RetryAfter}", run.Origin, limited.RetryAfter);
                return new RefreshRunOutcome.RateLimited(limited.RetryAfter);
            case RunOriginResponse.Unavailable unavailable:
                logger.LogWarning("{Origin} could not be fetched: {Reason}", run.Origin, unavailable.Reason);
                return new RefreshRunOutcome.NetworkError(unavailable.Reason);
            default:
                throw new InvalidOperationException($"Unhandled origin response {response.GetType().Name}");
        }

        var rawFiles = readers.RawFilesFrom(run.Origin, ((RunOriginResponse.Fetched)response).Body);
        var parsed = readers.Read(run.Origin, rawFiles);
        if (parsed is not RunFactsResult.Parsed { Facts: var facts })
        {
            logger.LogError("The response for {Origin} could not be read: {Reason}", run.Origin, ((RunFactsResult.Unreadable)parsed).Reason);
            return new RefreshRunOutcome.UnreadableResponse();
        }

        // The Run as the Library has it now: its Log may have changed since the request was made.
        var current = library.Find(run.Origin) ?? run;
        while (true)
        {
            if (current.Log is { } log && await CheckLogAsync(current, log, facts, rawFiles, cancellationToken) is { } refused)
            {
                return refused;
            }

            SnapshotReplacement replacement;
            try
            {
                replacement = await library.ReplaceSnapshotAsync(current.Id, facts, rawFiles, current.Log, cancellationToken);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                logger.LogError(ex, "Could not save the new snapshot of {RunId} to the Library", current.Id);
                return new RefreshRunOutcome.NotSaved();
            }

            switch (replacement)
            {
                case SnapshotReplacement.Replaced replaced:
                    logger.LogInformation("Refreshed {RunId}: {AddedCount} new Footage", current.Id, replaced.Added.Count);
                    return new RefreshRunOutcome.Refreshed(replaced.Run, replaced.Added);
                case SnapshotReplacement.LogChanged changed:
                    current = changed.Run;
                    break;
                case SnapshotReplacement.Removed:
                    return new RefreshRunOutcome.NotRefreshed();
                default:
                    throw new InvalidOperationException($"Unhandled replacement {replacement.GetType().Name}");
            }
        }
    }

    // Why the new facts can't go with the Run's Log, or null when they can: it is still this Run's, and the model builds.
    private async Task<RefreshRunOutcome?> CheckLogAsync(RunRecord run, LogLocator log, RunFacts facts, IReadOnlyList<RawFile> rawFiles, CancellationToken cancellationToken)
    {
        IReadOnlyList<LogFile> files;
        try
        {
            files = await store.ReadLogAsync(run, cancellationToken);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogError(ex, "The Log of {RunId} can't be read from the Library", run.Id);
            return new RefreshRunOutcome.NotBuilt();
        }

        var differences = LogRegistry.Differences(log, files, new LogRunKey(facts.Dungeon, facts.Level, facts.ClearTime));
        if (differences is null)
        {
            logger.LogError("The Log of {RunId} no longer says which fight it is", run.Id);
            return new RefreshRunOutcome.NotBuilt();
        }

        if (differences.Count > 0)
        {
            logger.LogWarning("The refreshed {RunId} no longer matches its Log: {Differences}", run.Id, string.Join(", ", differences));
            return new RefreshRunOutcome.Mismatched(differences);
        }

        var built = await replays.BuildAsync(run, log, rawFiles, files, NearDeathThreshold.Default, CooldownThreshold.Default, catalog: null, cancellationToken);
        return built is ReplayLoadOutcome.Loaded ? null : new RefreshRunOutcome.NotBuilt();
    }

    // The origin's answer, after waiting out its limit when it has one.
    private async Task<RunOriginResponse> FetchAsync(RunOrigin origin, IProgress<DateTimeOffset?>? waiting, CancellationToken cancellationToken)
    {
        var source = origins.SourceFor(origin);
        for (var waits = 0; ; waits++)
        {
            var response = await source.FetchAsync(origin, cancellationToken);
            if (response is not RunOriginResponse.RateLimited limited || waits >= MaxWaits)
            {
                return response;
            }

            var wait = limited.RetryAfter ?? UnknownWait;
            if (wait < MinimumWait)
            {
                wait = MinimumWait;
            }

            var resumesAt = timeProvider.GetUtcNow() + wait;
            logger.LogWarning("{Origin} is rate limited, waiting {Wait} and asking again at {ResumesAt}", origin, wait, resumesAt);
            waiting?.Report(resumesAt);
            await Task.Delay(wait, timeProvider, cancellationToken);
            waiting?.Report(null);
        }
    }
}

/// <summary>What refreshing a Run from its origin came to. A closed type; nothing is kept unless it is <see cref="Refreshed"/>.</summary>
public abstract record RefreshRunOutcome
{
    private RefreshRunOutcome() { }

    /// <summary>The new snapshot is kept. <paramref name="Run"/> is the Run as it is now, <paramref name="Added"/> its new Footage.</summary>
    public sealed record Refreshed(RunRecord Run, IReadOnlyList<RunFootage> Added) : RefreshRunOutcome;

    /// <summary>The origin no longer knows the Run.</summary>
    public sealed record UnknownRun : RefreshRunOutcome;

    /// <summary>The origin couldn't be reached.</summary>
    public sealed record NetworkError(string Reason) : RefreshRunOutcome;

    /// <summary>The origin kept limiting requests after the refresh had waited for it several times.</summary>
    public sealed record RateLimited(TimeSpan? RetryAfter) : RefreshRunOutcome;

    /// <summary>The origin answered with something Runwind can't read.</summary>
    public sealed record UnreadableResponse : RefreshRunOutcome;

    /// <summary>The Run as the origin describes it now is not what the Run's Log is of.</summary>
    public sealed record Mismatched(IReadOnlyList<LogDifference> Differences) : RefreshRunOutcome;

    /// <summary>No timeline builds from the Run's Log with the new snapshot.</summary>
    public sealed record NotBuilt : RefreshRunOutcome;

    /// <summary>The new snapshot is fine but couldn't be written to disk.</summary>
    public sealed record NotSaved : RefreshRunOutcome;

    /// <summary>Something unexpected went wrong. The log has the detail.</summary>
    public sealed record NotRefreshed : RefreshRunOutcome;
}
