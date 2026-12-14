using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Runwind.Core.Footage;
using Runwind.Core.Time;
using Runwind.Core.Tools;
using Runwind.Playback.Mpv;
using Shouldly;

namespace Runwind.Playback.Tests.Footage;

// Alone: libmpv hands ffmpeg's messages to one player in the process, whoever's they are, so the refusals these
// bring about would turn up in the log of another test's player.
[CollectionDefinition(nameof(MpvDeadStreamTests), DisableParallelization = true)]
public sealed class MpvDeadStreamCollection;

// A stream that stops being served part way, as when its signed address expires. mpv takes that for the
// end of the video; the player has to tell the two apart and say the Footage failed.
[Native]
[Collection(nameof(MpvDeadStreamTests))]
public class MpvDeadStreamTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private readonly FakeLogger<MpvFootagePlayer> _logger = new();
    private readonly TaskCompletionSource<string> _failed = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private MpvFootagePlayer Player()
    {
        var player = new MpvFootagePlayer(new MpvPlayerOptions(Output: MpvVideoOutput.None), NoToolPrograms.Instance, _logger, TimeProvider.System);
        player.FootageFailed += (_, args) => _failed.TrySetResult(args.Reason);
        return player;
    }

    private static FootageSource.Remote StreamFrom(ExpiringStreamServer server) => new(server.Address, "2100000001");

    private Task<string> Failure => _failed.Task.WaitAsync(TimeSpan.FromSeconds(20), Cancel);

    // Until mpv has stopped reading: it has then had every refusal and made of them what it will.
    private static async Task FetchedAllItCanAsync(MpvFootagePlayer player)
    {
        for (var i = 0; i < 1000 && player.ReadProperty("demuxer-cache-idle") != "yes"; i++)
        {
            await Task.Delay(20, Cancel);
        }

        player.ReadProperty("demuxer-cache-idle").ShouldBe("yes");
    }

    [Fact]
    public async Task Playing_into_what_is_no_longer_served_fails_the_Footage_where_it_got_to()
    {
        await using var server = new ExpiringStreamServer(served: 1);
        await using var player = Player();
        (await player.OpenAsync(StreamFrom(server), Cancel)).ShouldBeOfType<FootagePlayerResult.Done>();

        await player.PlayAsync(Cancel);

        (await Failure).ShouldContain("stopped before its end");
        player.IsPlaying.ShouldBeFalse();
        player.Position.Milliseconds.ShouldBeLessThan(2500);
        (await player.PlayAsync(Cancel)).ShouldBeOfType<FootagePlayerResult.NoFootage>();
        _logger.Collector.GetSnapshot().ShouldContain(record => record.Level == LogLevel.Warning && record.Message.Contains("Footage failed while open"));
        _logger.Collector.GetSnapshot().ShouldNotContain(record => record.Message.Contains("SECRET-TOKEN") || record.Message.Contains("index.m3u8"));
    }

    // mpv meets a seek past what it has in two ways, by whether it is still fetching when the seek comes.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_seek_into_what_is_no_longer_served_fails_and_the_position_does_not_jump_to_the_end(bool stillFetching)
    {
        await using var server = new ExpiringStreamServer(served: 1, holdLastRefusal: true);
        await using var player = Player();
        await player.OpenAsync(StreamFrom(server), Cancel);
        if (!stillFetching)
        {
            server.Refuse();
            await FetchedAllItCanAsync(player);
        }

        player.ReadProperty("demuxer-cache-idle").ShouldBe(stillFetching ? "no" : "yes");

        // mpv has the seek by the time this returns, so a refusal still held reaches it after.
        var seek = player.SeekAsync(new FootageTime(5000), Cancel);
        server.Refuse();

        (await seek).ShouldBeOfType<FootagePlayerResult.Failed>().Reason.ShouldContain("stopped before its end");
        (await Failure).ShouldContain("stopped before its end");
        player.Position.Milliseconds.ShouldBeLessThan(7900);
        player.IsPlaying.ShouldBeFalse();
    }

    [Fact]
    public async Task The_video_opened_after_one_that_died_playing_is_paused()
    {
        await using var dead = new ExpiringStreamServer(served: 1);
        await using var whole = new ExpiringStreamServer(served: 4);
        await using var player = Player();
        await player.OpenAsync(StreamFrom(dead), Cancel);
        await player.PlayAsync(Cancel);
        await Failure;

        (await player.OpenAsync(StreamFrom(whole), Cancel)).ShouldBeOfType<FootagePlayerResult.Done>();
        await player.SeekAsync(new FootageTime(1000), Cancel);

        player.IsPlaying.ShouldBeFalse();
    }

    [Fact]
    public async Task A_stream_that_plays_out_ends_on_its_last_frame_and_has_not_failed()
    {
        await using var server = new ExpiringStreamServer(served: 4);
        await using var player = Player();
        await player.OpenAsync(StreamFrom(server), Cancel);
        await player.SeekAsync(new FootageTime(7500), Cancel);

        await player.PlayAsync(Cancel);
        for (var i = 0; i < 500 && player.IsPlaying; i++)
        {
            await Task.Delay(20, Cancel);
        }

        player.IsPlaying.ShouldBeFalse();
        player.Position.Milliseconds.ShouldBeGreaterThan(7900);
        _failed.Task.IsCompleted.ShouldBeFalse();
        (await player.SeekAsync(new FootageTime(500), Cancel)).ShouldBe(new FootagePlayerResult.Done(new FootageTime(500)));
    }
}
