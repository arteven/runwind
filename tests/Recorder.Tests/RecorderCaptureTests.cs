using System.Text;
using Microsoft.Extensions.Logging;
using Runwind.Core.CombatLog;
using Runwind.Core.Footage;
using Runwind.Core.Library;
using Runwind.Core.Recording;
using Runwind.Core.Runs;
using Runwind.Core.Time;
using Runwind.Testing;
using Shouldly;

namespace Runwind.Recorder.Tests;

// The main seam with capture on: the real Recorder and Core over a scripted log tailer, capture engine, game process watcher and trimmer.
public class RecorderCaptureTests
{
    [Fact]
    public async Task The_cut_Voidscar_Arena_ends_as_one_Timed_Run_with_Recorded_Footage_in_Sync_from_the_clocks()
    {
        await using var harness = await RecorderHarness.StartedWithCaptureAsync();
        var lines = RecorderHarness.LinesOf(FixtureRuns.Voidscar);

        await harness.PlayAsync(lines);
        harness.Time.Advance(TimeSpan.FromSeconds(8)); // the tail after the end line
        await RecorderHarness.UntilAsync(() => harness.Library.Runs.Count == 1, "the Timed Run");

        var run = harness.Library.Runs.ShouldHaveSingleItem();
        run.Summary.Outcome.ShouldBe(new Outcome.Timed());
        run.Video.ShouldBeOfType<VideoState.Recorded>();
        var footage = run.Footage.ShouldHaveSingleItem();
        footage.Locator.ShouldBe(new FootageLocator.Local(run.Id.Value + ".mp4"));

        // The recording began on the start line and its first frame came 100 ms later: the start stamp is 100 ms before the video's first frame.
        var sync = footage.Sync.ShouldNotBeNull();
        sync.Origin.ShouldBe(SyncOrigin.Recorded);
        sync.Anchor.ShouldBe(new Anchor(new FootageTime(-100), LogTime.Zero));
        harness.Capture.Begun.ShouldHaveSingleItem().Run.ShouldBe(run.Id);
        harness.Capture.Ended.ShouldBe([run.Id]);
        harness.Trimmer.Trims.ShouldBeEmpty("a key that ended is not cut: the tail after its end line is the end of the video");
    }

    [Fact]
    public async Task Murder_Row_ends_Abandoned_with_its_video_trimmed_to_the_exit_plus_10_seconds()
    {
        await using var harness = await RecorderHarness.StartedWithCaptureAsync();
        var lines = RecorderHarness.LinesOf(FixtureRuns.MurderRow);

        await harness.PlayAsync(lines);
        harness.Time.Advance(TimeSpan.FromMinutes(2) + TimeSpan.FromSeconds(2));
        await RecorderHarness.UntilAsync(() => harness.Library.Runs.Count == 1, "the Abandoned Run");

        var run = harness.Library.Runs.ShouldHaveSingleItem();
        run.Summary.Outcome.ShouldBeOfType<Outcome.Abandoned>();
        run.Video.ShouldBeOfType<VideoState.Recorded>();
        var exit = CombatLogLine.Parse(lines[^1]).ShouldNotBeNull().Time;
        var firstFrame = harness.Capture.Begun.Single().At + harness.Capture.FirstFrameDelay;
        var (file, keep) = harness.Trimmer.Trims.ShouldHaveSingleItem();
        file.ShouldEndWith(run.Id.Value + ".mp4");
        keep.ShouldBe(FootageTime.FromSeconds((exit + TimeSpan.FromSeconds(10) - firstFrame).TotalSeconds));
        var sync = run.Footage.ShouldHaveSingleItem().Sync.ShouldNotBeNull();
        sync.Origin.ShouldBe(SyncOrigin.Recorded);
        sync.Anchor.ShouldBe(new Anchor(new FootageTime(-100), LogTime.Zero));
    }

    [Fact]
    public async Task A_video_that_ends_before_the_trim_point_is_left_as_it_is()
    {
        await using var harness = await RecorderHarness.StartedWithCaptureAsync();
        harness.Trimmer.Duration = FootageTime.FromSeconds(30);

        await harness.PlayAsync(RecorderHarness.LinesOf(FixtureRuns.MurderRow));
        harness.Time.Advance(TimeSpan.FromMinutes(2) + TimeSpan.FromSeconds(2));
        await RecorderHarness.UntilAsync(() => harness.Library.Runs.Count == 1, "the Run");

        harness.Trimmer.Trims.ShouldBeEmpty();
        harness.Library.Runs.Single().Video.ShouldBeOfType<VideoState.Recorded>();
    }

    [Fact]
    public async Task A_trim_that_fails_keeps_the_whole_video_and_the_Run()
    {
        await using var harness = await RecorderHarness.StartedWithCaptureAsync();
        harness.Trimmer.FailTrim = "ffmpeg exited with code 1";

        await harness.PlayAsync(RecorderHarness.LinesOf(FixtureRuns.MurderRow));
        harness.Time.Advance(TimeSpan.FromMinutes(2) + TimeSpan.FromSeconds(2));
        await RecorderHarness.UntilAsync(() => harness.Library.Runs.Count == 1, "the Run");

        var run = harness.Library.Runs.Single();
        run.Video.ShouldBeOfType<VideoState.Recorded>();
        run.Footage.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task A_video_step_that_throws_still_keeps_the_Run_with_no_video()
    {
        await using var harness = await RecorderHarness.StartedWithCaptureAsync();
        harness.Trimmer.ThrowOnTrim = new IOException("the file is locked");

        await harness.PlayAsync(RecorderHarness.LinesOf(FixtureRuns.MurderRow));
        harness.Time.Advance(TimeSpan.FromMinutes(2) + TimeSpan.FromSeconds(2));
        await RecorderHarness.UntilAsync(() => harness.Library.Runs.Count == 1, "the Run");

        var run = harness.Library.Runs.Single();
        run.Summary.Outcome.ShouldBeOfType<Outcome.Abandoned>();
        run.Video.ShouldBeOfType<VideoState.NoVideo>();
        run.Footage.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_log_that_goes_silent_cuts_the_video_at_its_last_line()
    {
        await using var harness = await RecorderHarness.StartedWithCaptureAsync();
        var lines = RecorderHarness.LinesOf(FixtureRuns.Voidscar).Take(3000).ToArray();

        await harness.PlayAsync(lines);
        harness.Time.Advance(TimeSpan.FromMinutes(11));
        await RecorderHarness.UntilAsync(() => harness.Library.Runs.Count == 1, "the Run");

        var last = CombatLogLine.Parse(lines[^1]).ShouldNotBeNull().Time;
        var firstFrame = harness.Capture.Begun.Single().At + harness.Capture.FirstFrameDelay;
        harness.Trimmer.Trims.ShouldHaveSingleItem().Keep.ShouldBe(FootageTime.FromSeconds((last - firstFrame).TotalSeconds));
        harness.Library.Runs.Single().Summary.Outcome.ShouldBe(new Outcome.Unknown(UnknownReason.LogWentSilent));
    }

    [Fact]
    public async Task The_game_closing_mid_key_ends_it_as_Unknown_with_the_video_Recorded_and_the_engine_stopped()
    {
        await using var harness = await RecorderHarness.StartedWithCaptureAsync();
        await harness.PlayAsync(RecorderHarness.LinesOf(FixtureRuns.Voidscar).Take(3000).ToArray());
        harness.Recorder.Current.ShouldBeOfType<RecorderStatus.Recording>();

        harness.Capture.EndedEarly = "gpu-screen-recorder ended during the key (exit code 0)"; // the window went, so it did too
        await harness.Watcher.GoAwayAsync();
        await RecorderHarness.UntilAsync(() => harness.Library.Runs.Count == 1, "the Run");

        var run = harness.Library.Runs.Single();
        run.Summary.Outcome.ShouldBe(new Outcome.Unknown(UnknownReason.GameClosed));
        run.Video.ShouldBeOfType<VideoState.Recorded>("the game going away is how the video ends");
        harness.Capture.IsRunning.ShouldBeFalse();
        harness.Capture.StopCalls.ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task Capture_ending_by_itself_mid_key_leaves_a_Partial_video()
    {
        await using var harness = await RecorderHarness.StartedWithCaptureAsync();
        harness.Trimmer.Duration = FootageTime.FromSeconds(20); // the video stops well before the key does
        await harness.PlayAsync(RecorderHarness.LinesOf(FixtureRuns.Voidscar).Take(3000).ToArray());

        harness.Capture.Crash();
        harness.Capture.EndedEarly = "gpu-screen-recorder ended during the key (exit code 139)";
        harness.Time.Advance(TimeSpan.FromMinutes(11));
        await RecorderHarness.UntilAsync(() => harness.Library.Runs.Count == 1, "the Run");

        var run = harness.Library.Runs.Single();
        run.Video.ShouldBe(new VideoState.Partial(FootageTime.FromSeconds(20), "gpu-screen-recorder ended during the key (exit code 139)"));
        run.Footage.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task A_key_that_starts_while_the_picker_is_waiting_is_a_Run_with_no_video_and_a_reason()
    {
        var harness = await RecorderHarness.StartedAsync(new Core.Settings.RecorderSettings(AutoRecord: true, WowLogsFolder: RecorderHarness.LogsFolder));
        await using var _ = harness;
        harness.Tools.Found[Core.Tools.Tool.GpuScreenRecorder] = "/usr/bin/gpu-screen-recorder";
        harness.Capture.PickerGate = new TaskCompletionSource();
        await harness.Watcher.AppearAsync();
        await RecorderHarness.UntilAsync(() => harness.Capture.Started.Count == 1, "the engine to be asked to start");

        await harness.PlayAsync(RecorderHarness.LinesOf(FixtureRuns.Voidscar));
        harness.Time.Advance(TimeSpan.FromSeconds(8));
        await RecorderHarness.UntilAsync(() => harness.Library.Runs.Count == 1, "the Run");

        var run = harness.Library.Runs.Single();
        run.Video.ShouldBe(new VideoState.NoVideo("Capture was not running"));
        run.Footage.ShouldBeEmpty();
        harness.Capture.Begun.ShouldBeEmpty();
        run.Summary.Outcome.ShouldBe(new Outcome.Timed());
    }

    [Fact]
    public async Task Capture_starts_when_the_missing_tool_is_found_while_the_game_runs()
    {
        var harness = await RecorderHarness.StartedAsync();
        await using var _ = harness;
        await harness.Watcher.AppearAsync();
        await RecorderHarness.UntilAsync(() => harness.Log.Collector.GetSnapshot().Any(record => record.Message.Contains("gpu-screen-recorder was not found")), "capture to find no tool");
        harness.Capture.IsRunning.ShouldBeFalse();

        harness.Tools.Find(Core.Tools.Tool.GpuScreenRecorder, "/usr/bin/gpu-screen-recorder");

        await RecorderHarness.UntilAsync(() => harness.Capture.IsRunning, "capture to run");
    }

    [Fact]
    public async Task A_tool_found_after_the_game_has_closed_does_not_start_capture()
    {
        var harness = await RecorderHarness.StartedAsync();
        await using var _ = harness;
        await harness.Watcher.AppearAsync();
        await RecorderHarness.UntilAsync(() => harness.Log.Collector.GetSnapshot().Any(record => record.Message.Contains("gpu-screen-recorder was not found")), "capture to find no tool");
        await harness.Watcher.GoAwayAsync();

        harness.Tools.Find(Core.Tools.Tool.GpuScreenRecorder, "/usr/bin/gpu-screen-recorder");
        await Task.Delay(200, TestContext.Current.CancellationToken);

        harness.Capture.Started.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_start_the_engine_could_not_make_leaves_a_Run_with_no_video()
    {
        await using var harness = await RecorderHarness.StartedWithCaptureAsync();
        harness.Capture.RefuseRecording = "gpu-screen-recorder refused: busy";

        await harness.PlayAsync(RecorderHarness.LinesOf(FixtureRuns.Voidscar));
        harness.Time.Advance(TimeSpan.FromSeconds(8));
        await RecorderHarness.UntilAsync(() => harness.Library.Runs.Count == 1, "the Run");

        harness.Library.Runs.Single().Video.ShouldBe(new VideoState.NoVideo("gpu-screen-recorder refused: busy"));
    }

    [Fact]
    public async Task A_recording_whose_file_is_lost_is_a_Run_with_no_video_and_the_error_is_logged()
    {
        await using var harness = await RecorderHarness.StartedWithCaptureAsync();
        harness.Capture.LoseRecording = "The recording's file can't be found";

        await harness.PlayAsync(RecorderHarness.LinesOf(FixtureRuns.Voidscar));
        harness.Time.Advance(TimeSpan.FromSeconds(8));
        await RecorderHarness.UntilAsync(() => harness.Library.Runs.Count == 1, "the Run");

        harness.Library.Runs.Single().Video.ShouldBe(new VideoState.NoVideo("The recording's file can't be found"));
        harness.Log.Collector.GetSnapshot().ShouldContain(record => record.Level == LogLevel.Error);
    }

    [Fact]
    public async Task A_capture_engine_whose_first_frame_time_comes_only_at_the_end_still_gives_the_Sync()
    {
        await using var harness = await RecorderHarness.StartedWithCaptureAsync();
        harness.Capture.FirstFrameKnownAtStart = false;

        await harness.PlayAsync(RecorderHarness.LinesOf(FixtureRuns.Voidscar));
        harness.Time.Advance(TimeSpan.FromSeconds(8));
        await RecorderHarness.UntilAsync(() => harness.Library.Runs.Count == 1, "the Run");

        harness.Library.Runs.Single().Footage.Single().Sync.ShouldNotBeNull().Anchor.Footage.ShouldBe(new FootageTime(-100));
    }

    [Fact]
    public async Task An_engine_that_never_tells_its_first_frame_gives_Footage_with_no_Sync()
    {
        await using var harness = await RecorderHarness.StartedWithCaptureAsync();
        harness.Capture.FirstFrameKnown = false;

        await harness.PlayAsync(RecorderHarness.LinesOf(FixtureRuns.Voidscar));
        harness.Time.Advance(TimeSpan.FromSeconds(8));
        await RecorderHarness.UntilAsync(() => harness.Library.Runs.Count == 1, "the Run");

        var footage = harness.Library.Runs.Single().Footage.ShouldHaveSingleItem();
        footage.Sync.ShouldBeNull();
        harness.Trimmer.Trims.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_sidecar_is_written_at_the_start_line_and_removed_once_the_Run_exists()
    {
        await using var harness = await RecorderHarness.StartedWithCaptureAsync();
        var lines = RecorderHarness.LinesOf(FixtureRuns.Voidscar);

        await harness.PlayAsync(lines.Take(50).ToArray());
        await RecorderHarness.UntilAsync(() => harness.Recordings.Files.Count == 1, "the sidecar");

        var ((folder, name), bytes) = harness.Recordings.Files.Single();
        var run = harness.Capture.Begun.Single().Run;
        folder.ShouldBe(harness.Settings.RecordingsFolder);
        name.ShouldBe(run.Value + ".recording.json");
        var sidecar = RecordingSidecar.Decode(bytes, Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance).ShouldNotBeNull();
        sidecar.RunId.ShouldBe(run.Value);
        sidecar.LogFile.ShouldBe(RecorderHarness.LogFile);
        sidecar.StartOffset.ShouldBe(Encoding.UTF8.GetByteCount(lines[0] + "\n"));
        sidecar.CapturePid.ShouldBe(ScriptedCaptureEngine.ProcessId);
        sidecar.VideoFile.ShouldBe(ScriptedCaptureEngine.WrittenAs(run));
        sidecar.StartedAt.ShouldBe(harness.Capture.Begun.Single().At);
        sidecar.VideoClockMark.ShouldBe((harness.Capture.Begun.Single().At + harness.Capture.FirstFrameDelay - DateTimeOffset.UnixEpoch).Ticks / 10);

        await harness.PlayAsync(lines.Skip(50).ToArray(), openFile: false);
        harness.Time.Advance(TimeSpan.FromSeconds(8));
        await RecorderHarness.UntilAsync(() => harness.Library.Runs.Count == 1, "the Run");
        await RecorderHarness.UntilAsync(() => harness.Recordings.Files.Count == 0, "the sidecar to go");
    }

    [Fact]
    public async Task The_engine_starts_when_the_game_appears_and_stops_when_it_goes_with_Runwinds_own_token_file()
    {
        await using var harness = await RecorderHarness.StartedAsync();
        harness.Tools.Found[Core.Tools.Tool.GpuScreenRecorder] = "/usr/bin/gpu-screen-recorder";
        harness.Capture.Started.ShouldBeEmpty("it doesn't start before the game does");

        await harness.Watcher.AppearAsync();
        await RecorderHarness.UntilAsync(() => harness.Capture.IsRunning, "the engine to run");
        var settings = harness.Capture.Started.ShouldHaveSingleItem();
        settings.Program.ShouldBe("/usr/bin/gpu-screen-recorder");
        settings.RecordingsFolder.ShouldBe(harness.Settings.RecordingsFolder);
        settings.TokenFile.ShouldBe(harness.TokenFile);

        await harness.Watcher.GoAwayAsync();
        await RecorderHarness.UntilAsync(() => !harness.Capture.IsRunning, "the engine to stop");
    }

    [Fact]
    public async Task Turning_Auto_record_off_stops_the_engine()
    {
        await using var harness = await RecorderHarness.StartedWithCaptureAsync();

        await harness.Settings.SetAutoRecordAsync(false, TestContext.Current.CancellationToken);

        await RecorderHarness.UntilAsync(() => !harness.Capture.IsRunning, "the engine to stop");
    }

    [Fact]
    public async Task Without_gpu_screen_recorder_a_key_is_recorded_as_the_log_only()
    {
        await using var harness = await RecorderHarness.StartedAsync();
        await harness.Watcher.AppearAsync();

        await harness.PlayAsync(RecorderHarness.LinesOf(FixtureRuns.Voidscar));
        harness.Time.Advance(TimeSpan.FromSeconds(8));
        await RecorderHarness.UntilAsync(() => harness.Library.Runs.Count == 1, "the Run");

        harness.Library.Runs.Single().Video.ShouldBe(new VideoState.NoVideo("Log only"));
        harness.Capture.Started.ShouldBeEmpty();
    }

    [Fact]
    public async Task Choosing_the_window_again_deletes_the_token_file_and_starts_capture_of_the_running_game_again()
    {
        await using var harness = await RecorderHarness.StartedWithCaptureAsync();
        harness.SaveToken();
        harness.Recorder.HasChosenWindow.ShouldBeTrue();

        await harness.Recorder.ChooseWindowAgainAsync(TestContext.Current.CancellationToken);

        File.Exists(harness.TokenFile).ShouldBeFalse();
        harness.Recorder.HasChosenWindow.ShouldBeFalse();
        harness.Capture.StopCalls.ShouldBe(1);
        await RecorderHarness.UntilAsync(() => harness.Capture.Started.Count == 2 && harness.Capture.IsRunning, "capture to start again");
    }

    [Fact]
    public async Task Choosing_the_window_again_before_any_token_was_saved_still_starts_capture_again()
    {
        await using var harness = await RecorderHarness.StartedWithCaptureAsync();
        var captureFolder = Path.GetDirectoryName(harness.TokenFile)!;
        if (Directory.Exists(captureFolder)) // the data folder is shared by the tests, so an earlier one may have made it
            Directory.Delete(captureFolder, recursive: true); // nothing has made the capture folder yet

        await harness.Recorder.ChooseWindowAgainAsync(TestContext.Current.CancellationToken);

        harness.Capture.StopCalls.ShouldBe(1);
        await RecorderHarness.UntilAsync(() => harness.Capture.Started.Count == 2 && harness.Capture.IsRunning, "capture to start again");
    }

    [Fact]
    public async Task Choosing_the_window_again_with_no_game_running_only_deletes_the_token_file()
    {
        await using var harness = await RecorderHarness.StartedAsync();
        harness.SaveToken();

        await harness.Recorder.ChooseWindowAgainAsync(TestContext.Current.CancellationToken);

        File.Exists(harness.TokenFile).ShouldBeFalse();
        harness.Capture.Started.ShouldBeEmpty();
    }

    [Fact]
    public async Task Choosing_the_window_again_while_a_key_records_deletes_the_token_and_leaves_the_recording_alone()
    {
        await using var harness = await RecorderHarness.StartedWithCaptureAsync();
        harness.SaveToken();
        var lines = RecorderHarness.LinesOf(FixtureRuns.Voidscar);
        await harness.PlayAsync(lines.Take(50).ToArray());
        await RecorderHarness.UntilAsync(() => harness.Capture.Begun.Count == 1, "the recording to begin");

        await harness.Recorder.ChooseWindowAgainAsync(TestContext.Current.CancellationToken);

        File.Exists(harness.TokenFile).ShouldBeFalse();
        harness.Capture.StopCalls.ShouldBe(0);
        harness.Capture.IsRunning.ShouldBeTrue();
    }

    [Fact]
    public async Task Trying_again_after_a_declined_picker_starts_capture_of_the_running_game_again()
    {
        var harness = await RecorderHarness.StartedAsync();
        await using var _ = harness;
        harness.Tools.Found[Core.Tools.Tool.GpuScreenRecorder] = "/usr/bin/gpu-screen-recorder";
        harness.Capture.PickerGate = new TaskCompletionSource();
        harness.Capture.StartResult = new CaptureStart.Failed("gpu-screen-recorder ended before it captured a frame (exit code 60)");
        await harness.Watcher.AppearAsync();
        await RecorderHarness.UntilAsync(() => harness.Capture.Started.Count == 1, "the engine to be asked to start");
        harness.Capture.PickerGate.SetResult();
        await RecorderHarness.UntilAsync(() => harness.Capture.State == CaptureState.Declined, "the picker to be declined");
        harness.Capture.PickerGate = null;
        harness.Capture.StartResult = new CaptureStart.Running(ScriptedCaptureEngine.ProcessId);

        await harness.Recorder.TryAgainAsync(TestContext.Current.CancellationToken);

        await RecorderHarness.UntilAsync(() => harness.Capture.Started.Count == 2 && harness.Capture.IsRunning, "capture to start again");
        harness.Capture.State.ShouldBe(CaptureState.Running);
    }
}
