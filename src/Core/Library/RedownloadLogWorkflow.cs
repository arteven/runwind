using Microsoft.Extensions.Logging;
using Runwind.Core.Logs;

namespace Runwind.Core.Library;

/// <summary>
/// "Re-download a Run's Log": downloads the Log the Run names again, beside the copy it has. The new
/// copy replaces the old only once it is complete, matches the Run and builds; whatever else happens,
/// the Run keeps the copy it has. It ends as an <see cref="AttachLogOutcome"/>, like attaching does.
/// </summary>
public sealed class RedownloadLogWorkflow(AttachLogWorkflow attach, ILogger<RedownloadLogWorkflow> logger)
{
    public async Task<AttachLogOutcome> RedownloadAsync(RunRecord run, IProgress<LogProgress>? progress, CancellationToken cancellationToken)
    {
        if (run.Log is not { } locator)
        {
            logger.LogWarning("{RunId} has no Log to download again", run.Id);
            return new AttachLogOutcome.NotAttached();
        }

        logger.LogInformation("Downloading {Log} of {RunId} again", locator, run.Id);
        var outcome = await attach.AttachLocatedAsync(run, locator, progress, cancellationToken);
        logger.LogInformation("Downloading {Log} of {RunId} again ended as {Outcome}", locator, run.Id, outcome.GetType().Name);
        return outcome;
    }
}
