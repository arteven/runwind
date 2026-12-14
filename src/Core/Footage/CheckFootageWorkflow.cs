using Microsoft.Extensions.Logging;
using Runwind.Core.Library;
using Runwind.Core.Runs;
using Runwind.Core.Tools;

namespace Runwind.Core.Footage;

/// <summary>
/// "Check Footage availability": asks whether one of a Run's Footage can still be played, and keeps the
/// answer and its time with the Run. Only an answer about the video is kept: a missing tool or a
/// network that is down says nothing about it, and leaves what was known.
/// </summary>
public sealed class CheckFootageWorkflow(
    FootageResolverRegistry resolvers,
    ToolsSession tools,
    RunLibrary library,
    TimeProvider timeProvider,
    ILogger<CheckFootageWorkflow> logger)
{
    /// <summary>True when Runwind has a way to check <paramref name="footage"/>'s platform.</summary>
    public bool CanCheck(RunFootage footage) => resolvers.Handles(footage.Locator);

    /// <summary>The tools playing <paramref name="footage"/> takes, for saying which one stands in the way.</summary>
    public IReadOnlyList<Tool> ToolsToPlay(RunFootage footage) => resolvers.ToolsToPlay(footage.Locator);

    public async Task<FootageAvailability> CheckAsync(RunId run, RunFootage footage, CancellationToken cancellationToken)
    {
        try
        {
            // A check needs no player, but opening a Run is when one installed since should be noticed.
            await tools.RequireAsync([Tool.Libmpv], cancellationToken);
            var availability = await resolvers.CheckAsync(footage.Locator, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            switch (availability)
            {
                case FootageAvailability.Available:
                    logger.LogInformation("{Platform} Footage {VideoId} is available", footage.Platform, footage.VideoId);
                    await KeepAsync(run, footage, problem: null, cancellationToken);
                    break;

                case FootageAvailability.Gone gone:
                    logger.LogWarning("{Platform} Footage {VideoId} is unavailable: {Reason}", footage.Platform, footage.VideoId, gone.Reason);
                    await KeepAsync(run, footage, gone.Reason, cancellationToken);
                    break;

                case FootageAvailability.ToolMissing missing:
                    logger.LogWarning("Can't check {Platform} Footage {VideoId}: {Tool} is missing or too old", footage.Platform, footage.VideoId, missing.Problem.Tool.Name());
                    break;

                case FootageAvailability.Unknown unknown:
                    logger.LogWarning("Can't check {Platform} Footage {VideoId}: {Reason}", footage.Platform, footage.VideoId, unknown.Reason);
                    break;

                default:
                    throw new InvalidOperationException($"Unhandled availability {availability.GetType().Name}");
            }

            return availability;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            // The edge of the workflow: whatever went wrong ends as an icon, not a crash.
            logger.LogWarning(ex, "Checking {Platform} Footage {VideoId} failed", footage.Platform, footage.VideoId);
            return new FootageAvailability.Unknown("something went wrong (details are in the log)");
        }
    }

    private Task KeepAsync(RunId run, RunFootage footage, string? problem, CancellationToken cancellationToken) =>
        library.SetCheckAsync(run, footage.Platform, footage.VideoId, new FootageCheck(timeProvider.GetUtcNow(), problem), cancellationToken);
}
