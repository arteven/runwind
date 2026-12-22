using Microsoft.Extensions.Logging;
using Runwind.Core.Diagnostics;
using Runwind.Core.Library;
using Runwind.Core.Tools;

namespace Runwind.Core.Footage;

/// <summary>
/// "Play this Footage": resolves where the video streams from now and opens it in the player, paused.
/// Every way it can fail is a <see cref="FootageOpenOutcome"/>.
/// </summary>
public sealed class OpenFootageWorkflow(
    FootageResolverRegistry resolvers,
    ToolsSession tools,
    IFootagePlayer player,
    ILogger<OpenFootageWorkflow> logger)
{
    /// <summary>True when Runwind has a way to play <paramref name="footage"/>'s platform.</summary>
    public bool CanOpen(RunFootage footage) => resolvers.Handles(footage.Locator);

    /// <summary>
    /// "Play it again": the video of <paramref name="footage"/> stopped working, so it is resolved and opened anew,
    /// as a stream's signed address expires. Each attempt and how it went is logged.
    /// </summary>
    /// <param name="reason">What the player said of the video that stopped.</param>
    public async Task<FootageOpenOutcome> ReconnectAsync(RunFootage footage, string reason, CancellationToken cancellationToken)
    {
        logger.LogInformation("Reconnecting {Platform} Footage {VideoId}: {Reason}", footage.Platform, footage.Locator.Id, StreamAddresses.Redact(reason));
        FootageOpenOutcome outcome;
        try
        {
            outcome = await OpenAsync(footage, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            logger.LogInformation("Reconnecting {Platform} Footage {VideoId} was dropped", footage.Platform, footage.Locator.Id);
            throw;
        }

        var failure = outcome switch
        {
            FootageOpenOutcome.Ready => null,
            FootageOpenOutcome.ToolMissing missing => $"{missing.Problem.Tool.Name()} is missing or too old",
            FootageOpenOutcome.PlayerUnavailable unavailable => unavailable.Reason,
            FootageOpenOutcome.Unavailable unavailable => unavailable.Reason,
            _ => throw new InvalidOperationException($"Unhandled outcome {outcome.GetType().Name}"),
        };

        if (failure is null)
        {
            logger.LogInformation("Reconnected {Platform} Footage {VideoId}", footage.Platform, footage.Locator.Id);
        }
        else
        {
            logger.LogWarning("Reconnecting {Platform} Footage {VideoId} failed: {Reason}", footage.Platform, footage.Locator.Id, StreamAddresses.Redact(failure));
        }

        return outcome;
    }

    public async Task<FootageOpenOutcome> OpenAsync(RunFootage footage, CancellationToken cancellationToken)
    {
        try
        {
            // Without a player there is no use resolving. The resolver's own tools are the registry's to check.
            if (await tools.RequireAsync([Tool.Libmpv], cancellationToken) is { } problem)
            {
                logger.LogWarning("Can't play {Platform} Footage {VideoId}: {Tool} is missing or too old", footage.Platform, footage.Locator.Id, problem.Tool.Name());
                return new FootageOpenOutcome.ToolMissing(problem);
            }

            var resolution = await resolvers.ResolveAsync(footage.Locator, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            switch (resolution)
            {
                case FootageResolution.ToolMissing missing:
                    logger.LogWarning("Can't play {Platform} Footage {VideoId}: {Tool} is missing or too old", footage.Platform, footage.Locator.Id, missing.Problem.Tool.Name());
                    return new FootageOpenOutcome.ToolMissing(missing.Problem);

                case FootageResolution.Unavailable unavailable:
                    logger.LogWarning("Can't play {Platform} Footage {VideoId}: {Reason}", footage.Platform, footage.Locator.Id, unavailable.Reason);
                    return new FootageOpenOutcome.Unavailable(unavailable.Reason);

                case FootageResolution.Resolved resolved:
                    return await OpenSourceAsync(footage, new FootageSource.Remote(resolved.Stream, footage.Locator.Id, resolved.Audio), cancellationToken);

                case FootageResolution.LocalFile local:
                    return await OpenSourceAsync(footage, new FootageSource.LocalFile(local.Path), cancellationToken);

                default:
                    throw new InvalidOperationException($"Unhandled resolution {resolution.GetType().Name}");
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            // The edge of the workflow: whatever went wrong ends as an icon, not a crash.
            logger.LogError(ex, "Opening {Platform} Footage {VideoId} failed", footage.Platform, footage.Locator.Id);
            return new FootageOpenOutcome.Unavailable("something went wrong (details are in the log)");
        }
    }

    private async Task<FootageOpenOutcome> OpenSourceAsync(RunFootage footage, FootageSource source, CancellationToken cancellationToken)
    {
        var result = await player.OpenAsync(source, cancellationToken);
        switch (result)
        {
            case FootagePlayerResult.Done:
                logger.LogInformation("{Platform} Footage {VideoId} is ready", footage.Platform, footage.Locator.Id);
                return new FootageOpenOutcome.Ready();

            case FootagePlayerResult.PlayerUnavailable unavailable:
                logger.LogWarning("Can't play {Platform} Footage {VideoId}: {Reason}", footage.Platform, footage.Locator.Id, unavailable.Reason);
                return new FootageOpenOutcome.PlayerUnavailable(unavailable.Reason);

            case FootagePlayerResult.Failed failed:
                logger.LogWarning("Can't play {Platform} Footage {VideoId}: {Reason}", footage.Platform, footage.Locator.Id, failed.Reason);
                return new FootageOpenOutcome.Unavailable(failed.Reason);

            default:
                throw new InvalidOperationException($"Unhandled player result {result.GetType().Name}");
        }
    }
}

/// <summary>What opening Footage came to. A closed type.</summary>
public abstract record FootageOpenOutcome
{
    private FootageOpenOutcome() { }

    /// <summary>The video is open in the player, paused.</summary>
    public sealed record Ready : FootageOpenOutcome;

    public sealed record ToolMissing(ToolProblem Problem) : FootageOpenOutcome;

    /// <summary>The player cannot run on this machine, for example because libmpv is not installed.</summary>
    public sealed record PlayerUnavailable(string Reason) : FootageOpenOutcome;

    public sealed record Unavailable(string Reason) : FootageOpenOutcome;
}
