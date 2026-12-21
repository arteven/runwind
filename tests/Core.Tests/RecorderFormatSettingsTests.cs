using Microsoft.Extensions.Logging.Testing;
using Runwind.Core.Locations;
using Runwind.Core.Recording;
using Runwind.Core.Settings;
using Runwind.Testing;
using Shouldly;

namespace Runwind.Core.Tests;

// The video and audio settings in the recorder settings: their defaults, what is kept, and what a bad file means.
public class RecorderFormatSettingsTests
{
    private static readonly AppLocations Locations = AppLocations.Resolve(isWindows: false, _ => null, "/home/ada");
    private readonly InMemoryRecorderSettingsStore _store = new();
    private readonly FakeLogger<RecorderSettingsSession> _logger = new();

    private RecorderSettingsSession NewSession() => new(_store, Locations, _logger);

    [Fact]
    public async Task A_fresh_install_records_native_at_60_fps_in_H264_at_High_with_everything_you_hear_and_no_microphone()
    {
        var session = NewSession();
        await session.LoadAsync(CancellationToken.None);

        session.Format.ShouldBe(new CaptureFormat(CaptureResolution.Native, 60, VideoCodec.H264, CaptureQuality.High, SoundSource.Everything, Microphone: false));
    }

    [Fact]
    public async Task A_changed_format_is_saved_and_a_new_session_over_the_same_store_has_it_back()
    {
        var session = NewSession();
        await session.LoadAsync(CancellationToken.None);
        var format = new CaptureFormat(CaptureResolution.P1080, 30, VideoCodec.Hevc, CaptureQuality.Ultra, SoundSource.WorldOfWarcraft, Microphone: true);

        (await session.SetFormatAsync(format, CancellationToken.None)).ShouldBeTrue();

        session.Format.ShouldBe(format);
        var restarted = NewSession();
        await restarted.LoadAsync(CancellationToken.None);
        restarted.Format.ShouldBe(format);
    }

    [Fact]
    public async Task A_setting_back_at_its_default_is_not_kept_in_the_file()
    {
        var session = NewSession();
        await session.LoadAsync(CancellationToken.None);
        await session.SetFormatAsync(new CaptureFormat(Codec: VideoCodec.Av1, Microphone: true), CancellationToken.None);

        await session.SetFormatAsync(new CaptureFormat(), CancellationToken.None);

        _store.Saved.ShouldBe(new RecorderSettings());
    }

    [Fact]
    public async Task Changing_it_tells_the_listeners_and_an_unchanged_format_does_not()
    {
        var session = NewSession();
        await session.LoadAsync(CancellationToken.None);
        var changes = 0;
        session.Changed += (_, _) => changes++;

        await session.SetFormatAsync(new CaptureFormat(), CancellationToken.None);
        await session.SetFormatAsync(new CaptureFormat(Quality: CaptureQuality.VeryHigh), CancellationToken.None);

        changes.ShouldBe(1);
    }

    [Fact]
    public async Task A_format_that_cannot_be_written_still_applies_and_says_so()
    {
        var session = NewSession();
        await session.LoadAsync(CancellationToken.None);
        _store.SaveFailure = new IOException("disk");

        (await session.SetFormatAsync(new CaptureFormat(FrameRate: 30), CancellationToken.None)).ShouldBeFalse();

        session.Format.FrameRate.ShouldBe(30);
    }

    [Fact]
    public async Task A_name_or_a_frame_rate_the_app_does_not_know_is_the_default_and_the_rest_is_kept()
    {
        _store.Saved = new RecorderSettings(Resolution: "8k", FrameRate: 144, Codec: "av1", Quality: "ultra", SoundFrom: "voice", Microphone: true);
        var session = NewSession();

        await session.LoadAsync(CancellationToken.None);

        session.Format.ShouldBe(new CaptureFormat(CaptureResolution.Native, 60, VideoCodec.Av1, CaptureQuality.Ultra, SoundSource.Everything, Microphone: true));
        _logger.Collector.GetSnapshot().Count(record => record.Level == Microsoft.Extensions.Logging.LogLevel.Warning).ShouldBe(3);
    }

    [Fact]
    public void The_settings_JSON_names_each_video_and_audio_setting()
    {
        var settings = new RecorderSettings(Resolution: "P720", FrameRate: 30, Codec: "Hevc", Quality: "VeryHigh", SoundFrom: "WorldOfWarcraft", Microphone: true);

        RecorderSettings.TryParse(settings.ToJson()).ShouldBe(settings);
        System.Text.Encoding.UTF8.GetString(settings.ToJson()).ShouldContain("\"soundFrom\": \"WorldOfWarcraft\"");
    }
}
