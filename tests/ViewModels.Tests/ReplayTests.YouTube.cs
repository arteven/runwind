using Runwind.Core.Footage;
using Runwind.Core.Time;
using Runwind.Core.Tools;
using Runwind.Testing;
using Runwind.ViewModels.Replay;
using Shouldly;

namespace Runwind.ViewModels.Tests;

// Footage with no estimate of its Sync, as all YouTube Footage is: it opens in the Resync split,
// and the timeline follows once the first mark is made.
public partial class ReplayTests
{
    private const string YouTubeVideo = "abcDEF12345";

    private static readonly RaiderIoRunJson.Video HealerYouTube = new("youtube", YouTubeVideo, "Healer1");

    private async Task<ReplayViewModel> ReplayWithYouTubeAsync(params RaiderIoRunJson.Video[] videos)
    {
        Player.AddFootage(ScriptedFootageResolver.YouTubeStreamOf(YouTubeVideo), FootageTime.FromSeconds(3600));
        return await ReplayWithAsync(videos.Length == 0 ? [HealerYouTube] : videos);
    }

    [Fact]
    public async Task YouTube_Footage_opens_unlinked_in_the_Resync_split_with_only_the_two_marks()
    {
        var replay = await ReplayWithYouTubeAsync();

        _harness.Resolver.Resolved.ShouldBe([new FootageLocator.YouTube(YouTubeVideo)]);
        replay.Footage.Selected.ShouldNotBeNull().IsUnavailable.ShouldBeFalse();
        replay.Footage.ShowsVideo.ShouldBeTrue();
        replay.IsResyncing.ShouldBeTrue();
        var video = replay.Unlinked.ShouldNotBeNull();
        video.Position.ShouldBe(new FootageTime(0));
        video.IsPlaying.ShouldBeFalse();
        replay.Position.ShouldBe(LogTime.KeyStart);
        replay.IsPlaying.ShouldBeFalse();
        replay.ShowsUnlinked.ShouldBeTrue();
        replay.SyncStatus.ShouldNotBeNull().Title.ShouldBe("Unlinked");
        replay.SyncHereCommand.CanExecute(null).ShouldBeTrue();
        replay.KeyStartIsHereCommand.CanExecute(null).ShouldBeTrue();
        replay.CanRestoreSync.ShouldBeFalse();
        replay.RestorePreviousSyncCommand.CanExecute(null).ShouldBeFalse();
        replay.ResyncCommand.CanExecute(null).ShouldBeFalse();
    }

    [Fact]
    public async Task Key_start_is_here_makes_the_first_Sync_and_the_video_plays_in_it()
    {
        var replay = await ReplayWithYouTubeAsync();
        var video = replay.Unlinked.ShouldNotBeNull();
        video.SeekTo(new FootageTime(40_000));

        replay.KeyStartIsHereCommand.Execute(null);
        await replay.SyncSaveTask;

        replay.IsResyncing.ShouldBeFalse();
        replay.ShowsSetSync.ShouldBeTrue();
        replay.Position.ShouldBe(LogTime.CountdownOne);
        Player.Position.ShouldBe(new FootageTime(40_000));
        KeptSync(YouTubeVideo).Anchor.ShouldBe(new Anchor(new FootageTime(40_000), LogTime.CountdownOne));
        replay.TogglePlayCommand.Execute(null);
        Watch(TimeSpan.FromSeconds(5));
        replay.Position.ShouldBe(LogTime.CountdownOne + TimeSpan.FromSeconds(5));
        replay.ResyncCommand.CanExecute(null).ShouldBeTrue();
    }

    [Fact]
    public async Task The_first_Sync_is_still_the_Footages_after_a_restart()
    {
        var replay = await ReplayWithYouTubeAsync();
        replay.Unlinked!.SeekTo(new FootageTime(40_000));
        replay.KeyStartIsHereCommand.Execute(null);
        await replay.SyncSaveTask;
        var set = KeptSync(YouTubeVideo);
        replay.Dispose();

        var reopened = await ReopenAfterRestartAsync();

        reopened.IsResyncing.ShouldBeFalse();
        reopened.ShowsSetSync.ShouldBeTrue();
        // Key start is a second after the marked frame.
        Player.Position.ShouldBe(new FootageTime(41_000));
        KeptSync(YouTubeVideo).ShouldBe(set);
    }

    [Fact]
    public async Task Sync_here_makes_the_first_Sync_from_the_timeline_playhead()
    {
        var replay = await ReplayWithYouTubeAsync();
        replay.Unlinked!.SeekTo(new FootageTime(300_000));
        replay.Click(KeyStartPlus(120), row: null, lane: 0, TimeSpan.Zero);
        Player.Position.ShouldBe(new FootageTime(300_000));

        replay.SyncHereCommand.Execute(null);
        await replay.SyncSaveTask;

        replay.ShowsSetSync.ShouldBeTrue();
        KeptSync(YouTubeVideo).Anchor.ShouldBe(new Anchor(new FootageTime(300_000), KeyStartPlus(120)));
        replay.Click(KeyStartPlus(130), row: null, lane: 0, TimeSpan.Zero);
        Player.Position.ShouldBe(new FootageTime(310_000));
    }

    [Fact]
    public async Task While_the_stream_resolves_the_split_is_up_and_the_videos_play_waits_for_it()
    {
        var gate = new TaskCompletionSource();
        _harness.Resolver.Gate = gate.Task;
        var replay = await ReplayWithYouTubeAsync();

        replay.IsResyncing.ShouldBeTrue();
        replay.Footage.IsResolving.ShouldBeTrue();
        replay.SyncHereCommand.CanExecute(null).ShouldBeFalse();
        replay.KeyStartIsHereCommand.CanExecute(null).ShouldBeFalse();
        replay.TogglePlayCommand.Execute(null);

        gate.SetResult();
        await replay.FootageTask;

        Player.IsPlaying.ShouldBeTrue();
        replay.IsPlaying.ShouldBeFalse();
        replay.KeyStartIsHereCommand.CanExecute(null).ShouldBeTrue();
    }

    [Fact]
    public async Task Choosing_YouTube_Footage_while_playing_stops_both_and_leaves_the_playhead()
    {
        var replay = await ReplayWithYouTubeAsync(HealerTwitch, new RaiderIoRunJson.Video("youtube", YouTubeVideo, "Tank1"));
        replay.TogglePlayCommand.Execute(null);
        Watch(TimeSpan.FromSeconds(5));

        replay.SelectFootageCommand.Execute(replay.Footage.Items[1]);
        await replay.FootageTask;

        replay.IsResyncing.ShouldBeTrue();
        replay.IsPlaying.ShouldBeFalse();
        replay.Unlinked!.IsPlaying.ShouldBeFalse();
        replay.Position.ShouldBe(KeyStartPlus(5));
        replay.CanRestoreSync.ShouldBeFalse();

        replay.SelectFootageCommand.Execute(replay.Footage.Items[0]);
        await replay.FootageTask;

        replay.IsResyncing.ShouldBeFalse();
        replay.Unlinked.ShouldBeNull();
        replay.ShowsEstimatedSync.ShouldBeTrue();
        replay.Position.ShouldBe(KeyStartPlus(5));
    }

    // The healer has both: the one that plays in Sync at once is the better start.
    [Fact]
    public async Task Of_the_healers_Footage_the_one_with_a_Sync_is_chosen_first()
    {
        var replay = await ReplayWithYouTubeAsync(HealerYouTube, HealerTwitch);

        replay.Footage.Selected.ShouldNotBeNull().Platform.ShouldBe("Twitch");
        replay.IsResyncing.ShouldBeFalse();
    }

    [Fact]
    public async Task The_healers_YouTube_Footage_is_chosen_over_anothers_Twitch()
    {
        var replay = await ReplayWithYouTubeAsync(TankTwitch, HealerYouTube);

        replay.Footage.Selected.ShouldNotBeNull().Pov.ShouldBe("Healer1");
        replay.IsResyncing.ShouldBeTrue();
    }

    // Raider.IO leaves a start time out now and then: with no estimate it is marked by hand like YouTube.
    [Fact]
    public async Task Twitch_Footage_with_no_start_time_opens_in_the_Resync_split_too()
    {
        var replay = await ReplayWithAsync(new RaiderIoRunJson.Video("twitch", HealerVideo, "Healer1"));

        replay.IsResyncing.ShouldBeTrue();
        replay.Footage.Selected.ShouldNotBeNull().IsUnavailable.ShouldBeFalse();
        replay.KeyStartIsHereCommand.CanExecute(null).ShouldBeTrue();
    }

    [Theory]
    [InlineData("Deno", "Deno not found")]
    [InlineData("yt-dlp", "yt-dlp not found")]
    public async Task A_missing_tool_shows_on_the_Footage_and_the_timeline_carries_on_alone(string tool, string expected)
    {
        _harness.Resolver.Set(new FootageLocator.YouTube(YouTubeVideo), new FootageResolution.ToolMissing(new ToolProblem(tool == "Deno" ? Tool.Deno : Tool.YtDlp)));

        var replay = await ReplayWithYouTubeAsync();

        var footage = replay.Footage.Selected.ShouldNotBeNull();
        footage.Problem.ShouldBe(expected);
        replay.IsResyncing.ShouldBeFalse();
        replay.Unlinked.ShouldBeNull();
        replay.SyncStatus.ShouldBeNull();
        replay.Footage.ShowsVideo.ShouldBeFalse();
        replay.TogglePlayCommand.Execute(null);
        _harness.Time.Advance(TimeSpan.FromSeconds(2));
        replay.Position.ShouldBe(KeyStartPlus(2));
    }

    [Fact]
    public async Task A_video_that_stops_working_while_unlinked_leaves_the_timeline_alone()
    {
        var replay = await ReplayWithYouTubeAsync();

        _harness.Resolver.Set(new FootageLocator.YouTube(YouTubeVideo), new FootageResolution.Unavailable("the video is private"));

        Player.FailFootage("The video stopped");

        replay.IsResyncing.ShouldBeFalse();
        replay.SyncStatus.ShouldBeNull();
        replay.Footage.Selected.ShouldNotBeNull().Problem.ShouldBe("YouTube: the video is private");
    }

    [Fact]
    public async Task Leaving_the_split_without_a_mark_closes_the_video_and_saves_no_Sync()
    {
        var replay = await ReplayWithYouTubeAsync();

        replay.Dispose();

        (await Player.PlayAsync(Cancel)).ShouldBeOfType<FootagePlayerResult.NoFootage>();
        _harness.Store.Runs.Single().Footage.Single().Sync.ShouldBeNull();
    }

    [Fact]
    public async Task Without_a_Log_the_video_is_shown_still_and_the_split_comes_with_the_timeline()
    {
        Player.AddFootage(ScriptedFootageResolver.YouTubeStreamOf(YouTubeVideo), FootageTime.FromSeconds(3600));
        _harness.Know(RunAWith(HealerYouTube));
        var replay = await ReplayWithoutLogAsync();
        await replay.FootageTask;

        replay.IsAwaitingLog.ShouldBeTrue();
        replay.Footage.ShowsVideo.ShouldBeTrue();
        replay.IsResyncing.ShouldBeFalse();
        replay.SyncHereCommand.CanExecute(null).ShouldBeFalse();
        replay.KeyStartIsHereCommand.CanExecute(null).ShouldBeFalse();

        await AttachAsync(replay, _runALogLink);

        replay.IsResyncing.ShouldBeTrue();
        replay.ShowsUnlinked.ShouldBeTrue();
        replay.Position.ShouldBe(LogTime.KeyStart);
        replay.KeyStartIsHereCommand.CanExecute(null).ShouldBeTrue();
        // The video that was on stays: it is not resolved and opened again.
        _harness.Resolver.Resolved.Count.ShouldBe(1);
    }
}
