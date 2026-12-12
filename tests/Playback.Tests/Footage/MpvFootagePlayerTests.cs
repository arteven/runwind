using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Runwind.Core.Footage;
using Runwind.Core.Time;
using Runwind.Playback.Mpv;
using Shouldly;

namespace Runwind.Playback.Tests.Footage;

internal static class TestClips
{
    internal static readonly string Clip30Fps = Path.Combine(AppContext.BaseDirectory, "fixtures", "footage", "clip-30fps-2s.mp4");
}

// The contract against real libmpv: it opens the small local clip, seeks exactly and steps a frame each way.
[Native]
public class MpvFootagePlayerContractTests : FootagePlayerContract
{
    protected override FootageSource Clip { get; } = new FootageSource.LocalFile(TestClips.Clip30Fps);

    protected override FootageSource Missing { get; } = new FootageSource.LocalFile(Path.Combine(AppContext.BaseDirectory, "no-such-clip.mp4"));

    protected override IFootagePlayer CreatePlayer() =>
        new MpvFootagePlayer(new MpvPlayerOptions(Output: MpvVideoOutput.None), new FakeLogger<MpvFootagePlayer>(), TimeProvider.System);
}

public class MpvFootagePlayerTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static readonly FootageSource Clip = new FootageSource.LocalFile(TestClips.Clip30Fps);

    // The player pinned to a libmpv that is not there, as on a machine without it.
    private static MpvFootagePlayer PlayerWithoutLibmpv(FakeLogger<MpvFootagePlayer> logger) =>
        new(new MpvPlayerOptions(LibraryPath: "/no/such/place/libmpv.so.2", SearchUsualNames: false), logger, TimeProvider.System);

    [Fact]
    public async Task Without_libmpv_every_command_reports_it_as_a_result_and_nothing_throws()
    {
        await using var player = PlayerWithoutLibmpv(new FakeLogger<MpvFootagePlayer>());

        var open = await player.OpenAsync(Clip, Cancel);

        open.ShouldBeOfType<FootagePlayerResult.PlayerUnavailable>().Reason.ShouldContain("libmpv was not found");
        (await player.PlayAsync(Cancel)).ShouldBeOfType<FootagePlayerResult.PlayerUnavailable>();
        (await player.SeekAsync(new FootageTime(100), Cancel)).ShouldBeOfType<FootagePlayerResult.PlayerUnavailable>();
        (await player.StepForwardAsync(Cancel)).ShouldBeOfType<FootagePlayerResult.PlayerUnavailable>();
        player.Position.ShouldBe(new FootageTime(0));
        player.Duration.ShouldBeNull();
    }

    [Fact]
    public async Task Without_libmpv_a_surface_asks_for_a_render_context_and_is_told_there_is_none()
    {
        await using var player = PlayerWithoutLibmpv(new FakeLogger<MpvFootagePlayer>());

        player.CreateSoftwareRenderContext().ShouldBeOfType<RenderContextResult.Unavailable>();
        player.CreateOpenGlRenderContext(_ => 0, x11Display: 0, glRenderer: null).ShouldBeOfType<RenderContextResult.Unavailable>();
    }

    [Fact]
    public async Task Without_libmpv_the_player_logs_a_warning_and_not_an_error()
    {
        var logger = new FakeLogger<MpvFootagePlayer>();
        await using var player = PlayerWithoutLibmpv(logger);

        await player.OpenAsync(Clip, Cancel);

        logger.Collector.GetSnapshot().ShouldContain(record => record.Level == LogLevel.Warning && record.Message.Contains("libmpv is unavailable"));
        logger.Collector.GetSnapshot().ShouldNotContain(record => record.Level >= LogLevel.Error);
    }

    [Fact]
    public async Task A_player_that_was_shut_down_says_so()
    {
        var player = PlayerWithoutLibmpv(new FakeLogger<MpvFootagePlayer>());
        await player.DisposeAsync();

        (await player.OpenAsync(Clip, Cancel)).ShouldBeOfType<FootagePlayerResult.PlayerUnavailable>();
    }

    [Fact]
    [Native]
    public async Task Mpv_warnings_and_errors_reach_the_log_without_the_signed_part_of_a_stream_address()
    {
        var logger = new FakeLogger<MpvFootagePlayer>();
        await using var player = new MpvFootagePlayer(new MpvPlayerOptions(Output: MpvVideoOutput.None), logger, TimeProvider.System);

        // Nothing listens on port 9, so mpv fails to open it and says so in the log.
        var result = await player.OpenAsync(new FootageSource.Stream(new Uri("http://127.0.0.1:9/video.m3u8?sig=SECRET-TOKEN")), Cancel);

        result.ShouldBeOfType<FootagePlayerResult.Failed>();
        var records = logger.Collector.GetSnapshot();
        records.ShouldContain(record => record.Message.StartsWith("mpv ", StringComparison.Ordinal) && record.Level >= LogLevel.Warning);
        records.ShouldNotContain(record => record.Message.Contains("SECRET-TOKEN") || record.Message.Contains("video.m3u8"));
    }

    [Fact]
    [Native]
    public async Task A_second_clip_replaces_the_first()
    {
        await using var player = new MpvFootagePlayer(new MpvPlayerOptions(Output: MpvVideoOutput.None), new FakeLogger<MpvFootagePlayer>(), TimeProvider.System);

        await player.OpenAsync(Clip, Cancel);
        await player.SeekAsync(new FootageTime(1000), Cancel);
        var reopened = await player.OpenAsync(Clip, Cancel);

        reopened.ShouldBe(new FootagePlayerResult.Done(new FootageTime(0)));
    }
}
