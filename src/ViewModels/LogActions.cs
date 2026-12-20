using Microsoft.Extensions.Logging;
using Runwind.Core.Library;
using Runwind.Core.Logs;

namespace Runwind.ViewModels;

/// <summary>
/// What can be done to a Run's Log, from its Library row or its Replay: attach one, replace it with another
/// from a link, or download it again. Each is one Run workflow, and the Run's <see cref="LogStatus"/> says how it
/// is going wherever the Run is shown. Only one runs for a Run at a time.
/// </summary>
/// <remarks>
/// The work is the Run's, not the screen's: it goes on if the screen that asked is left, and its ring or failure
/// is then on the Run's Library row. A failure leaves the Run's Log as it was, and so does cancelling.
/// </remarks>
public sealed class LogActions(LogStatuses statuses, AttachLogWorkflow attach, RedownloadLogWorkflow redownload, ILogger<LogActions> logger)
{
    /// <summary>True when the Run has a Log that can be downloaded again or replaced: not a local one.</summary>
    public static bool CanChange(RunRecord run) => run.Log is { } log && LogRegistry.CanDownload(log);

    /// <summary>Attaches the Log <paramref name="link"/> names, or replaces the Run's Log with it when it has one.</summary>
    public Task AttachAsync(RunRecord run, string link, CancellationToken cancellationToken) =>
        RunAsync(run, run.Log is null ? LogAction.Attach : LogAction.Replace, progress => attach.AttachAsync(run, link, progress, cancellationToken), cancellationToken);

    /// <summary>Downloads the Run's Log again. The copy it has stays in use until the new one has built.</summary>
    public Task RedownloadAsync(RunRecord run, CancellationToken cancellationToken) =>
        RunAsync(run, LogAction.Redownload, progress => redownload.RedownloadAsync(run, progress, cancellationToken), cancellationToken);

    private async Task RunAsync(RunRecord run, LogAction action, Func<IProgress<LogProgress>, Task<AttachLogOutcome>> workflow, CancellationToken cancellationToken)
    {
        var status = statuses.Of(run.Id);
        if (status.IsUnderWay)
        {
            return;
        }

        status.Begin(action);
        try
        {
            status.Show(await workflow(new InlineProgress<LogProgress>(status.ShowDownloading)));
        }
        catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested)
        {
            logger.LogInformation(ex, "{Action} of the Log of {RunId} was cancelled", action, run.Id);
            status.Cancelled();
        }
    }
}
