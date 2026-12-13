using System.Globalization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Runwind.Core.Footage;
using Runwind.Core.Tools;
using Runwind.Core.Time;
using Runwind.Playback.Mpv;
using Shouldly;

namespace Runwind.Playback.Tests.Footage;

internal static class TestFootage
{
    internal static readonly string Sample30Fps = Path.Combine(AppContext.BaseDirectory, "fixtures", "footage", "clip-30fps-2s.mp4");
}

// The contract against real libmpv: it opens the small local sample Footage, seeks exactly and steps a frame each way.
[Native]
public class MpvFootagePlayerContractTests : FootagePlayerContract
{
    protected override FootageSource Sample { get; } = new FootageSource.LocalFile(TestFootage.Sample30Fps);

    protected override FootageSource Missing { get; } = new FootageSource.LocalFile(Path.Combine(AppContext.BaseDirectory, "no-such-clip.mp4"));

    protected override IFootagePlayer CreatePlayer() =>
        new MpvFootagePlayer(new MpvPlayerOptions(Output: MpvVideoOutput.None), NoToolPrograms.Instance, new FakeLogger<MpvFootagePlayer>(), TimeProvider.System);
}

public class MpvFootagePlayerTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static readonly FootageSource Sample = new FootageSource.LocalFile(TestFootage.Sample30Fps);

    // The player pinned to a libmpv that is not there, as on a machine without it.
    private static MpvFootagePlayer PlayerWithoutLibmpv(FakeLogger<MpvFootagePlayer> logger) =>
        new(new MpvPlayerOptions(LibraryPath: "/no/such/place/libmpv.so.2", SearchUsualNames: false), NoToolPrograms.Instance, logger, TimeProvider.System);

    [Fact]
    public async Task Without_libmpv_every_command_reports_it_as_a_result_and_nothing_throws()
    {
        await using var player = PlayerWithoutLibmpv(new FakeLogger<MpvFootagePlayer>());

        var open = await player.OpenAsync(Sample, Cancel);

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

        await player.OpenAsync(Sample, Cancel);

        logger.Collector.GetSnapshot().ShouldContain(record => record.Level == LogLevel.Warning && record.Message.Contains("libmpv is unavailable"));
        logger.Collector.GetSnapshot().ShouldNotContain(record => record.Level >= LogLevel.Error);
    }

    [Fact]
    public async Task A_player_that_was_shut_down_says_so()
    {
        var player = PlayerWithoutLibmpv(new FakeLogger<MpvFootagePlayer>());
        await player.DisposeAsync();

        (await player.OpenAsync(Sample, Cancel)).ShouldBeOfType<FootagePlayerResult.PlayerUnavailable>();
    }

    [Fact]
    [Native]
    public async Task Mpv_warnings_and_errors_reach_the_log_without_the_signed_part_of_a_stream_address()
    {
        var logger = new FakeLogger<MpvFootagePlayer>();
        await using var player = new MpvFootagePlayer(new MpvPlayerOptions(Output: MpvVideoOutput.None), NoToolPrograms.Instance, logger, TimeProvider.System);

        // Nothing listens on port 9, so mpv fails to open it and says so in the log.
        var result = await player.OpenAsync(new FootageSource.Remote(new Uri("http://127.0.0.1:9/video.m3u8?sig=SECRET-TOKEN"), "2100000001"), Cancel);

        result.ShouldBeOfType<FootagePlayerResult.Failed>();
        // mpv hands out its log messages after its other events, so they can trail the failed open.
        static bool FromMpv(FakeLogRecord record) => record.Message.StartsWith("mpv ", StringComparison.Ordinal) && record.Level >= LogLevel.Warning;
        for (var i = 0; i < 100 && !logger.Collector.GetSnapshot().Any(FromMpv); i++)
        {
            await Task.Delay(20, Cancel);
        }

        var records = logger.Collector.GetSnapshot();
        records.Any(FromMpv).ShouldBeTrue();
        records.ShouldNotContain(record => record.Message.Contains("SECRET-TOKEN") || record.Message.Contains("video.m3u8"));
    }

    // Footage whose sound is served apart from its picture, as YouTube's is: here, two local files by address.
    private static FootageSource.Remote PictureWith(Uri audio) => new(new Uri(TestFootage.Sample30Fps), "abcDEF12345", audio);

    [Fact]
    [Native]
    public async Task Sound_served_apart_plays_with_the_picture_and_stays_off_the_next_Footage()
    {
        using var sound = SilentSound.Create();
        await using var player = new MpvFootagePlayer(new MpvPlayerOptions(Output: MpvVideoOutput.None), NoToolPrograms.Instance, new FakeLogger<MpvFootagePlayer>(), TimeProvider.System);

        var opened = await player.OpenAsync(PictureWith(sound.Address), Cancel);

        opened.ShouldBe(new FootagePlayerResult.Done(new FootageTime(0)));
        player.ReadProperty("current-tracks/audio/external").ShouldBe("yes");
        (await player.SeekAsync(new FootageTime(1000), Cancel)).ShouldBe(new FootagePlayerResult.Done(new FootageTime(1000)));

        // The clip on its own has no sound: none is left over from the last one.
        (await player.OpenAsync(Sample, Cancel)).ShouldBeOfType<FootagePlayerResult.Done>();
        player.ReadProperty("current-tracks/audio/external").ShouldBeNull();
    }

    [Fact]
    [Native]
    public async Task Sound_that_cannot_be_loaded_fails_the_open_rather_than_playing_without_it()
    {
        var logger = new FakeLogger<MpvFootagePlayer>();
        await using var player = new MpvFootagePlayer(new MpvPlayerOptions(Output: MpvVideoOutput.None), NoToolPrograms.Instance, logger, TimeProvider.System);

        // Nothing listens on port 9.
        var result = await player.OpenAsync(PictureWith(new Uri("http://127.0.0.1:9/sound.webm?sig=SECRET-TOKEN")), Cancel);

        result.ShouldBe(new FootagePlayerResult.Failed("The sound could not be loaded."));
        (await player.PlayAsync(Cancel)).ShouldBeOfType<FootagePlayerResult.NoFootage>();
        logger.Collector.GetSnapshot().ShouldNotContain(record => record.Message.Contains("SECRET-TOKEN") || record.Message.Contains("sound.webm"));
    }

    // A second of silence in a WAV file of its own, gone when disposed.
    private sealed class SilentSound : IDisposable
    {
        private readonly string _path = Path.Combine(Path.GetTempPath(), $"runwind-silence-{Guid.NewGuid():N}.wav");

        public Uri Address => new(_path);

        public static SilentSound Create()
        {
            const int rate = 8000;
            var sound = new SilentSound();
            using var file = new BinaryWriter(File.Create(sound._path));
            file.Write("RIFF"u8);
            file.Write(36 + (rate * 2));
            file.Write("WAVEfmt "u8);
            file.Write(16);
            file.Write((short)1);
            file.Write((short)1);
            file.Write(rate);
            file.Write(rate * 2);
            file.Write((short)2);
            file.Write((short)16);
            file.Write("data"u8);
            file.Write(rate * 2);
            file.Write(new byte[rate * 2]);
            return sound;
        }

        public void Dispose() => File.Delete(_path);
    }

    [Fact]
    [Native]
    public async Task A_speed_set_is_mpv_s_speed_and_holds_for_the_next_Footage()
    {
        await using var player = new MpvFootagePlayer(new MpvPlayerOptions(Output: MpvVideoOutput.None), NoToolPrograms.Instance, new FakeLogger<MpvFootagePlayer>(), TimeProvider.System);
        await player.OpenAsync(Sample, Cancel);

        await player.SetSpeedAsync(PlaybackSpeed.FromRate(2).ShouldNotBeNull(), Cancel);
        await player.OpenAsync(Sample, Cancel);

        double.Parse(player.ReadProperty("speed").ShouldNotBeNull(), CultureInfo.InvariantCulture).ShouldBe(2);
    }

    [Fact]
    [Native]
    public async Task A_second_Footage_replaces_the_first()
    {
        await using var player = new MpvFootagePlayer(new MpvPlayerOptions(Output: MpvVideoOutput.None), NoToolPrograms.Instance, new FakeLogger<MpvFootagePlayer>(), TimeProvider.System);

        await player.OpenAsync(Sample, Cancel);
        await player.SeekAsync(new FootageTime(1000), Cancel);
        var reopened = await player.OpenAsync(Sample, Cancel);

        reopened.ShouldBe(new FootagePlayerResult.Done(new FootageTime(0)));
    }

    [Fact]
    [Native]
    public async Task A_subscriber_that_throws_is_logged_and_does_not_stop_the_player()
    {
        var logger = new FakeLogger<MpvFootagePlayer>();
        await using var player = new MpvFootagePlayer(new MpvPlayerOptions(Output: MpvVideoOutput.None), NoToolPrograms.Instance, logger, TimeProvider.System);
        player.StateChanged += (_, _) => throw new InvalidOperationException("subscriber bug");

        // mpv reports the duration on its own thread, which raises StateChanged there.
        await player.OpenAsync(Sample, Cancel);
        await player.PlayAsync(Cancel);
        var seek = await player.SeekAsync(new FootageTime(500), Cancel);

        seek.ShouldBeOfType<FootagePlayerResult.Done>();
        logger.Collector.GetSnapshot().ShouldContain(record => record.Level == LogLevel.Error && record.Exception is InvalidOperationException);
    }

    [Fact]
    [Native]
    public async Task Disposing_while_commands_are_running_ends_every_command_in_a_result()
    {
        for (var attempt = 0; attempt < 20; attempt++)
        {
            var player = new MpvFootagePlayer(new MpvPlayerOptions(Output: MpvVideoOutput.None), NoToolPrograms.Instance, new FakeLogger<MpvFootagePlayer>(), TimeProvider.System);
            await player.OpenAsync(Sample, Cancel);

            var commands = new[]
            {
                player.SeekAsync(new FootageTime(1000), Cancel),
                player.StepForwardAsync(Cancel),
                player.PlayAsync(Cancel),
                player.SeekAsync(new FootageTime(200), Cancel),
            };
            await player.DisposeAsync();

            foreach (var command in commands)
            {
                (await command).ShouldNotBeNull();
            }

            (await player.SeekAsync(new FootageTime(0), Cancel)).ShouldBeOfType<FootagePlayerResult.PlayerUnavailable>();
        }
    }

    [Fact]
    [Native]
    public async Task A_player_disposed_before_its_video_surface_stays_up_and_says_so()
    {
        var logger = new FakeLogger<MpvFootagePlayer>();
        var player = new MpvFootagePlayer(new MpvPlayerOptions(Output: MpvVideoOutput.Surface), NoToolPrograms.Instance, logger, TimeProvider.System);
        var context = player.CreateSoftwareRenderContext().ShouldBeOfType<RenderContextResult.Created>().Context;

        await player.DisposeAsync();
        logger.Collector.GetSnapshot().ShouldContain(record => record.Level == LogLevel.Error && record.Message.Contains("video surface still draws"));

        context.Dispose();
    }

    [Fact]
    [Native]
    public async Task A_player_disposed_after_its_video_surface_shuts_down_cleanly()
    {
        var logger = new FakeLogger<MpvFootagePlayer>();
        var player = new MpvFootagePlayer(new MpvPlayerOptions(Output: MpvVideoOutput.Surface), NoToolPrograms.Instance, logger, TimeProvider.System);
        var context = player.CreateSoftwareRenderContext().ShouldBeOfType<RenderContextResult.Created>().Context;

        context.Dispose();
        await player.DisposeAsync();

        logger.Collector.GetSnapshot().ShouldNotContain(record => record.Level >= LogLevel.Error);
    }

    [Fact]
    [Native]
    public async Task A_Footage_that_cannot_be_opened_is_logged_as_a_failed_action()
    {
        var logger = new FakeLogger<MpvFootagePlayer>();
        await using var player = new MpvFootagePlayer(new MpvPlayerOptions(Output: MpvVideoOutput.None), NoToolPrograms.Instance, logger, TimeProvider.System);

        await player.OpenAsync(new FootageSource.LocalFile(Path.Combine(AppContext.BaseDirectory, "no-such-clip.mp4")), Cancel);

        logger.Collector.GetSnapshot().ShouldContain(record => record.Level == LogLevel.Error && record.Message.Contains("Could not open Footage"));
    }

    [Fact]
    public void An_end_of_file_error_during_a_seek_fails_the_command_and_tells_the_app()
    {
        MpvFootagePlayer.RespondToEndFileError(MpvFootagePlayer.PendingKind.Seek, videoOutputFailed: false, surfaceGone: false)
            .ShouldBe(EndFileResponse.FailCommand | EndFileResponse.SignalFootageFailed);
    }

    [Fact]
    public void An_end_of_file_error_during_an_open_only_fails_the_open()
    {
        MpvFootagePlayer.RespondToEndFileError(MpvFootagePlayer.PendingKind.Open, videoOutputFailed: false, surfaceGone: false)
            .ShouldBe(EndFileResponse.FailCommand);
    }

    [Fact]
    public void A_video_output_failure_after_the_surface_left_is_not_the_Footage_failing()
    {
        MpvFootagePlayer.RespondToEndFileError(pending: null, videoOutputFailed: true, surfaceGone: true).ShouldBe(EndFileResponse.None);
        MpvFootagePlayer.RespondToEndFileError(pending: null, videoOutputFailed: true, surfaceGone: false).ShouldBe(EndFileResponse.SignalFootageFailed);
        MpvFootagePlayer.RespondToEndFileError(pending: null, videoOutputFailed: false, surfaceGone: true).ShouldBe(EndFileResponse.SignalFootageFailed);
    }
}
