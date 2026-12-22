using Microsoft.Extensions.Logging;
using Runwind.Core.Runs;

namespace Runwind.Core.Library;

/// <summary>
/// "Open a Run from a link": reads the link, answers from the Library when it already has the
/// Run, otherwise fetches it from its origin, keeps it and puts it at the top. Every way it can
/// fail is an <see cref="OpenRunOutcome"/>; nothing is kept unless the Run opened.
/// </summary>
public sealed class OpenRunWorkflow(
    RunOriginRegistry origins,
    RunFactsReaderRegistry readers,
    RunLibrary library,
    TimeProvider timeProvider,
    ILogger<OpenRunWorkflow> logger)
{
    // Two links opened at once must not both pass the "already in the Library" check.
    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task<OpenRunOutcome> OpenAsync(string link, CancellationToken cancellationToken)
    {
        if (!RunLinks.TryParse(link, out var origin))
        {
            logger.LogInformation("Not a Run link");
            return new OpenRunOutcome.BadLink();
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            return await OpenCoreAsync(origin, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            // The edge of the open workflow: whatever went wrong ends as a message, not a crash.
            logger.LogError(ex, "Opening {Origin} failed", origin);
            return new OpenRunOutcome.NotOpened();
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<OpenRunOutcome> OpenCoreAsync(RunOrigin origin, CancellationToken cancellationToken)
    {
        if (library.Find(origin) is { } existing)
        {
            logger.LogInformation("{Origin} is already in the Library as {RunId}", origin, existing.Id);
            return new OpenRunOutcome.AlreadyInLibrary(existing);
        }

        var response = await origins.SourceFor(origin).FetchAsync(origin, cancellationToken);
        if (response is not RunOriginResponse.Fetched { Body: var body })
        {
            return Unanswered(origin, response);
        }

        var files = readers.RawFilesFrom(origin, body);
        var parsed = readers.Read(origin, files);
        if (parsed is not RunFactsResult.Parsed { Facts: var facts })
        {
            logger.LogError("The response for {Origin} could not be read: {Reason}", origin, ((RunFactsResult.Unreadable)parsed).Reason);
            return new OpenRunOutcome.UnreadableResponse();
        }

        var run = RunRecord.From(RunId.New(timeProvider), facts);
        try
        {
            await library.AddAsync(run, files, cancellationToken);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogError(ex, "Could not save {Origin} to the Library", origin);
            return new OpenRunOutcome.NotSaved();
        }

        logger.LogInformation("Opened {Origin} as {RunId}: {Dungeon} +{Level}", origin, run.Id, run.Summary.Dungeon, run.Summary.Level);
        return new OpenRunOutcome.Created(run);
    }

    private OpenRunOutcome Unanswered(RunOrigin origin, RunOriginResponse response)
    {
        switch (response)
        {
            case RunOriginResponse.NotFound:
                logger.LogInformation("{Origin} does not exist", origin);
                return new OpenRunOutcome.UnknownRun();
            case RunOriginResponse.RateLimited limited:
                logger.LogWarning("{Origin} is rate limited, retry after {RetryAfter}", origin, limited.RetryAfter);
                return new OpenRunOutcome.RateLimited(limited.RetryAfter);
            case RunOriginResponse.Unavailable unavailable:
                logger.LogWarning("{Origin} could not be fetched: {Reason}", origin, unavailable.Reason);
                return new OpenRunOutcome.NetworkError(unavailable.Reason);
            default:
                throw new InvalidOperationException($"Unhandled origin response {response.GetType().Name}");
        }
    }
}

/// <summary>What opening a Run from a link came to. A closed type.</summary>
public abstract record OpenRunOutcome
{
    private OpenRunOutcome() { }

    /// <summary>A new Run, now the top of the Library.</summary>
    public sealed record Created(RunRecord Run) : OpenRunOutcome;

    /// <summary>The link names a Run the Library already has: nothing was fetched or kept.</summary>
    public sealed record AlreadyInLibrary(RunRecord Run) : OpenRunOutcome;

    /// <summary>The text is not a Run link.</summary>
    public sealed record BadLink : OpenRunOutcome;

    /// <summary>The origin knows no such Run.</summary>
    public sealed record UnknownRun : OpenRunOutcome;

    /// <summary>The origin couldn't be reached.</summary>
    public sealed record NetworkError(string Reason) : OpenRunOutcome;

    /// <summary>The origin is limiting requests. <paramref name="RetryAfter"/> is how long it asked us to wait, when it said.</summary>
    public sealed record RateLimited(TimeSpan? RetryAfter) : OpenRunOutcome;

    /// <summary>The origin answered with something Runwind can't read.</summary>
    public sealed record UnreadableResponse : OpenRunOutcome;

    /// <summary>The Run is fine but couldn't be written to disk.</summary>
    public sealed record NotSaved : OpenRunOutcome;

    /// <summary>Something unexpected went wrong. The log has the detail.</summary>
    public sealed record NotOpened : OpenRunOutcome;
}
