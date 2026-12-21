using Runwind.Core.Recording;
using Runwind.Core.Settings;
using Runwind.Core.Tools;
using Runwind.Testing;
using Shouldly;

namespace Runwind.Recorder.Tests;

// The main seam with the video and audio settings: what capture is started with, the fall back to H.264, and a change made mid-key.
public class RecorderFormatTests
{
    private static readonly GpuScreenRecorderInfo AllCodecs = new(RecorderCodecs.H264 | RecorderCodecs.Hevc | RecorderCodecs.Av1, RecorderCaptureOptions.Portal);

    private static readonly CaptureFormat Hevc1080 = new(CaptureResolution.P1080, 30, VideoCodec.Hevc, CaptureQuality.VeryHigh, SoundSource.WorldOfWarcraft, Microphone: true);

    private static Task<RecorderHarness> StartedAsync(CaptureFormat format, GpuScreenRecorderInfo? info, Action<RecorderHarness>? more = null) =>
        RecorderHarness.StartedWithCaptureAsync(harness =>
        {
            harness.Tools.RecorderInfo = info;
            harness.Settings.SetFormatAsync(format, CancellationToken.None).GetAwaiter().GetResult();
            more?.Invoke(harness);
        });

    [Fact]
    public async Task The_saved_settings_are_what_capture_is_started_with()
    {
        await using var harness = await StartedAsync(Hevc1080, AllCodecs);

        harness.Capture.Started.ShouldHaveSingleItem().Format.ShouldBe(Hevc1080);
        harness.Recorder.CodecFallbackFrom.ShouldBeNull();
    }

    [Fact]
    public async Task A_fresh_install_starts_capture_with_the_defaults()
    {
        await using var harness = await RecorderHarness.StartedWithCaptureAsync();

        harness.Capture.Started.ShouldHaveSingleItem().Format.ShouldBe(new CaptureFormat());
    }

    [Fact]
    public async Task A_codec_the_GPU_does_not_encode_is_never_tried_and_the_key_records_in_H264_with_a_warning()
    {
        await using var harness = await StartedAsync(new CaptureFormat(Codec: VideoCodec.Av1), new GpuScreenRecorderInfo(RecorderCodecs.H264 | RecorderCodecs.Hevc, RecorderCaptureOptions.Portal));

        var started = harness.Capture.Started.ShouldHaveSingleItem();
        started.Format.Codec.ShouldBe(VideoCodec.H264);
        harness.Recorder.CodecFallbackFrom.ShouldBe(VideoCodec.Av1);
    }

    [Fact]
    public async Task A_codec_that_was_offered_but_makes_the_engine_end_falls_back_to_H264_for_the_same_key_with_the_warning()
    {
        await using var harness = await StartedAsync(new CaptureFormat(Codec: VideoCodec.Hevc), AllCodecs, h => h.Capture.RejectedCodec = VideoCodec.Hevc);

        harness.Capture.Started.Select(settings => settings.Format.Codec).ShouldBe([VideoCodec.Hevc, VideoCodec.H264]);
        harness.Capture.IsRunning.ShouldBeTrue();
        harness.Recorder.CodecFallbackFrom.ShouldBe(VideoCodec.Hevc);

        await harness.PlayAsync(RecorderHarness.LinesOf(FixtureRuns.Voidscar).Take(3000).ToArray());
        harness.Capture.Begun.ShouldHaveSingleItem("the key is recorded, not lost over a codec");
    }

    [Fact]
    public async Task The_fallback_warning_ends_with_the_game_and_is_never_there_when_the_codec_works()
    {
        await using var harness = await StartedAsync(new CaptureFormat(Codec: VideoCodec.Hevc), AllCodecs, h => h.Capture.RejectedCodec = VideoCodec.Hevc);
        harness.Recorder.CodecFallbackFrom.ShouldBe(VideoCodec.Hevc);
        var changes = 0;
        harness.Recorder.Changed += (_, _) => changes++;

        await harness.Watcher.GoAwayAsync();
        await RecorderHarness.UntilAsync(() => harness.Recorder.CodecFallbackFrom is null, "the warning to go with the game");

        changes.ShouldBeGreaterThan(0);

        harness.Capture.RejectedCodec = null;
        await harness.Watcher.AppearAsync();
        await RecorderHarness.UntilAsync(() => harness.Capture.IsRunning, "capture to run again");
        harness.Capture.Started[^1].Format.Codec.ShouldBe(VideoCodec.Hevc);
        harness.Recorder.CodecFallbackFrom.ShouldBeNull();
    }

    [Fact]
    public async Task With_no_list_of_codecs_to_go_by_the_chosen_one_is_tried()
    {
        await using var harness = await StartedAsync(new CaptureFormat(Codec: VideoCodec.Av1), info: null);

        harness.Capture.Started.ShouldHaveSingleItem().Format.Codec.ShouldBe(VideoCodec.Av1);
        harness.Recorder.CodecFallbackFrom.ShouldBeNull();
    }

    [Fact]
    public async Task A_failure_that_is_not_the_engine_refusing_the_codec_is_not_tried_again_in_H264()
    {
        await using var harness = await RecorderHarness.StartedAsync(harness =>
        {
            harness.Tools.Found[Tool.GpuScreenRecorder] = "/usr/bin/gpu-screen-recorder";
            harness.Tools.RecorderInfo = AllCodecs;
            harness.Settings.SetFormatAsync(new CaptureFormat(Codec: VideoCodec.Hevc), CancellationToken.None).GetAwaiter().GetResult();
            harness.Capture.StartResult = new CaptureStart.Failed("no frame within 10 s");
        });

        await harness.Watcher.AppearAsync();
        // The automatic retry of a start that failed is the second ask: in the codec chosen, never in H.264.
        await RecorderHarness.UntilAsync(() => harness.Capture.Started.Count == 2, "the engine to be asked to start, and once more");
        await Task.Delay(200, TestContext.Current.CancellationToken);

        harness.Capture.Started.Count.ShouldBe(2);
        harness.Capture.Started.ShouldAllBe(settings => settings.Format.Codec == VideoCodec.Hevc);
        harness.Recorder.CodecFallbackFrom.ShouldBeNull();
    }

    [Fact]
    public async Task A_change_made_between_keys_starts_capture_again_with_it()
    {
        await using var harness = await RecorderHarness.StartedWithCaptureAsync();

        await harness.Settings.SetFormatAsync(new CaptureFormat(FrameRate: 30, Quality: CaptureQuality.Ultra), CancellationToken.None);
        harness.Time.Advance(TimeSpan.FromSeconds(1)); // the tick that lets the Recorder look
        await RecorderHarness.UntilAsync(() => harness.Capture.Started.Count == 2, "capture to start again");

        harness.Capture.StopCalls.ShouldBe(1, "the first engine was stopped");
        harness.Capture.Started[1].Format.ShouldBe(new CaptureFormat(FrameRate: 30, Quality: CaptureQuality.Ultra));
        await RecorderHarness.UntilAsync(() => harness.Capture.IsRunning, "the new engine to run");
    }

    [Fact]
    public async Task A_change_made_during_a_key_applies_from_the_next_one_and_never_interrupts_it()
    {
        await using var harness = await RecorderHarness.StartedWithCaptureAsync();
        var lines = RecorderHarness.LinesOf(FixtureRuns.Voidscar);
        await harness.PlayAsync(lines.Take(3000).ToArray());
        harness.Recorder.Current.ShouldBeOfType<RecorderStatus.Recording>();

        await harness.Settings.SetFormatAsync(new CaptureFormat(Resolution: CaptureResolution.P720), CancellationToken.None);
        harness.Time.Advance(TimeSpan.FromSeconds(1));
        await harness.PlayAsync(lines.Skip(3000).Take(500).ToArray(), openFile: false);

        harness.Capture.Started.ShouldHaveSingleItem("still the engine the key began with");
        harness.Capture.StopCalls.ShouldBe(0);

        await harness.PlayAsync(lines.Skip(3500).ToArray(), openFile: false);
        harness.Time.Advance(TimeSpan.FromSeconds(8)); // the tail after the end line
        await RecorderHarness.UntilAsync(() => harness.Library.Runs.Count == 1, "the Run");
        harness.Time.Advance(TimeSpan.FromSeconds(1));
        await RecorderHarness.UntilAsync(() => harness.Capture.Started.Count == 2, "capture to start again after the key");

        harness.Capture.Ended.ShouldHaveSingleItem("the key's video was finished before the engine was started again");
        harness.Capture.Started[1].Format.Resolution.ShouldBe(CaptureResolution.P720);
    }

    [Fact]
    public async Task A_new_recordings_folder_chosen_between_keys_starts_capture_again_into_it()
    {
        await using var harness = await RecorderHarness.StartedWithCaptureAsync();
        var first = harness.Capture.Started.ShouldHaveSingleItem().RecordingsFolder;

        await harness.Settings.SetRecordingsFolderAsync("/mnt/video", CancellationToken.None);
        harness.Time.Advance(TimeSpan.FromSeconds(1));
        await RecorderHarness.UntilAsync(() => harness.Capture.Started.Count == 2, "capture to start again");

        harness.Capture.Started[1].RecordingsFolder.ShouldBe("/mnt/video");
        harness.Capture.Started[1].RecordingsFolder.ShouldNotBe(first);
    }

    [Fact]
    public async Task A_new_recordings_folder_chosen_during_a_key_leaves_that_keys_files_in_the_folder_it_began_in()
    {
        await using var harness = await RecorderHarness.StartedWithCaptureAsync();
        var launchedInto = harness.Capture.Started.ShouldHaveSingleItem().RecordingsFolder;
        var lines = RecorderHarness.LinesOf(FixtureRuns.Voidscar);
        await harness.PlayAsync(lines.Take(3000).ToArray());
        await RecorderHarness.UntilAsync(() => harness.Recordings.Files.Keys.Any(file => file.Folder == launchedInto), "the sidecar");

        await harness.Settings.SetRecordingsFolderAsync("/mnt/video", CancellationToken.None);
        harness.Time.Advance(TimeSpan.FromSeconds(1));
        harness.Capture.Started.ShouldHaveSingleItem("the change waits for the key to end");
        await harness.PlayAsync(lines.Skip(3000).ToArray(), openFile: false);
        harness.Time.Advance(TimeSpan.FromSeconds(8));
        await RecorderHarness.UntilAsync(() => harness.Library.Runs.Count == 1, "the Run");

        harness.Recordings.Files.Keys.ShouldNotContain(file => file.Folder == launchedInto, "the sidecar was removed where it was written");
        harness.Recordings.Files.Keys.ShouldNotContain(file => file.Folder == "/mnt/video");
    }

    [Fact]
    public async Task A_change_that_leaves_the_settings_as_they_were_does_not_restart_capture()
    {
        await using var harness = await StartedAsync(Hevc1080, AllCodecs);

        await harness.Settings.SetFormatAsync(Hevc1080, CancellationToken.None);
        harness.Time.Advance(TimeSpan.FromSeconds(3));

        harness.Capture.Started.ShouldHaveSingleItem();
        harness.Capture.StopCalls.ShouldBe(0);
    }
}
