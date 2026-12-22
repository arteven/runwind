using Microsoft.Extensions.Logging.Abstractions;
using Runwind.Core.Recording;
using Runwind.Core.Tools;
using Runwind.Core.WarcraftLogs;
using Runwind.Testing;
using Runwind.ViewModels.Recording;
using Shouldly;

namespace Runwind.ViewModels.Tests;

// The video and audio lines of Settings → Recording, over the real settings session, the tools session and an in-memory settings store.
public class VideoAudioSettingsTests
{
    private readonly Harness _harness;
    private readonly VideoAudioSettingsViewModel _settings;

    public VideoAudioSettingsTests()
    {
        var session = new WarcraftLogsSession(new InMemoryWarcraftLogsAuthSource(TimeProvider.System), new InMemoryCredentialsStore(), TimeProvider.System, NullLogger<WarcraftLogsSession>.Instance);
        _harness = new Harness(session);
        _settings = _harness.NewSettings(session).VideoAudio;
    }

    private Task CheckToolsAsync() => _harness.ToolSession.CheckAllAsync(TestContext.Current.CancellationToken);

    [Fact]
    public void A_fresh_install_shows_the_defaults()
    {
        (_settings.Resolution.Label, _settings.FrameRate.Label, _settings.Codec.Label, _settings.Quality.Label, _settings.Sound.Label, _settings.Microphone)
            .ShouldBe(("Native", "60 fps", "H.264", "High", "Everything you hear", false));
    }

    [Fact]
    public void Each_line_offers_what_the_spec_lists()
    {
        _settings.Resolutions.Select(choice => choice.Label).ShouldBe(["Native", "1440p", "1080p", "720p"]);
        _settings.FrameRates.Select(choice => choice.Label).ShouldBe(["30 fps", "60 fps"]);
        _settings.Qualities.Select(choice => choice.Label).ShouldBe(["Medium", "High", "Very high", "Ultra"]);
        _settings.Sounds.Select(choice => choice.Label).ShouldBe(["Everything you hear", "World of Warcraft only"]);
    }

    [Fact]
    public async Task A_choice_applies_at_once_and_is_saved()
    {
        _settings.Resolution = _settings.Resolutions[2];
        await _settings.SaveTask;
        _settings.FrameRate = _settings.FrameRates[0];
        await _settings.SaveTask;
        _settings.Quality = _settings.Qualities[3];
        await _settings.SaveTask;
        _settings.Sound = _settings.Sounds[1];
        await _settings.SaveTask;
        _settings.Microphone = true;
        await _settings.SaveTask;

        _harness.RecorderSettings.Format.ShouldBe(new CaptureFormat(CaptureResolution.P1080, 30, VideoCodec.H264, CaptureQuality.Ultra, SoundSource.WorldOfWarcraft, Microphone: true));
        _harness.RecorderSettingsStore.Saved.Microphone.ShouldBe(true);
        _settings.SaveError.ShouldBeNull();
    }

    [Fact]
    public async Task A_dropdown_clearing_its_selection_changes_nothing()
    {
        _settings.Resolution = null!;
        await _settings.SaveTask;

        _harness.RecorderSettings.Format.ShouldBe(new CaptureFormat());
        _harness.RecorderSettingsStore.Writes.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_change_that_cannot_be_saved_says_so_and_still_applies()
    {
        _harness.RecorderSettingsStore.SaveFailure = new IOException("disk");

        _settings.Quality = _settings.Qualities[0];
        await _settings.SaveTask;

        _settings.ShowsSaveError.ShouldBeTrue();
        _settings.SaveError.ShouldBe(SettingsViewModel.CouldNotSave);
        _settings.Quality.Label.ShouldBe("Medium");
    }

    [Fact]
    public async Task The_codecs_offered_are_those_the_GPU_encodes_per_info()
    {
        _harness.GpuScreenRecorder.Installed = new ToolState.Found("/usr/bin/gpu-screen-recorder", "6.1.7")
        {
            RecorderInfo = new GpuScreenRecorderInfo(RecorderCodecs.H264 | RecorderCodecs.Hevc, RecorderCaptureOptions.Portal),
        };
        await CheckToolsAsync();

        _settings.Codecs.Select(choice => choice.Label).ShouldBe(["H.264", "HEVC"]);
        _settings.CodecEnabled.ShouldBeTrue();
        _settings.CodecTooltip.ShouldBeNull();
    }

    [Fact]
    public async Task With_all_three_encodable_all_three_are_offered_and_the_choice_is_kept()
    {
        await CheckToolsAsync();

        _settings.Codecs.Select(choice => choice.Label).ShouldBe(["H.264", "HEVC", "AV1"]);

        _settings.Codec = _settings.Codecs[2];
        await _settings.SaveTask;

        _harness.RecorderSettings.Format.Codec.ShouldBe(VideoCodec.Av1);
        _settings.Codec.Label.ShouldBe("AV1");
    }

    [Fact]
    public async Task Without_gpu_screen_recorder_Codec_shows_H264_disabled_with_a_tooltip()
    {
        _harness.GpuScreenRecorder.Installed = new ToolState.Missing("gpu-screen-recorder is not on PATH.");
        await CheckToolsAsync();

        _settings.Codecs.Select(choice => choice.Label).ShouldBe(["H.264"]);
        _settings.Codec.Label.ShouldBe("H.264");
        _settings.CodecEnabled.ShouldBeFalse();
        _settings.CodecTooltip.ShouldBe("Needs gpu-screen-recorder");
    }

    [Fact]
    public async Task A_saved_codec_the_GPU_no_longer_offers_shows_H264_and_is_kept_for_when_it_does()
    {
        await _harness.RecorderSettings.SetFormatAsync(new CaptureFormat(Codec: VideoCodec.Av1), CancellationToken.None);
        _harness.GpuScreenRecorder.Installed = new ToolState.Found("/usr/bin/gpu-screen-recorder", "6.1.7")
        {
            RecorderInfo = new GpuScreenRecorderInfo(RecorderCodecs.H264, RecorderCaptureOptions.Portal),
        };
        await CheckToolsAsync();

        _settings.Codec.Label.ShouldBe("H.264");
        _harness.RecorderSettings.Format.Codec.ShouldBe(VideoCodec.Av1);
    }

    [Fact]
    public async Task Changing_the_settings_or_the_tools_tells_the_screen()
    {
        var changed = new List<string?>();
        _settings.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        await _harness.RecorderSettings.SetFormatAsync(new CaptureFormat(FrameRate: 30), CancellationToken.None);
        await CheckToolsAsync();

        changed.ShouldContain(nameof(VideoAudioSettingsViewModel.FrameRate));
        changed.ShouldContain(nameof(VideoAudioSettingsViewModel.Codecs));
        changed.ShouldContain(nameof(VideoAudioSettingsViewModel.CodecEnabled));
    }

    [Fact]
    public void The_lines_under_the_settings_are_the_ones_the_spec_words()
    {
        VideoAudioSettingsViewModel.AppliesFromNextKey.ShouldBe("Applies from the next key");
        VideoAudioSettingsViewModel.BackgroundSilenceHint.ShouldContain("Sound in Background");
    }
}
