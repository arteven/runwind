using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Runwind.Core.Footage;
using Runwind.Core.Time;
using Runwind.Playback.Mpv;
using Shouldly;

namespace Runwind.Playback.Tests.Footage;

// A stream that stops being served part way, as when its signed address expires. mpv takes that for the
// end of the video; the player has to tell the two apart and say the Footage failed.
[Native]
public class MpvDeadStreamTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private readonly FakeLogger<MpvFootagePlayer> _logger = new();
    private readonly TaskCompletionSource<string> _failed = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private MpvFootagePlayer Player()
    {
        var player = new MpvFootagePlayer(new MpvPlayerOptions(Output: MpvVideoOutput.None), _logger, TimeProvider.System);
        player.FootageFailed += (_, args) => _failed.TrySetResult(args.Reason);
        return player;
    }

    private static FootageSource.Remote StreamFrom(ExpiringStreamServer server) => new(server.Address, "2100000001");

    private Task<string> Failure => _failed.Task.WaitAsync(TimeSpan.FromSeconds(20), Cancel);

    [Fact]
    public async Task Playing_into_what_is_no_longer_served_fails_the_Footage_where_it_got_to()
    {
        await using var server = new ExpiringStreamServer(served: 1);
        await using var player = Player();
        (await player.OpenAsync(StreamFrom(server), Cancel)).ShouldBeOfType<FootagePlayerResult.Done>();

        await player.PlayAsync(Cancel);

        (await Failure).ShouldContain("stopped before its end");
        player.IsPlaying.ShouldBeFalse();
        player.Position.Milliseconds.ShouldBeLessThan(1900);
        (await player.PlayAsync(Cancel)).ShouldBeOfType<FootagePlayerResult.NoFootage>();
        _logger.Collector.GetSnapshot().ShouldContain(record => record.Level == LogLevel.Warning && record.Message.Contains("Footage failed while open"));
        _logger.Collector.GetSnapshot().ShouldNotContain(record => record.Message.Contains("SECRET-TOKEN") || record.Message.Contains("index.m3u8"));
    }

    [Fact]
    public async Task A_seek_into_what_is_no_longer_served_fails_and_the_position_does_not_jump_to_the_end()
    {
        await using var server = new ExpiringStreamServer(served: 1);
        await using var player = Player();
        await player.OpenAsync(StreamFrom(server), Cancel);

        var seek = await player.SeekAsync(new FootageTime(3500), Cancel);

        seek.ShouldBeOfType<FootagePlayerResult.Failed>().Reason.ShouldContain("stopped before its end");
        (await Failure).ShouldContain("stopped before its end");
        player.Position.Milliseconds.ShouldBeLessThan(1900);
        player.IsPlaying.ShouldBeFalse();
    }

    [Fact]
    public async Task A_stream_that_plays_out_ends_on_its_last_frame_and_has_not_failed()
    {
        await using var server = new ExpiringStreamServer(served: 4);
        await using var player = Player();
        await player.OpenAsync(StreamFrom(server), Cancel);
        await player.SeekAsync(new FootageTime(3500), Cancel);

        await player.PlayAsync(Cancel);
        for (var i = 0; i < 500 && player.IsPlaying; i++)
        {
            await Task.Delay(20, Cancel);
        }

        player.IsPlaying.ShouldBeFalse();
        player.Position.Milliseconds.ShouldBeGreaterThan(3900);
        _failed.Task.IsCompleted.ShouldBeFalse();
        (await player.SeekAsync(new FootageTime(500), Cancel)).ShouldBe(new FootagePlayerResult.Done(new FootageTime(500)));
    }
}
