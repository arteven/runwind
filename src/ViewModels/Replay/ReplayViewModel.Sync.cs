using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Runwind.Core.Footage;
using Runwind.Core.Library;
using Runwind.Core.Time;

namespace Runwind.ViewModels.Replay;

// Setting the chosen Footage's Sync by hand, the first one included.
public sealed partial class ReplayViewModel
{
    // The opening of the chosen Footage, which each clock over that video is made with.
    private Task<FootageOpenOutcome>? _opening;
    private int _syncSaves;

    /// <summary>True once the chosen Footage is open in the player: there is a frame to mark.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ResyncCommand))]
    [NotifyCanExecuteChangedFor(nameof(SyncHereCommand))]
    [NotifyCanExecuteChangedFor(nameof(KeyStartIsHereCommand))]
    public partial bool IsVideoReady { get; private set; }

    /// <summary>Why the last Sync set could not be saved, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsSyncUnsaved))]
    public partial string? SyncSaveError { get; private set; }

    public bool ShowsSyncUnsaved => SyncSaveError is not null;

    /// <summary>The save that the last Sync set on this screen began.</summary>
    public Task SyncSaveTask { get; private set; } = Task.CompletedTask;

    // The Sync the Footage had when Resync was chosen, for Restore previous Sync; null when it had none.
    private Sync? _previousSync;

    /// <summary>
    /// The video's side of a Resync, while one is on; null while the playhead follows the video, or there is none.
    /// The timeline's side is this screen's own playhead, on the internal clock.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsResyncing))]
    [NotifyPropertyChangedFor(nameof(CanRestoreSync))]
    public partial UnlinkedVideo? Unlinked { get; private set; }

    /// <summary>
    /// True while video and timeline are unlinked, side by side. Not while the Log is awaited: there is no timeline then.
    /// </summary>
    public bool IsResyncing => Unlinked is not null && ShowsTimeline;

    /// <summary>True during a Resync of Footage that had a Sync before it, which can be brought back.</summary>
    public bool CanRestoreSync => IsResyncing && _previousSync is not null;

    private bool CanResync => ShowsTimeline && IsVideoReady && _clock is IFootagePlayheadClock;

    private bool CanMarkKeyStart => ShowsTimeline && IsVideoReady && (IsResyncing || _clock is IFootagePlayheadClock);

    private bool CanSyncHere => IsResyncing && IsVideoReady;

    /// <summary>"Resync": unlinks video and timeline, each staying where it is and playing if it was.</summary>
    [RelayCommand(CanExecute = nameof(CanResync))]
    private void Resync()
    {
        if (_clock is not IFootagePlayheadClock linked || _opening is not { } opening || Footage.Selected is not { } item || _end is null)
        {
            return;
        }

        var (position, playing, frame) = (linked.Position, linked.IsPlaying, linked.VideoPosition);
        _previousSync = item.Footage.Sync;
        LetGoOfVideo();
        Unlink(opening, frame, position, playing);
    }

    // The two apart, the video at the frame and the timeline at the position given, both playing or both still.
    private void Unlink(Task<FootageOpenOutcome> opening, FootageTime frame, LogTime position, bool playing)
    {
        var video = UnlinkVideo(opening, frame);

        // With no model and no Log there is no timeline to run beside it: the video is shown still.
        if (_end is { } end)
        {
            FollowApart(position, playing, end);
        }

        if (playing)
        {
            video.Play();
        }

        RefreshStepping();
    }

    // The video's side of the split, still at the frame given.
    private UnlinkedVideo UnlinkVideo(Task<FootageOpenOutcome> opening, FootageTime frame)
    {
        // No end of its own to hold it to: the video goes wherever it is long enough to.
        var clock = _clocks.Create(new PlayheadSource.Footage(Sync.Unlinked, opening), Sync.Unlinked.ToLog(frame), new LogTime(long.MaxValue / 2));
        clock.Speed = _viewSettings.Speed;
        var video = new UnlinkedVideo(clock as IFootagePlayheadClock
            ?? throw new InvalidOperationException($"The playhead clock for Footage, {clock.GetType().Name}, can't move a video."));
        video.Failed += OnFootageFailed;
        Unlinked = video;
        return video;
    }

    // The timeline's side of the split: the playhead on the internal clock.
    private void FollowApart(LogTime position, bool playing, LogTime end)
    {
        Follow(new PlayheadSource.Internal(), position, playing, end);
        SyncStatus = SyncStatus.Unlinked;
    }

    /// <summary>"Sync here": the frame on screen is the moment the timeline playhead is at.</summary>
    [RelayCommand(CanExecute = nameof(CanSyncHere))]
    private void SyncHere()
    {
        if (Unlinked is not { } video || _clock is not { } timeline || Footage.Selected is not { } item)
        {
            return;
        }

        var playhead = timeline.Position;
        Link(item, Sync.Here(video.Position, playhead, _timeProvider.GetUtcNow()), playhead, video.IsPlaying);
    }

    /// <summary>"Key start is here": the frame on screen is the first one where the countdown shows "1".</summary>
    [RelayCommand(CanExecute = nameof(CanMarkKeyStart))]
    private void KeyStartIsHere()
    {
        var linked = _clock as IFootagePlayheadClock;
        if (Footage.Selected is not { } item || (Unlinked is null && linked is null))
        {
            return;
        }

        var frame = Unlinked?.Position ?? linked!.VideoPosition;
        var playing = Unlinked?.IsPlaying ?? linked!.IsPlaying;
        MovePlayhead(() => Link(item, Sync.AtKeyStart(frame, _timeProvider.GetUtcNow()), LogTime.CountdownOne, playing));

        // It moves the playhead like a seek, so the view comes to it.
        BringViewTo(Position);
    }

    /// <summary>
    /// "Restore previous Sync", or Esc: links video and timeline again as they were before the Resync. The playhead
    /// stays where the timeline was left, and the video comes to it. Nothing is saved: the Sync never changed.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanRestoreSync))]
    private void RestorePreviousSync()
    {
        if (Unlinked is not { } video || _clock is not { } timeline || _previousSync is not { } previous || _opening is not { } opening)
        {
            return;
        }

        var (position, playing) = (timeline.Position, video.IsPlaying);
        LetGoOfVideo();
        SyncStatus = StatusOf(previous);
        Follow(new PlayheadSource.Footage(previous, opening), position, playing, RunEnd);
    }

    /// <summary>The timeline's own play button during a Resync: <see cref="TogglePlayCommand"/> is then the video's.</summary>
    [RelayCommand(CanExecute = nameof(ShowsTimeline))]
    private void ToggleTimelinePlay() => TogglePlayhead();

    // Has the playhead follow the open video through a new Sync, from the position given, and keeps the Sync.
    private void Link(FootageItem item, Sync sync, LogTime position, bool playing)
    {
        if (_opening is not { } opening)
        {
            return;
        }

        LetGoOfVideo();
        Keep(item, sync);
        SyncStatus = StatusOf(sync);
        Follow(new PlayheadSource.Footage(sync, opening), position, playing, RunEnd);
    }

    // The clocks on screen are left behind with the video still open, for the next one to take over.
    private void LetGoOfVideo()
    {
        if (TakeUnlinked() is { } video)
        {
            video.LetGo();
        }
        else if (_clock is IFootagePlayheadClock linked)
        {
            linked.LetGo();
        }

        Release();
    }

    // Ends a Resync that came to nothing, closing its video. The timeline's clock stays.
    private void DropResync() => TakeUnlinked()?.Dispose();

    private UnlinkedVideo? TakeUnlinked()
    {
        if (Unlinked is not { } video)
        {
            return null;
        }

        video.Failed -= OnFootageFailed;
        Unlinked = null;
        return video;
    }

    private SyncStatus StatusOf(Sync sync) => SyncStatus.Of(sync, _timeProvider.LocalTimeZone);

    private void Keep(FootageItem item, Sync sync)
    {
        item.Footage = item.Footage with { Sync = sync };
        SyncSaveTask = SaveSyncAsync(item.Footage, sync);
    }

    // The save outlives the screen: leaving it must not lose the Sync.
    private async Task SaveSyncAsync(RunFootage footage, Sync sync)
    {
        var save = ++_syncSaves;
        bool saved;
        try
        {
            saved = await _library.SetSyncAsync(_run.Id, footage.Platform, footage.VideoId, sync, CancellationToken.None);
        }
        catch (Exception ex)
        {
            // The edge of the screen: whatever went wrong ends as an icon, not a crash.
            _logger.LogError(ex, "Saving a Sync of {RunId} failed", _run.Id);
            saved = false;
        }

        // Only the last save says whether the Sync on screen is kept.
        if (!_disposed && save == _syncSaves)
        {
            SyncSaveError = saved ? null : "Couldn't save this Sync. It lasts until Runwind closes.";
        }
    }

    private void RefreshSyncCommands()
    {
        ResyncCommand.NotifyCanExecuteChanged();
        SyncHereCommand.NotifyCanExecuteChanged();
        KeyStartIsHereCommand.NotifyCanExecuteChanged();
        RestorePreviousSyncCommand.NotifyCanExecuteChanged();
    }
}
