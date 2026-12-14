using Microsoft.Extensions.Logging;
using Runwind.Core.Logs;
using Runwind.Core.Replay;
using Runwind.Core.WarcraftLogs;

namespace Runwind.Core.Library;

/// <summary>
/// "Attach a Log to a Run from a link": finds the Log the link names, downloads it, checks it is
/// this Run and keeps it with the Run. Every way it can fail is an <see cref="AttachLogOutcome"/>
/// and leaves the Run exactly as it was: a Log is kept whole or not at all.
/// </summary>
/// <remarks>
/// A Run that has a Log is given a new one the same way, and the old copy goes only when the new one
/// is whole, is this Run's and has built: the Library keeps whichever copy is complete.
/// </remarks>
public sealed class AttachLogWorkflow(RunLibrary library, LogRegistry logs, LoadReplayWorkflow replays, ILogger<AttachLogWorkflow> logger)
{
    public async Task<AttachLogOutcome> AttachAsync(RunRecord run, string link, IProgress<LogProgress>? progress, CancellationToken cancellationToken)
    {
        try
        {
            return await AttachCoreAsync(run, link, progress, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            // The edge of the attach workflow: whatever went wrong ends as a message, not a crash.
            logger.LogError(ex, "Attaching a Log to {RunId} failed", run.Id);
            return new AttachLogOutcome.NotAttached();
        }
    }

    private async Task<AttachLogOutcome> AttachCoreAsync(RunRecord run, string link, IProgress<LogProgress>? progress, CancellationToken cancellationToken)
    {
        var search = new LogSearch.PastedLink(link);
        if (await logs.FinderFor(search).FindAsync(search, cancellationToken) is not LogFindResult.Found { Locator: var locator })
        {
            logger.LogInformation("Not a Log link");
            return new AttachLogOutcome.BadLink();
        }

        logger.LogInformation("Attaching {Log} to {RunId}", locator, run.Id);
        return await KeepAsync(run, locator, progress, cancellationToken);
    }

    /// <summary>
    /// Downloads <paramref name="locator"/> beside whatever Log the Run has and keeps it in its place once it is
    /// complete, matches the Run and builds. Every other end leaves the Run and its Log as they were.
    /// </summary>
    internal async Task<AttachLogOutcome> AttachLocatedAsync(RunRecord run, LogLocator locator, IProgress<LogProgress>? progress, CancellationToken cancellationToken)
    {
        try
        {
            return await KeepAsync(run, locator, progress, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Keeping a new copy of the Log of {RunId} failed", run.Id);
            return new AttachLogOutcome.NotAttached();
        }
    }

    private async Task<AttachLogOutcome> KeepAsync(RunRecord run, LogLocator locator, IProgress<LogProgress>? progress, CancellationToken cancellationToken)
    {
        var key = new LogRunKey(run.Summary.Dungeon, run.Summary.Level, run.Summary.ClearTime);
        var result = await logs.DownloadAsync(locator, key, progress, cancellationToken);
        switch (result)
        {
            case LogDownloadResult.Downloaded downloaded:
                // The copy is whole and matches. A copy that takes a Log's place also has to build, or it would
                // replace a working Log with one the Replay can't open. A first Log has no copy to protect:
                // opening the Replay builds it, and says so if it can't.
                if (run.Log is not null && await replays.BuildAsync(run, downloaded.Resolved, downloaded.Files, NearDeathThreshold.Default, CooldownThreshold.Default, catalog: null, cancellationToken) is not ReplayLoadOutcome.Loaded)
                {
                    logger.LogError("{Log} downloaded for {RunId} but did not build, so it is not kept", downloaded.Resolved, run.Id);
                    return new AttachLogOutcome.NotBuilt();
                }

                try
                {
                    var kept = await library.AttachLogAsync(run, downloaded.Resolved, downloaded.Files, cancellationToken);
                    logger.LogInformation("Attached {Log} to {RunId}: {FileCount} responses", downloaded.Resolved, run.Id, downloaded.Files.Count);
                    return new AttachLogOutcome.Attached(kept);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    logger.LogError(ex, "Could not save the Log of {RunId} to the Library", run.Id);
                    return new AttachLogOutcome.NotSaved();
                }

            case LogDownloadResult.Mismatched mismatched:
                return new AttachLogOutcome.Mismatched(mismatched.Differences);
            case LogDownloadResult.Private:
                logger.LogInformation("{Log} is private", locator);
                return new AttachLogOutcome.Private();
            case LogDownloadResult.NotFound:
                logger.LogInformation("{Log} does not exist", locator);
                return new AttachLogOutcome.NotFound();
            case LogDownloadResult.RateLimited limited:
                logger.LogWarning("Warcraft Logs is still limiting requests after waiting, resets in {ResetsIn}", limited.ResetsIn);
                return new AttachLogOutcome.RateLimited(limited.ResetsIn);
            case LogDownloadResult.CredentialsRejected:
                logger.LogWarning("Warcraft Logs rejected the API client");
                return new AttachLogOutcome.CredentialsRejected();
            case LogDownloadResult.Unavailable unavailable:
                logger.LogWarning("{Log} could not be fetched: {Reason}", locator, unavailable.Reason);
                return new AttachLogOutcome.Unavailable(unavailable.Reason);
            case LogDownloadResult.Unreadable unreadable:
                logger.LogError("{Log} could not be read: {Reason}", locator, unreadable.Reason);
                return new AttachLogOutcome.Unreadable();
            default:
                throw new InvalidOperationException($"Unhandled download result {result.GetType().Name}");
        }
    }
}

/// <summary>What attaching a Log to a Run came to. A closed type.</summary>
public abstract record AttachLogOutcome
{
    private AttachLogOutcome() { }

    /// <summary>The Log is kept. <paramref name="Run"/> is the Run as it is now.</summary>
    public sealed record Attached(RunRecord Run) : AttachLogOutcome;

    /// <summary>The text is not a link to a Log.</summary>
    public sealed record BadLink : AttachLogOutcome;

    /// <summary>Nothing in the Log is this Run. <paramref name="Differences"/> says what is wrong with the closest.</summary>
    public sealed record Mismatched(IReadOnlyList<LogDifference> Differences) : AttachLogOutcome;

    public sealed record Private : AttachLogOutcome;

    public sealed record NotFound : AttachLogOutcome;

    public sealed record RateLimited(TimeSpan? ResetsIn) : AttachLogOutcome;

    public sealed record CredentialsRejected : AttachLogOutcome;

    public sealed record Unavailable(string Reason) : AttachLogOutcome;

    /// <summary>The host answered with something Runwind can't read.</summary>
    public sealed record Unreadable : AttachLogOutcome;

    /// <summary>A Log that would replace the Run's downloaded and matched, but no timeline could be built with it.</summary>
    public sealed record NotBuilt : AttachLogOutcome;

    /// <summary>The Log is fine but couldn't be written to disk.</summary>
    public sealed record NotSaved : AttachLogOutcome;

    /// <summary>Something unexpected went wrong. The log has the detail.</summary>
    public sealed record NotAttached : AttachLogOutcome;
}
