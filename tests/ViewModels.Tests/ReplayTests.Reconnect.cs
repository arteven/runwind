using Microsoft.Extensions.Logging;
using Runwind.Core.Footage;
using Runwind.Core.Time;
using Runwind.Core.Tools;
using Runwind.Testing;
using Runwind.ViewModels.Replay;
using Shouldly;

namespace Runwind.ViewModels.Tests;

// A stream that dies while it is on screen, as when its signed address expires: the Footage resolves and opens
// again, and the Replay goes on where it was.
public partial class ReplayTests
{
    private const string Dropped = "The video could not be played: the stream stopped before its end.";

    private static readonly FootageLocator HealersVideo = new FootageLocator.Twitch(HealerVideo);

    // Run A's Replay, 30 s into the healer's video and playing.
    private async Task<ReplayViewModel> WatchingAsync()
    {
        var replay = await ReplayWithAsync(HealerTwitch);
        replay.TogglePlayCommand.Execute(null);
        Watch(TimeSpan.FromSeconds(30));
        return replay;
    }

    // Holds every resolve from now on, until the task source is completed.
    private TaskCompletionSource HoldResolving()
    {
        var gate = new TaskCompletionSource();
        _harness.Resolver.Gate = gate.Task;
        return gate;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_stream_that_dies_resolves_again_and_resumes_where_it_was_playing_or_paused(bool playing)
    {
        var replay = await WatchingAsync();
        if (!playing)
        {
            replay.TogglePlayCommand.Execute(null);
        }

        var frame = Player.Position;

        Player.FailFootage(Dropped);
        await replay.FootageTask;

        _harness.Resolver.Resolved.ShouldBe([HealersVideo, HealersVideo]);
        Player.Position.ShouldBe(frame);
        Player.IsPlaying.ShouldBe(playing);
        replay.IsPlaying.ShouldBe(playing);
        replay.Position.ShouldBe(KeyStartPlus(30));
        replay.Footage.Selected.ShouldNotBeNull().IsUnavailable.ShouldBeFalse();
        replay.Footage.IsReconnecting.ShouldBeFalse();
        replay.CanStepFrames.ShouldBeTrue();
        replay.ResyncCommand.CanExecute(null).ShouldBeTrue();

        Watch(TimeSpan.FromSeconds(2));
        replay.Position.ShouldBe(KeyStartPlus(playing ? 32 : 30));
    }

    [Fact]
    public async Task While_reconnecting_the_picture_says_so_and_the_clock_is_frozen_with_play_still_asked_for()
    {
        var replay = await WatchingAsync();
        var gate = HoldResolving();

        Player.FailFootage(Dropped);
        _harness.Time.Advance(TimeSpan.FromSeconds(5));

        replay.Footage.IsReconnecting.ShouldBeTrue();
        replay.Footage.ShowsVideo.ShouldBeTrue();
        replay.Footage.ShowsRing.ShouldBeFalse();
        replay.IsPlaying.ShouldBeTrue();
        replay.Position.ShouldBe(KeyStartPlus(30));
        replay.ResyncCommand.CanExecute(null).ShouldBeFalse();
        replay.KeyStartIsHereCommand.CanExecute(null).ShouldBeFalse();

        gate.SetResult();
        await replay.FootageTask;

        replay.Footage.IsReconnecting.ShouldBeFalse();
    }

    [Fact]
    public async Task What_is_asked_of_the_Replay_while_it_reconnects_holds_once_the_video_is_back()
    {
        var replay = await WatchingAsync();
        var gate = HoldResolving();
        Player.FailFootage(Dropped);

        replay.TogglePlayCommand.Execute(null);
        replay.SeekTo(KeyStartPlus(90));
        gate.SetResult();
        await replay.FootageTask;

        replay.Position.ShouldBe(KeyStartPlus(90));
        replay.IsPlaying.ShouldBeFalse();
        Player.IsPlaying.ShouldBeFalse();
        Player.Position.ShouldBe(new FootageTime(HealerKeyStart.Milliseconds + 90_000));
    }

    [Fact]
    public async Task A_reconnect_that_fails_moves_to_other_Footage_that_can_play_paused_where_it_was()
    {
        var replay = await ReplayWithAsync(HealerTwitch, TankTwitch);
        replay.TogglePlayCommand.Execute(null);
        Watch(TimeSpan.FromSeconds(30));
        _harness.Resolver.Set(HealersVideo, new FootageResolution.Unavailable("the video was removed"));

        Player.FailFootage(Dropped);
        await replay.FootageTask;

        var footage = replay.Footage.Selected.ShouldNotBeNull();
        footage.Pov.ShouldBe("Tank1");
        footage.IsUnavailable.ShouldBeFalse();
        replay.Footage.Items[0].Problem.ShouldBe("Twitch: the video was removed");
        replay.Footage.ShowsVideo.ShouldBeTrue();
        replay.IsPlaying.ShouldBeFalse();
        Player.IsPlaying.ShouldBeFalse();
        replay.Position.ShouldBe(KeyStartPlus(30));
        replay.SyncStatus.ShouldNotBeNull();
    }

    [Fact]
    public async Task Footage_that_never_opens_moves_to_other_Footage_that_can_play()
    {
        // A stream the player is not told to know: the check finds the video there, and opening it fails.
        _harness.Resolver.Set(HealersVideo, new FootageResolution.Resolved(new Uri("https://stream.example.net/gone?sig=SECRET-SIGNATURE")));

        var replay = await ReplayWithAsync(HealerTwitch, TankTwitch);
        await replay.FootageTask;

        replay.Footage.Selected.ShouldNotBeNull().Pov.ShouldBe("Tank1");
        replay.Footage.Items[0].IsUnavailable.ShouldBeTrue();
        replay.Footage.ShowsVideo.ShouldBeTrue();
    }

    [Theory]
    [InlineData("resolve", "Twitch: the video was removed")]
    [InlineData("tool", "yt-dlp not found")]
    [InlineData("open", "Twitch: The video could not be played: loading failed")]
    public async Task A_reconnect_that_fails_leaves_the_Footage_unavailable_and_the_Replay_paused_where_it_was(string failing, string problem)
    {
        var replay = await WatchingAsync();
        _harness.Resolver.Set(HealersVideo, failing switch
        {
            "resolve" => new FootageResolution.Unavailable("the video was removed"),
            "tool" => new FootageResolution.ToolMissing(new ToolProblem(Tool.YtDlp)),
            // A stream the player is not told to know.
            _ => new FootageResolution.Resolved(new Uri("https://stream.example.net/gone?sig=SECRET-SIGNATURE")),
        });

        Player.FailFootage(Dropped);
        await replay.FootageTask;

        var footage = replay.Footage.Selected.ShouldNotBeNull();
        footage.Problem.ShouldBe(problem);
        footage.NeedsTool.ShouldBe(failing == "tool");
        replay.Footage.ShowsVideo.ShouldBeFalse();
        replay.Footage.IsReconnecting.ShouldBeFalse();
        replay.IsPlaying.ShouldBeFalse();
        replay.Position.ShouldBe(KeyStartPlus(30));
        replay.SyncStatus.ShouldBeNull();
        replay.CanStepFrames.ShouldBeFalse();

        // The timeline goes on alone.
        replay.TogglePlayCommand.Execute(null);
        _harness.Time.Advance(TimeSpan.FromSeconds(2));
        replay.Position.ShouldBe(KeyStartPlus(32));
    }

    [Fact]
    public async Task A_stream_that_dies_again_at_once_is_not_reconnected_again()
    {
        var replay = await WatchingAsync();
        Player.FailFootage(Dropped);
        await replay.FootageTask;
        Watch(TimeSpan.FromSeconds(5));

        Player.FailFootage(Dropped);
        await replay.FootageTask;

        _harness.Resolver.Resolved.Count.ShouldBe(2);
        replay.Footage.Selected.ShouldNotBeNull().Problem.ShouldNotBeNull().ShouldContain("stopped before its end");
        replay.IsPlaying.ShouldBeFalse();
        replay.Position.ShouldBe(KeyStartPlus(35));
    }

    [Fact]
    public async Task A_stream_that_dies_again_later_is_reconnected_again()
    {
        var replay = await WatchingAsync();
        Player.FailFootage(Dropped);
        await replay.FootageTask;
        Watch(TimeSpan.FromMinutes(1));

        Player.FailFootage(Dropped);
        await replay.FootageTask;

        _harness.Resolver.Resolved.Count.ShouldBe(3);
        replay.Footage.Selected.ShouldNotBeNull().IsUnavailable.ShouldBeFalse();
        replay.IsPlaying.ShouldBeTrue();
        replay.Position.ShouldBe(KeyStartPlus(90));
    }

    [Fact]
    public async Task Each_reconnect_and_how_it_went_is_logged_without_the_stream_address()
    {
        var replay = await WatchingAsync();
        Player.FailFootage(Dropped);
        await replay.FootageTask;
        Watch(TimeSpan.FromMinutes(1));
        _harness.Resolver.Set(HealersVideo, new FootageResolution.Unavailable("the video was removed"));

        Player.FailFootage(Dropped);
        await replay.FootageTask;

        var records = _harness.FootageLogger.Collector.GetSnapshot();
        records.Where(record => record.Message.StartsWith("Reconnect", StringComparison.Ordinal))
            .Select(record => (record.Level, record.Message))
            .ShouldBe(
            [
                (LogLevel.Information, $"Reconnecting Twitch Footage {HealerVideo}: {Dropped}"),
                (LogLevel.Information, $"Reconnected Twitch Footage {HealerVideo}"),
                (LogLevel.Information, $"Reconnecting Twitch Footage {HealerVideo}: {Dropped}"),
                (LogLevel.Warning, $"Reconnecting Twitch Footage {HealerVideo} failed: the video was removed"),
            ]);
        records.ShouldNotContain(record => record.Message.Contains("SECRET", StringComparison.Ordinal) || record.Message.Contains("example.net/", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_stream_address_in_why_a_video_is_given_up_on_is_neither_logged_nor_shown()
    {
        var replay = await WatchingAsync();
        Player.FailFootage(Dropped);
        await replay.FootageTask;

        Player.FailFootage("Lost https://stream.example.net/index.m3u8?sig=SECRET-SIGNATURE");
        await replay.FootageTask;

        replay.Footage.Selected.ShouldNotBeNull().Problem.ShouldBe("Twitch: Lost https://stream.example.net/…");
        _harness.ReplayLogger.Collector.GetSnapshot()
            .ShouldContain(record => record.Level == LogLevel.Warning && record.Message.EndsWith("Lost https://stream.example.net/…", StringComparison.Ordinal));
        _harness.ReplayLogger.Collector.GetSnapshot().ShouldNotContain(record => record.Message.Contains("SECRET", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Choosing_other_Footage_while_reconnecting_drops_the_reconnect()
    {
        KnowVideos(HealerVideo, TankVideo);
        _harness.Know(RunAWith(HealerTwitch, TankTwitch));
        var replay = await ReplayOfRunAAsync();
        var gate = HoldResolving();
        Player.FailFootage(Dropped);
        var reconnect = replay.FootageTask;

        _harness.Resolver.Gate = null;
        replay.SelectFootageCommand.Execute(replay.Footage.Items[1]);
        await replay.FootageTask;
        gate.SetResult();
        await reconnect;

        replay.Footage.IsReconnecting.ShouldBeFalse();
        replay.Footage.Selected.ShouldNotBeNull().Pov.ShouldBe("Tank1");
        replay.Footage.Items[0].IsUnavailable.ShouldBeFalse();
        Player.Duration.ShouldNotBeNull();
    }

    [Fact]
    public async Task Leaving_the_Replay_while_it_reconnects_drops_the_reconnect_and_closes_the_video()
    {
        var replay = await WatchingAsync();
        var gate = HoldResolving();
        Player.FailFootage(Dropped);

        replay.Dispose();
        gate.SetResult();
        await replay.FootageTask;

        (await Player.PlayAsync(Cancel)).ShouldBeOfType<FootagePlayerResult.NoFootage>();
        var records = _harness.FootageLogger.Collector.GetSnapshot();
        records.ShouldContain(record => record.Message == $"Reconnecting Twitch Footage {HealerVideo} was dropped");
        records.ShouldNotContain(record => record.Level >= LogLevel.Warning);
    }

    [Fact]
    public async Task A_video_that_dies_while_unlinked_comes_back_at_its_frame_and_the_timeline_is_left_as_it_is()
    {
        var replay = await ReplayWithAsync(HealerTwitch);
        replay.ResyncCommand.Execute(null);
        var video = replay.Unlinked.ShouldNotBeNull();
        video.SeekTo(FootageTime.FromSeconds(200));
        video.TogglePlayCommand.Execute(null);
        Watch(TimeSpan.FromSeconds(3));
        var (frame, playhead) = (video.Position, replay.Position);
        var gate = HoldResolving();

        Player.FailFootage(Dropped);

        replay.IsResyncing.ShouldBeTrue();
        replay.Footage.IsReconnecting.ShouldBeTrue();
        replay.Unlinked.ShouldNotBeNull().Position.ShouldBe(frame);
        replay.Unlinked.IsPlaying.ShouldBeTrue();
        replay.IsPlaying.ShouldBeFalse();
        replay.Position.ShouldBe(playhead);
        replay.SyncHereCommand.CanExecute(null).ShouldBeFalse();

        gate.SetResult();
        await replay.FootageTask;

        Player.Position.ShouldBe(frame);
        Player.IsPlaying.ShouldBeTrue();
        replay.Position.ShouldBe(playhead);
        replay.SyncHereCommand.CanExecute(null).ShouldBeTrue();

        replay.RestorePreviousSyncCommand.Execute(null);
        replay.IsResyncing.ShouldBeFalse();
        replay.Position.ShouldBe(playhead);
    }
}
