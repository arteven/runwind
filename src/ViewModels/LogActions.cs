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
/// is then on the Run's Library row. A failure leaves the Run's Log as it was.
/// </remarks>
public sealed class LogActions(LogStatuses statuses, AttachLogWorkflow attach, RedownloadLogWorkflow redownload)
{
    /// <summary>Attaches the Log <paramref name="link"/> names, or replaces the Run's Log with it when it has one.</summary>
    public async Task AttachAsync(RunRecord run, string link, CancellationToken cancellationToken)
    {
        var status = statuses.Of(run.Id);
        if (status.IsUnderWay)
        {
            return;
        }

        status.Begin(run.Log is null ? LogAction.Attach : LogAction.Replace);
        var outcome = await attach.AttachAsync(run, link, new InlineProgress<LogProgress>(status.ShowDownloading), cancellationToken);
        status.Show(outcome);
    }

    /// <summary>Downloads the Run's Log again. The copy it has stays in use until the new one has built.</summary>
    public async Task RedownloadAsync(RunRecord run, CancellationToken cancellationToken)
    {
        var status = statuses.Of(run.Id);
        if (status.IsUnderWay)
        {
            return;
        }

        status.Begin(LogAction.Redownload);
        var outcome = await redownload.RedownloadAsync(run, new InlineProgress<LogProgress>(status.ShowDownloading), cancellationToken);
        status.Show(outcome);
    }
}
