using Microsoft.Extensions.Logging;
using Runwind.Core.Logs;
using Runwind.Core.WarcraftLogs;

namespace Runwind.Core.Library;

/// <summary>
/// "Attach a Log to a Run from a link": finds the Log the link names, downloads it, checks it is
/// this Run and keeps it with the Run. Every way it can fail is an <see cref="AttachLogOutcome"/>
/// and leaves the Run exactly as it was: a Log is kept whole or not at all.
/// </summary>
public sealed class AttachLogWorkflow(RunLibrary library, LogRegistry logs, ILogger<AttachLogWorkflow> logger)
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
        var key = new LogRunKey(run.Summary.Dungeon, run.Summary.Level, run.Summary.ClearTime);
        var result = await logs.DownloadAsync(locator, key, progress, cancellationToken);
        switch (result)
        {
            case LogDownloadResult.Downloaded downloaded:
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

    /// <summary>The Log is fine but couldn't be written to disk.</summary>
    public sealed record NotSaved : AttachLogOutcome;

    /// <summary>Something unexpected went wrong. The log has the detail.</summary>
    public sealed record NotAttached : AttachLogOutcome;
}
