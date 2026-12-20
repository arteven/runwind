using Microsoft.Extensions.Logging;
using Runwind.Core.Library;

namespace Runwind.ViewModels;

/// <summary>
/// "Refresh from Raider.IO", from a Run's Library row or its Replay: one Run workflow, then the availability check of
/// each Footage it added. The Run's <see cref="RefreshStatus"/> says how it is going wherever the Run is shown. Only one
/// runs for a Run at a time; it runs beside a Log action.
/// </summary>
/// <remarks>The work is the Run's, not the screen's: it goes on if the screen that asked is left.</remarks>
public sealed class RefreshActions(RefreshStatuses statuses, RefreshRunWorkflow workflow, FootageStatuses footage, ILogger<RefreshActions> logger)
{
    /// <summary>True when the Run's origin can be asked for it again.</summary>
    public bool CanRefresh(RunRecord run) => workflow.CanRefresh(run);

    public async Task RefreshAsync(RunRecord run, CancellationToken cancellationToken)
    {
        var status = statuses.Of(run.Id);
        if (status.IsUnderWay)
        {
            return;
        }

        status.Begin();
        try
        {
            var outcome = await workflow.RefreshAsync(run, new InlineProgress<DateTimeOffset?>(status.Waiting), cancellationToken);
            status.Show(outcome);
            if (outcome is RefreshRunOutcome.Refreshed refreshed)
            {
                footage.Check(refreshed.Run.Id, refreshed.Added);
            }
        }
        catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested)
        {
            logger.LogInformation(ex, "Refreshing {RunId} was cancelled", run.Id);
            status.Clear();
        }
    }
}
