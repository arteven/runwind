using Microsoft.Extensions.Logging;
using Runwind.Core.Diagnostics;
using Runwind.Core.Footage;
using Runwind.Core.Time;

namespace Runwind.ViewModels.Replay;

// Carrying on when the video on screen stops working, as when a stream's signed address expires: the Footage
// resolves and opens again, and the Replay goes on where it was.
public sealed partial class ReplayViewModel
{
    // A video that stops working again sooner than this after it was brought back is given up on: a stream that
    // can't get past the same place would otherwise be resolved for ever.
    private static readonly TimeSpan ReconnectHold = TimeSpan.FromSeconds(30);

    // When the last reconnect brought the chosen Footage's video back, or null.
    private long? _reconnectedAt;

    private void OnFootageFailed(object? sender, FootageFailedEventArgs e)
    {
        if (!(ReferenceEquals(sender, _clock) || ReferenceEquals(sender, Unlinked)) || Footage.Selected is not { } item)
        {
            return;
        }

        if (_reconnectedAt is { } at && _timeProvider.GetElapsedTime(at) < ReconnectHold)
        {
            var reason = StreamAddresses.Redact(e.Reason);
            _logger.LogWarning("The Footage of {RunId} stopped working again just after reconnecting: {Reason}", _run.Id, reason);
            FallBack(item, $"{item.Platform}: {reason.TrimEnd('.')}", playing: false);
            return;
        }

        Reconnect(item, e.Reason);
    }

    // The clock over the dead video gives way to one over the video that is opening, which holds the playhead
    // where it is, keeps what is asked of it meanwhile, and does it once the video is open.
    private void Reconnect(FootageItem item, string reason)
    {
        CancelFootage();
        _footageLoad = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        var token = _footageLoad.Token;

        // A video moving on its own keeps its own frame and play or pause; the timeline beside it is left as it is.
        var apart = TakeUnlinked();
        var (frame, videoPlaying) = apart is null ? default : (apart.Position, apart.IsPlaying);
        var (position, playing) = (LogTime.KeyStart, false);
        if (apart is not null)
        {
            apart.LetGo();
        }
        else
        {
            // Left open, so that the last picture stays up until the new stream takes its place.
            (_clock as IFootagePlayheadClock)?.LetGo();
            (position, playing) = Release();
        }

        var opening = _openFootage.ReconnectAsync(item.Footage, reason, token);
        _opening = opening;
        Footage.IsReconnecting = true;
        if (apart is not null)
        {
            var video = UnlinkVideo(opening, frame);
            if (videoPlaying)
            {
                video.Play();
            }

            RefreshStepping();
        }
        else if (item.Footage.Sync is { } sync)
        {
            Follow(new PlayheadSource.Footage(sync, opening), position, playing, RunEnd);
        }

        FootageTask = AwaitFootageAsync(item, opening, reconnecting: true, token);
    }
}
