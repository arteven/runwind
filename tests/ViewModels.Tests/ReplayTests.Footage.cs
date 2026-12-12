using Microsoft.Extensions.Logging;
using Runwind.Core.Footage;
using Runwind.Core.Time;
using Runwind.Testing;
using Runwind.ViewModels.Replay;
using Shouldly;

namespace Runwind.ViewModels.Tests;

// Footage in the Replay: the real resolve-and-open workflow and Footage clock over a scripted
// resolver and a scripted player.
public partial class ReplayTests
{
    private const string HealerVideo = "2000000010";
    private const string TankVideo = "2000000020";

    // Raider.IO says the Run starts 95 s into the healer's video, so dungeonstart sits at 93.3 s.
    private static readonly RaiderIoRunJson.Video HealerTwitch = new("twitch", HealerVideo, "Healer1", 95);
    private static readonly RaiderIoRunJson.Video TankTwitch = new("twitch", TankVideo, "Tank1", 200);
    private static readonly RaiderIoRunJson.Video TankYouTube = new("youtube", "abcDEF12345", "Tank1");

    // Raider.IO gives no start time for these, so there is nothing to sync them by.
    private static readonly RaiderIoRunJson.Video HealerTwitchUntimed = new("twitch", HealerVideo, "Healer1");
    private static readonly RaiderIoRunJson.Video TankTwitchUntimed = new("twitch", TankVideo, "Tank1");

    // Where Key start is in the healer's video.
    private static readonly FootageTime HealerKeyStart = new(95_000 - 1_700 + 9_000);

    private static RaiderIoRunJson RunAWith(params RaiderIoRunJson.Video[] videos) => new()
    {
        Season = RunA.Season,
        Id = RunA.Id,
        Dungeon = RunA.Dungeon,
        Level = RunA.Level,
        Region = RunA.Region,
        CompletedAt = RunA.CompletedAt,
        ClearTime = RunA.ClearTime,
        Timer = RunA.Timer,
        Chests = RunA.Chests,
        Videos = videos,
    };

    private ScriptedFootagePlayer Player => _harness.Player;

    private void KnowVideos(params string[] videoIds)
    {
        foreach (var id in videoIds)
        {
            Player.AddFootage(ScriptedFootageResolver.StreamOf(id), FootageTime.FromSeconds(3600));
        }
    }

    // Run A with the given Footage, its Log attached, and its Replay open and built.
    private async Task<ReplayViewModel> ReplayWithAsync(params RaiderIoRunJson.Video[] videos)
    {
        KnowVideos(HealerVideo, TankVideo);
        _harness.Know(RunAWith(videos));
        return await ReplayOfRunAAsync();
    }

    // The time passes and the video, which was playing, reports where it got to.
    private void Watch(TimeSpan time)
    {
        _harness.Time.Advance(time);
        Player.Advance(time);
    }

    private static LogTime KeyStartPlus(double seconds) => LogTime.KeyStart + TimeSpan.FromSeconds(seconds);

    [Fact]
    public async Task Twitch_Footage_opens_at_its_estimated_Sync()
    {
        var replay = await ReplayWithAsync(HealerTwitch);

        _harness.Resolver.Resolved.ShouldBe([new FootageLocator.Twitch(HealerVideo)]);
        Player.Position.ShouldBe(HealerKeyStart);
        Player.IsPlaying.ShouldBeFalse();
        replay.Position.ShouldBe(LogTime.KeyStart);
        replay.Footage.IsResolving.ShouldBeFalse();
        replay.Footage.ShowsVideo.ShouldBeTrue();
        var sync = replay.SyncStatus.ShouldNotBeNull();
        sync.State.ShouldBe(SyncState.Estimated);
        sync.Title.ShouldBe("Sync estimated");
    }

    // A stream's timestamps put the frame a hair off the time asked for.
    [Fact]
    public async Task A_seek_that_lands_a_millisecond_early_still_reads_as_asked()
    {
        Player.SeekError = TimeSpan.FromMilliseconds(-1);

        var replay = await ReplayWithAsync(HealerTwitch);

        replay.PositionText.ShouldBe("0:00.0");
        replay.Click(KeyStartPlus(300), row: null, lane: 0, TimeSpan.Zero);
        replay.PositionText.ShouldBe("5:00.0");
        replay.StepFrameForwardCommand.Execute(null);
        replay.Position.ShouldBeGreaterThan(KeyStartPlus(300));
    }

    [Fact]
    public async Task The_playhead_follows_the_video_and_runs_smoothly_between_its_updates()
    {
        var replay = await ReplayWithAsync(HealerTwitch);

        replay.TogglePlayCommand.Execute(null);
        Player.IsPlaying.ShouldBeTrue();
        replay.IsPlaying.ShouldBeTrue();

        Watch(TimeSpan.FromSeconds(10));
        replay.Position.ShouldBe(KeyStartPlus(10));

        // No news from the player for a moment: the playhead moves on at the playback rate.
        _harness.Time.Advance(TimeSpan.FromMilliseconds(160));
        replay.Position.ShouldBe(KeyStartPlus(10.16));

        replay.TogglePlayCommand.Execute(null);
        Player.IsPlaying.ShouldBeFalse();
        replay.IsPlaying.ShouldBeFalse();
        replay.Position.ShouldBe(KeyStartPlus(10));
    }

    [Fact]
    public async Task A_video_that_stops_moving_does_not_let_the_playhead_run_away()
    {
        var replay = await ReplayWithAsync(HealerTwitch);
        replay.TogglePlayCommand.Execute(null);

        // The stream is buffering: playing, but no new position for three seconds.
        _harness.Time.Advance(TimeSpan.FromSeconds(3));

        replay.Position.ShouldBeLessThanOrEqualTo(KeyStartPlus(0.5));
    }

    [Fact]
    public async Task Clicking_the_timeline_seeks_the_video_through_the_Sync()
    {
        var replay = await ReplayWithAsync(HealerTwitch);

        replay.Click(KeyStartPlus(600), row: null, lane: 0, TimeSpan.Zero);

        Player.Position.ShouldBe(new FootageTime(HealerKeyStart.Milliseconds + 600_000));
        replay.Position.ShouldBe(KeyStartPlus(600));
        replay.ViewStart.ShouldBeGreaterThan(LogTime.KeyStart);
    }

    [Fact]
    public async Task While_the_stream_resolves_the_timeline_is_live_and_play_waits_for_it()
    {
        var gate = new TaskCompletionSource();
        _harness.Resolver.Gate = gate.Task;

        var replay = await ReplayWithAsync(HealerTwitch);

        replay.ShowsTimeline.ShouldBeTrue();
        replay.Footage.IsResolving.ShouldBeTrue();
        replay.TogglePlayCommand.Execute(null);
        replay.Click(KeyStartPlus(60), row: null, lane: 0, TimeSpan.Zero);
        _harness.Time.Advance(TimeSpan.FromSeconds(5));
        replay.IsPlaying.ShouldBeTrue();
        replay.Position.ShouldBe(KeyStartPlus(60));
        Player.IsPlaying.ShouldBeFalse();

        gate.SetResult();
        await replay.FootageTask;

        replay.Footage.IsResolving.ShouldBeFalse();
        Player.IsPlaying.ShouldBeTrue();
        Player.Position.ShouldBe(new FootageTime(HealerKeyStart.Milliseconds + 60_000));
        replay.Position.ShouldBe(KeyStartPlus(60));
    }

    [Fact]
    public async Task A_frame_step_moves_exactly_one_frame_and_pauses()
    {
        var replay = await ReplayWithAsync(HealerTwitch);
        replay.CanStepFrames.ShouldBeTrue();
        replay.TogglePlayCommand.Execute(null);

        replay.StepFrameForwardCommand.Execute(null);

        Player.IsPlaying.ShouldBeFalse();
        replay.IsPlaying.ShouldBeFalse();
        // The sample is 30 fps: one frame on from 102.3 s.
        Player.Position.ShouldBe(new FootageTime(102_333));
        replay.Position.ShouldBe(new LogTime(9_033));

        replay.StepFrameBackCommand.Execute(null);

        Player.Position.ShouldBe(HealerKeyStart);
        replay.Position.ShouldBe(LogTime.KeyStart);
    }

    [Fact]
    public async Task The_Sync_is_saved_with_the_Run_and_used_again_after_a_restart()
    {
        var replay = await ReplayWithAsync(HealerTwitch);
        var kept = _harness.Store.Runs.Single();
        kept.Footage.Single().Sync.ShouldBe(Sync.EstimateTwitch(new FootageTime(95_000)));
        replay.Dispose();

        // A Sync the user set earlier, as the file keeps it.
        var set = new Sync(new Anchor(new FootageTime(500_000), new LogTime(8_000)), SyncOrigin.Set);
        _harness.Store.Seed(kept with { Footage = [kept.Footage[0] with { Sync = set }] }, RunAWith(HealerTwitch).ToBytes());
        var library = _harness.Restart();
        await library.LoadAsync(Cancel);
        var reopened = _harness.Replays.Create(library.Runs.Single().Run);
        reopened.StartLoading();
        await reopened.LoadTask;
        await reopened.FootageTask;

        Player.Position.ShouldBe(new FootageTime(501_000));
        var status = reopened.SyncStatus.ShouldNotBeNull();
        status.State.ShouldBe(SyncState.SetByUser);
        status.Title.ShouldBe("Synced by you");
    }

    [Theory]
    [InlineData("tool", "yt-dlp not found")]
    [InlineData("removed", "Twitch: the video was removed · checked on open")]
    [InlineData("libmpv", "Twitch: libmpv was not found · checked on open")]
    public async Task Footage_that_cannot_play_says_why_and_the_timeline_carries_on_alone(string cause, string expected)
    {
        var locator = new FootageLocator.Twitch(HealerVideo);
        // The check passes, so that it is opening the video that fails.
        _harness.Resolver.SetCheck(locator, new FootageAvailability.Available());
        switch (cause)
        {
            case "tool":
                _harness.Resolver.Set(locator, new FootageResolution.ToolMissing("yt-dlp"));
                break;
            case "removed":
                _harness.Resolver.Set(locator, new FootageResolution.Unavailable("the video was removed"));
                break;
            default:
                Player.UnavailableReason = "libmpv was not found";
                break;
        }

        var replay = await ReplayWithAsync(HealerTwitch);

        var footage = replay.Footage.Selected.ShouldNotBeNull();
        footage.IsUnavailable.ShouldBeTrue();
        footage.Problem.ShouldBe(expected);
        replay.Footage.HasFootage.ShouldBeTrue();
        replay.Footage.ShowsVideo.ShouldBeFalse();
        replay.Footage.IsResolving.ShouldBeFalse();
        replay.SyncStatus.ShouldBeNull();
        replay.CanStepFrames.ShouldBeFalse();
        replay.StepFrameForwardCommand.CanExecute(null).ShouldBeFalse();

        replay.TogglePlayCommand.Execute(null);
        _harness.Time.Advance(TimeSpan.FromSeconds(2));
        replay.Position.ShouldBe(KeyStartPlus(2));
    }

    [Fact]
    public async Task Play_asked_for_before_a_resolve_fails_goes_on_along_the_timeline()
    {
        var gate = new TaskCompletionSource();
        _harness.Resolver.Gate = gate.Task;
        _harness.Resolver.Set(new FootageLocator.Twitch(HealerVideo), new FootageResolution.Unavailable("the video was removed"));
        _harness.Resolver.SetCheck(new FootageLocator.Twitch(HealerVideo), new FootageAvailability.Available());
        var replay = await ReplayWithAsync(HealerTwitch);
        replay.TogglePlayCommand.Execute(null);

        gate.SetResult();
        await replay.FootageTask;
        _harness.Time.Advance(TimeSpan.FromSeconds(2));

        replay.IsPlaying.ShouldBeTrue();
        replay.Position.ShouldBe(KeyStartPlus(2));
    }

    [Fact]
    public async Task A_stream_that_dies_leaves_the_Replay_paused_where_it_was()
    {
        var replay = await ReplayWithAsync(HealerTwitch);
        replay.TogglePlayCommand.Execute(null);
        Watch(TimeSpan.FromSeconds(30));

        Player.FailFootage("The video could not be played: loading failed.");

        var footage = replay.Footage.Selected.ShouldNotBeNull();
        footage.IsUnavailable.ShouldBeTrue();
        footage.Problem.ShouldNotBeNull().ShouldContain("loading failed");
        replay.IsPlaying.ShouldBeFalse();
        replay.Position.ShouldBe(KeyStartPlus(30));
        replay.CanStepFrames.ShouldBeFalse();
        replay.Click(KeyStartPlus(40), row: null, lane: 0, TimeSpan.Zero);
        replay.Position.ShouldBe(KeyStartPlus(40));
    }

    [Fact]
    public async Task The_picker_lists_the_Twitch_Footage_and_starts_on_the_healers()
    {
        var replay = await ReplayWithAsync(TankTwitch, TankYouTube, HealerTwitch);

        replay.Footage.Items.Select(item => (item.Pov, item.Platform, item.ClassSlug))
            .ShouldBe([("Tank1", "Twitch", "paladin"), ("Healer1", "Twitch", "shaman")]);
        replay.Footage.Selected.ShouldNotBeNull().Pov.ShouldBe("Healer1");
        replay.Footage.Items.Single(item => item.IsSelected).Pov.ShouldBe("Healer1");
    }

    [Fact]
    public async Task Choosing_other_Footage_carries_on_from_the_same_moment_in_the_other_video()
    {
        var replay = await ReplayWithAsync(TankTwitch, HealerTwitch);
        replay.TogglePlayCommand.Execute(null);
        Watch(TimeSpan.FromSeconds(30));

        replay.SelectFootageCommand.Execute(replay.Footage.Items[0]);
        await replay.FootageTask;

        replay.Footage.Selected.ShouldNotBeNull().Pov.ShouldBe("Tank1");
        // The tank's video: dungeonstart at 200 − 1.7 s.
        Player.Position.ShouldBe(new FootageTime(198_300 + 39_000));
        Player.IsPlaying.ShouldBeTrue();
        Watch(TimeSpan.FromSeconds(1));
        replay.Position.ShouldBe(KeyStartPlus(31));
    }

    [Fact]
    public async Task Choosing_other_Footage_while_the_first_resolves_opens_only_the_other()
    {
        var gate = new TaskCompletionSource();
        _harness.Resolver.Gate = gate.Task;
        var replay = await ReplayWithAsync(TankTwitch, HealerTwitch);
        replay.TogglePlayCommand.Execute(null);

        replay.SelectFootageCommand.Execute(replay.Footage.Items[0]);
        gate.SetResult();
        await replay.FootageTask;

        replay.Footage.Selected.ShouldNotBeNull().Pov.ShouldBe("Tank1");
        replay.Footage.IsResolving.ShouldBeFalse();
        replay.Footage.Items.ShouldAllBe(item => !item.IsUnavailable);
        Player.IsPlaying.ShouldBeTrue();
        Player.Position.ShouldBe(new FootageTime(198_300 + 9_000));
    }

    [Fact]
    public async Task Leaving_the_Replay_lets_go_of_the_video()
    {
        var replay = await ReplayWithAsync(HealerTwitch);
        replay.TogglePlayCommand.Execute(null);

        replay.BackCommand.Execute(null);

        Player.IsPlaying.ShouldBeFalse();
        (await Player.PlayAsync(Cancel)).ShouldBeOfType<FootagePlayerResult.NoFootage>();
    }

    [Fact]
    public async Task Leaving_while_the_stream_resolves_opens_nothing()
    {
        var gate = new TaskCompletionSource();
        _harness.Resolver.Gate = gate.Task;
        var replay = await ReplayWithAsync(HealerTwitch);

        replay.BackCommand.Execute(null);
        gate.SetResult();
        await replay.FootageTask;

        (await Player.PlayAsync(Cancel)).ShouldBeOfType<FootagePlayerResult.NoFootage>();
    }

    [Fact]
    public async Task The_playhead_stops_at_the_end_of_the_Run_and_pauses_the_video()
    {
        var replay = await ReplayWithAsync(HealerTwitch);
        var end = replay.Model.ShouldNotBeNull().End;
        replay.SeekTo(end - TimeSpan.FromSeconds(1));
        replay.TogglePlayCommand.Execute(null);

        Watch(TimeSpan.FromSeconds(2));

        replay.Position.ShouldBe(end);
        replay.IsPlaying.ShouldBeFalse();
        Player.IsPlaying.ShouldBeFalse();
    }

    [Fact]
    public async Task A_Run_with_only_YouTube_Footage_has_no_Footage_bar_yet()
    {
        var replay = await ReplayWithAsync(TankYouTube);

        replay.Footage.HasFootage.ShouldBeFalse();
        replay.Footage.ShowsVideo.ShouldBeFalse();
        replay.CanStepFrames.ShouldBeFalse();
        _harness.Resolver.Resolved.ShouldBeEmpty();
    }

    [Fact]
    public async Task Twitch_Footage_with_no_start_time_cannot_be_synced_and_says_so()
    {
        var replay = await ReplayWithAsync(new RaiderIoRunJson.Video("twitch", HealerVideo, "Healer1"));

        var footage = replay.Footage.Selected.ShouldNotBeNull();
        footage.IsUnavailable.ShouldBeTrue();
        footage.Problem.ShouldBe("Twitch: Raider.IO gives no start time to sync by · checked on open");
        _harness.Resolver.Resolved.ShouldBeEmpty();
    }

    [Fact]
    public async Task Footage_with_no_start_time_is_unavailable_before_anyone_chooses_it()
    {
        var replay = await ReplayWithAsync(HealerTwitch, TankTwitchUntimed);

        var tank = replay.Footage.Items[1];
        tank.IsSelected.ShouldBeFalse();
        tank.IsUnavailable.ShouldBeTrue();
        tank.Problem.ShouldBe("Twitch: Raider.IO gives no start time to sync by · checked on open");
        replay.Footage.Items[0].IsUnavailable.ShouldBeFalse();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_Replay_starts_on_Footage_that_can_play_when_the_healers_cannot(bool tankListedFirst)
    {
        var replay = await ReplayWithAsync(tankListedFirst ? [TankTwitch, HealerTwitchUntimed] : [HealerTwitchUntimed, TankTwitch]);

        replay.Footage.Selected.ShouldNotBeNull().Pov.ShouldBe("Tank1");
        replay.Footage.ShowsVideo.ShouldBeTrue();
        _harness.Resolver.Resolved.ShouldBe([new FootageLocator.Twitch(TankVideo)]);
    }

    [Fact]
    public async Task Footage_with_no_start_time_cannot_be_chosen_while_another_resolves()
    {
        var gate = new TaskCompletionSource();
        _harness.Resolver.Gate = gate.Task;
        var replay = await ReplayWithAsync(HealerTwitch, TankTwitchUntimed);

        replay.SelectFootageCommand.Execute(replay.Footage.Items[1]);
        replay.Footage.Selected.ShouldNotBeNull().Pov.ShouldBe("Healer1");
        gate.SetResult();
        await replay.FootageTask;

        replay.Footage.IsResolving.ShouldBeFalse();
        replay.Footage.ShowsVideo.ShouldBeTrue();
    }

    [Fact]
    public async Task A_cancelled_open_takes_its_resolving_ring_with_it()
    {
        _harness.Resolver.Gate = new TaskCompletionSource().Task;
        var replay = await ReplayWithAsync(HealerTwitch);

        replay.Dispose();
        await replay.FootageTask;

        replay.Footage.IsResolving.ShouldBeFalse();
    }

    [Fact]
    public async Task A_stream_address_never_reaches_the_log()
    {
        await ReplayWithAsync(HealerTwitch);

        var records = _harness.FootageLogger.Collector.GetSnapshot();
        records.ShouldContain(record => record.Level == LogLevel.Information && record.Message.Contains(HealerVideo));
        records.ShouldNotContain(record => record.Message.Contains("SECRET") || record.Message.Contains("index-dvr"));
    }
}
