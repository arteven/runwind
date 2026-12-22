using Runwind.Core.Footage;
using Runwind.Core.Library;
using Runwind.Core.Time;
using Runwind.Testing;
using Runwind.ViewModels.Replay;
using Shouldly;

namespace Runwind.ViewModels.Tests;

// Setting a Sync by hand: Key start is here, Resync with Sync here, and Restore previous Sync.
public partial class ReplayTests
{
    // Watches five seconds from Key start and pauses: the video is at the frame a mark is then made on.
    private void WatchFiveSecondsAndPause(ReplayViewModel replay)
    {
        replay.TogglePlayCommand.Execute(null);
        Watch(TimeSpan.FromSeconds(5));
        replay.TogglePlayCommand.Execute(null);
    }

    private Sync KeptSync(string videoId = HealerVideo) =>
        _harness.Store.Runs.Single().Footage.Single(footage => footage.Locator.Id == videoId).Sync.ShouldNotBeNull();

    // The same Library after the app was closed, with the Run's Replay open again.
    private async Task<ReplayViewModel> ReopenAfterRestartAsync()
    {
        var library = _harness.Restart();
        await library.LoadAsync(Cancel);
        var reopened = _harness.Replays.Create(library.Runs.Single().Run);
        reopened.StartLoading();
        await reopened.LoadTask;
        await reopened.FootageTask;
        return reopened;
    }

    [Fact]
    public async Task Key_start_is_here_puts_LogTime_8000_on_the_frame_on_screen()
    {
        var replay = await ReplayWithAsync(HealerTwitch);
        WatchFiveSecondsAndPause(replay);
        var frame = Player.Position;

        replay.KeyStartIsHereCommand.Execute(null);

        Player.Position.ShouldBe(frame);
        replay.Position.ShouldBe(new LogTime(8_000));
        replay.PositionText.ShouldBe("−0:01.0");
        KeptSync().Anchor.ShouldBe(new Anchor(frame, new LogTime(8_000)));
        KeptSync().Origin.ShouldBe(SyncOrigin.Set);
        var status = replay.SyncStatus.ShouldNotBeNull();
        replay.ShowsSetSync.ShouldBeTrue();
        status.Title.ShouldBe("Synced by you");
        status.Detail.ShouldBe("Video 1:47.3 = timeline −0:01.0. Set with Key start is here, Dec 6.");
    }

    [Fact]
    public async Task A_Sync_set_by_hand_is_still_the_Footages_after_a_restart()
    {
        var replay = await ReplayWithAsync(HealerTwitch);
        WatchFiveSecondsAndPause(replay);
        replay.KeyStartIsHereCommand.Execute(null);
        await replay.SyncSaveTask;
        var set = KeptSync();
        replay.Dispose();

        var reopened = await ReopenAfterRestartAsync();

        // Key start is a second after the marked frame.
        Player.Position.ShouldBe(new FootageTime(set.Anchor.Footage.Milliseconds + 1_000));
        reopened.ShowsSetSync.ShouldBeTrue();
        KeptSync().ShouldBe(set);
    }

    // Five seconds watched and paused, then unlinked.
    private async Task<ReplayViewModel> ResyncingAsync(params RaiderIoRunJson.Video[] videos)
    {
        var replay = await ReplayWithAsync(videos.Length == 0 ? [HealerTwitch] : videos);
        WatchFiveSecondsAndPause(replay);
        replay.ResyncCommand.Execute(null);
        return replay;
    }

    [Fact]
    public async Task Resync_unlinks_the_video_from_the_timeline_without_moving_either()
    {
        var replay = await ReplayWithAsync(HealerTwitch);
        WatchFiveSecondsAndPause(replay);
        var frame = Player.Position;

        replay.ResyncCommand.Execute(null);

        replay.IsResyncing.ShouldBeTrue();
        var video = replay.Unlinked.ShouldNotBeNull();
        video.Position.ShouldBe(frame);
        video.PositionText.ShouldBe("1:47.3");
        video.Progress.ShouldBe(107.3 / 3600, tolerance: 0.0001);
        video.IsPlaying.ShouldBeFalse();
        Player.Position.ShouldBe(frame);
        replay.Position.ShouldBe(KeyStartPlus(5));
        replay.IsPlaying.ShouldBeFalse();
        var status = replay.SyncStatus.ShouldNotBeNull();
        replay.ShowsUnlinked.ShouldBeTrue();
        status.Title.ShouldBe("Unlinked");
        replay.ResyncCommand.CanExecute(null).ShouldBeFalse();
        replay.CanRestoreSync.ShouldBeTrue();
        _harness.Resolver.Resolved.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Unlinked_the_timeline_runs_on_its_own_and_the_video_on_its_own()
    {
        var replay = await ResyncingAsync();
        var video = replay.Unlinked!;
        var frame = Player.Position;

        // The timeline's own play: the video stays.
        replay.ToggleTimelinePlayCommand.Execute(null);
        _harness.Time.Advance(TimeSpan.FromSeconds(3));
        replay.IsPlaying.ShouldBeTrue();
        replay.Position.ShouldBe(KeyStartPlus(8));
        Player.IsPlaying.ShouldBeFalse();
        Player.Position.ShouldBe(frame);
        replay.ToggleTimelinePlayCommand.Execute(null);

        // A click on the timeline moves only the timeline.
        replay.Click(KeyStartPlus(60), row: null, lane: 0, TimeSpan.Zero);
        replay.Position.ShouldBe(KeyStartPlus(60));
        Player.Position.ShouldBe(frame);

        // The video's play: the timeline stays.
        video.TogglePlayCommand.Execute(null);
        Watch(TimeSpan.FromSeconds(2));
        video.IsPlaying.ShouldBeTrue();
        video.Position.ShouldBe(new FootageTime(frame.Milliseconds + 2_000));
        replay.Position.ShouldBe(KeyStartPlus(60));
    }

    [Fact]
    public async Task Unlinked_the_transport_keys_drive_the_video()
    {
        var replay = await ResyncingAsync();
        var video = replay.Unlinked!;
        var frame = Player.Position;

        replay.StepFrameForwardCommand.Execute(null);
        video.Position.ShouldBe(new FootageTime(frame.Milliseconds + 33));
        replay.StepFrameBackCommand.Execute(null);
        video.Position.ShouldBe(frame);

        replay.SeekForwardCommand.Execute(null);
        video.Position.ShouldBe(new FootageTime(frame.Milliseconds + 5_000));
        replay.SeekBackCommand.Execute(null);
        video.Position.ShouldBe(frame);

        replay.TogglePlayCommand.Execute(null);
        Player.IsPlaying.ShouldBeTrue();
        replay.IsPlaying.ShouldBeFalse();
        replay.TogglePlayCommand.Execute(null);

        replay.Position.ShouldBe(KeyStartPlus(5));
    }

    [Fact]
    public async Task The_video_scrubber_reaches_the_whole_video_not_only_the_Run()
    {
        var replay = await ResyncingAsync();
        var video = replay.Unlinked!;

        video.SeekToFraction(0.5);
        Player.Position.ShouldBe(FootageTime.FromSeconds(1800));
        video.PositionText.ShouldBe("30:00.0");

        video.SeekToFraction(0);
        video.Position.ShouldBe(new FootageTime(0));

        video.SeekToFraction(1.5);
        video.Progress.ShouldBe(1);
        replay.Position.ShouldBe(KeyStartPlus(5));
    }

    [Fact]
    public async Task Unlinked_stepping_between_deaths_moves_only_the_timeline()
    {
        var replay = await ResyncingAsync();
        var frame = Player.Position;

        replay.NextEventCommand.Execute(null);
        var atDeath = replay.Position;
        atDeath.ShouldBeGreaterThan(KeyStartPlus(5));
        replay.PreviousEventCommand.Execute(null);
        replay.NextSpikeCommand.Execute(null);
        replay.Position.ShouldBeGreaterThan(KeyStartPlus(5));
        replay.PreviousSpikeCommand.Execute(null);

        Player.Position.ShouldBe(frame);
        replay.Unlinked!.Position.ShouldBe(frame);
    }

    [Fact]
    public async Task Sync_here_pairs_the_frame_on_screen_with_the_timeline_playhead()
    {
        var replay = await ResyncingAsync();
        var video = replay.Unlinked!;
        video.SeekToFraction(0.1);
        replay.Click(KeyStartPlus(600), row: null, lane: 0, TimeSpan.Zero);

        replay.SyncHereCommand.Execute(null);

        replay.IsResyncing.ShouldBeFalse();
        replay.Unlinked.ShouldBeNull();
        replay.Position.ShouldBe(KeyStartPlus(600));
        Player.Position.ShouldBe(FootageTime.FromSeconds(360));
        KeptSync().Anchor.ShouldBe(new Anchor(FootageTime.FromSeconds(360), KeyStartPlus(600)));
        KeptSync().Origin.ShouldBe(SyncOrigin.Set);
        replay.ShowsSetSync.ShouldBeTrue();
        replay.SyncStatus!.Detail.ShouldBe("Video 6:00.0 = timeline 10:00.0. Set with Sync here, Dec 6.");

        // Linked again: the playhead follows the video, and the video a click.
        replay.TogglePlayCommand.Execute(null);
        Watch(TimeSpan.FromSeconds(10));
        replay.Position.ShouldBe(KeyStartPlus(610));
        replay.Click(KeyStartPlus(620), row: null, lane: 0, TimeSpan.Zero);
        Player.Position.ShouldBe(FootageTime.FromSeconds(380));
    }

    [Fact]
    public async Task Key_start_is_here_in_the_split_marks_the_frame_the_video_is_on()
    {
        var replay = await ResyncingAsync();
        replay.Unlinked!.SeekToFraction(0.025);
        replay.Click(KeyStartPlus(600), row: null, lane: 0, TimeSpan.Zero);

        replay.KeyStartIsHereCommand.Execute(null);

        replay.IsResyncing.ShouldBeFalse();
        replay.Position.ShouldBe(new LogTime(8_000));
        Player.Position.ShouldBe(FootageTime.FromSeconds(90));
        KeptSync().Anchor.ShouldBe(new Anchor(FootageTime.FromSeconds(90), new LogTime(8_000)));
        replay.ShowsSetSync.ShouldBeTrue();
        // The timeline was ten minutes on: the view comes back with the playhead.
        replay.ViewStart.ShouldBeLessThanOrEqualTo(new LogTime(8_000));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Sync_here_leaves_the_video_playing_or_paused_as_it_was(bool playing)
    {
        var replay = await ResyncingAsync();
        if (playing)
        {
            replay.Unlinked!.TogglePlayCommand.Execute(null);
        }
        else
        {
            // Only the timeline was playing: what follows the video does not take that over.
            replay.ToggleTimelinePlayCommand.Execute(null);
        }

        replay.SyncHereCommand.Execute(null);

        Player.IsPlaying.ShouldBe(playing);
        replay.IsPlaying.ShouldBe(playing);
    }

    [Fact]
    public async Task Restore_previous_Sync_brings_the_old_one_back_exactly_and_saves_nothing()
    {
        var replay = await ReplayWithAsync(HealerTwitch);
        WatchFiveSecondsAndPause(replay);
        var estimate = KeptSync();
        replay.ResyncCommand.Execute(null);
        replay.Unlinked!.SeekToFraction(0.5);
        replay.Click(KeyStartPlus(60), row: null, lane: 0, TimeSpan.Zero);

        replay.RestorePreviousSyncCommand.Execute(null);

        replay.IsResyncing.ShouldBeFalse();
        KeptSync().ShouldBe(estimate);
        replay.ShowsEstimatedSync.ShouldBeTrue();
        // The playhead stays where the timeline was left, and the video comes to it by the old Sync.
        replay.Position.ShouldBe(KeyStartPlus(60));
        Player.Position.ShouldBe(new FootageTime(HealerKeyStart.Milliseconds + 60_000));
        replay.RestorePreviousSyncCommand.CanExecute(null).ShouldBeFalse();
    }

    [Fact]
    public async Task Restore_previous_Sync_also_brings_back_one_set_by_hand()
    {
        var replay = await ReplayWithAsync(HealerTwitch);
        WatchFiveSecondsAndPause(replay);
        replay.KeyStartIsHereCommand.Execute(null);
        var set = KeptSync();

        replay.ResyncCommand.Execute(null);
        replay.RestorePreviousSyncCommand.Execute(null);

        KeptSync().ShouldBe(set);
        replay.SyncStatus!.Detail.ShouldContain("Set with Key start is here");
        Player.Position.ShouldBe(set.Anchor.Footage);
    }

    [Fact]
    public async Task After_a_restart_each_Footage_keeps_its_own_Sync()
    {
        var replay = await ReplayWithAsync(HealerTwitch, TankTwitch);
        WatchFiveSecondsAndPause(replay);
        replay.KeyStartIsHereCommand.Execute(null);
        var healers = KeptSync();

        replay.SelectFootageCommand.Execute(replay.Footage.Items.Single(item => item.Pov == "Tank1"));
        await replay.FootageTask;
        replay.ShowsEstimatedSync.ShouldBeTrue();
        replay.ResyncCommand.Execute(null);
        replay.Unlinked!.SeekToFraction(0.2);
        replay.SyncHereCommand.Execute(null);
        var tanks = KeptSync(TankVideo);
        await replay.SyncSaveTask;

        KeptSync().ShouldBe(healers);
        tanks.ShouldNotBe(healers);
        replay.Dispose();

        var reopened = await ReopenAfterRestartAsync();
        reopened.SyncStatus!.Detail.ShouldContain("Set with Key start is here");
        reopened.SelectFootageCommand.Execute(reopened.Footage.Items.Single(item => item.Pov == "Tank1"));
        await reopened.FootageTask;

        reopened.SyncStatus!.Detail.ShouldContain("Set with Sync here");
        KeptSync().ShouldBe(healers);
        KeptSync(TankVideo).ShouldBe(tanks);
    }

    [Fact]
    public async Task Choosing_other_Footage_while_unlinked_drops_the_Resync()
    {
        var replay = await ResyncingAsync(HealerTwitch, TankTwitch);
        var estimate = KeptSync();
        replay.Unlinked!.SeekToFraction(0.5);

        replay.SelectFootageCommand.Execute(replay.Footage.Items.Single(item => item.Pov == "Tank1"));
        await replay.FootageTask;

        replay.IsResyncing.ShouldBeFalse();
        replay.ShowsEstimatedSync.ShouldBeTrue();
        KeptSync().ShouldBe(estimate);
        replay.Position.ShouldBe(KeyStartPlus(5));
        // The tank's video at that moment, by its own Sync.
        Player.Position.ShouldBe(new FootageTime(198_300 + 9_000 + 5_000));
    }

    [Fact]
    public async Task A_stream_that_dies_while_unlinked_leaves_the_timeline_alone_and_paused()
    {
        var replay = await ResyncingAsync();
        replay.ToggleTimelinePlayCommand.Execute(null);
        _harness.Resolver.Set(HealersVideo, Removed);

        Player.FailFootage("The video could not be played: loading failed.");

        replay.IsResyncing.ShouldBeFalse();
        replay.IsPlaying.ShouldBeFalse();
        replay.Position.ShouldBe(KeyStartPlus(5));
        replay.SyncStatus.ShouldBeNull();
        replay.Footage.Selected!.IsUnavailable.ShouldBeTrue();
        replay.KeyStartIsHereCommand.CanExecute(null).ShouldBeFalse();
        replay.SyncHereCommand.CanExecute(null).ShouldBeFalse();
    }

    [Fact]
    public async Task There_is_no_frame_to_mark_while_the_stream_resolves()
    {
        var gate = new TaskCompletionSource();
        _harness.Resolver.Gate = gate.Task;
        var replay = await ReplayWithAsync(HealerTwitch);

        replay.ResyncCommand.CanExecute(null).ShouldBeFalse();
        replay.KeyStartIsHereCommand.CanExecute(null).ShouldBeFalse();

        gate.SetResult();
        await replay.FootageTask;

        replay.ResyncCommand.CanExecute(null).ShouldBeTrue();
        replay.KeyStartIsHereCommand.CanExecute(null).ShouldBeTrue();
    }

    [Fact]
    public async Task With_no_Footage_there_is_nothing_to_sync()
    {
        var replay = await ReplayWithAsync();

        replay.SyncStatus.ShouldBeNull();
        replay.ResyncCommand.CanExecute(null).ShouldBeFalse();
        replay.KeyStartIsHereCommand.CanExecute(null).ShouldBeFalse();
        replay.SyncHereCommand.CanExecute(null).ShouldBeFalse();
        replay.RestorePreviousSyncCommand.CanExecute(null).ShouldBeFalse();
    }

    [Fact]
    public async Task Leaving_while_unlinked_lets_go_of_the_video_and_keeps_the_old_Sync()
    {
        var replay = await ResyncingAsync();
        var estimate = KeptSync();

        replay.BackCommand.Execute(null);

        (await Player.PlayAsync(Cancel)).ShouldBeOfType<FootagePlayerResult.NoFootage>();
        KeptSync().ShouldBe(estimate);
    }

    [Fact]
    public async Task A_Sync_that_cannot_be_saved_still_holds_and_says_so()
    {
        var replay = await ReplayWithAsync(HealerTwitch);
        WatchFiveSecondsAndPause(replay);
        _harness.Store.SaveFailure = new IOException("disk full");

        replay.KeyStartIsHereCommand.Execute(null);
        await replay.SyncSaveTask;

        replay.ShowsSetSync.ShouldBeTrue();
        replay.ShowsSyncUnsaved.ShouldBeTrue();
        replay.SyncSaveError.ShouldBe("Couldn't save this Sync. It lasts until Runwind closes.");

        // The next save that works takes the mark away.
        _harness.Store.SaveFailure = null;
        replay.KeyStartIsHereCommand.Execute(null);
        await replay.SyncSaveTask;
        replay.ShowsSyncUnsaved.ShouldBeFalse();
    }
}
