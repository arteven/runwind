using Runwind.Core.Library;
using Runwind.Core.Recording;
using Runwind.Testing;
using Shouldly;

namespace Runwind.Recorder.Tests;

// The main seam when capture doesn't start: the real Recorder over a scripted capture engine and an in-memory notifier. The engine's own
// 10 s limit and the lifting of it while the picker is expected are in GpuScreenRecorderEngineTests.
public class RecorderCaptureFailureTests
{
    private static readonly CaptureStart Fails = new CaptureStart.Failed("gpu-screen-recorder showed no frame within 10 s");

    // Capture that never starts, with the game running: both attempts made, then the failure.
    private static async Task<RecorderHarness> NeverStartingAsync()
    {
        var harness = await RecorderHarness.StartedAsync();
        harness.Tools.Found[Core.Tools.Tool.GpuScreenRecorder] = "/usr/bin/gpu-screen-recorder";
        harness.Capture.StartResult = Fails;
        await harness.Watcher.AppearAsync();
        await RecorderHarness.UntilAsync(() => harness.Recorder.CaptureFailure is not null, "the failure");
        return harness;
    }

    [Fact]
    public async Task Capture_that_never_starts_is_tried_once_more_and_then_a_failure_with_one_notification()
    {
        await using var harness = await NeverStartingAsync();

        harness.Capture.Started.Count.ShouldBe(2);
        harness.Recorder.CaptureFailure.ShouldBe(new CaptureFailure("gpu-screen-recorder showed no frame within 10 s"));
        harness.Notifier.Shown.ShouldBe([("Runwind isn't recording video", "screen capture didn't start")]);
    }

    [Fact]
    public async Task A_start_that_works_the_second_time_is_no_failure_and_no_notification()
    {
        await using var harness = await RecorderHarness.StartedAsync();
        harness.Tools.Found[Core.Tools.Tool.GpuScreenRecorder] = "/usr/bin/gpu-screen-recorder";
        harness.Capture.StartResults.Enqueue(Fails);

        await harness.Watcher.AppearAsync();
        await RecorderHarness.UntilAsync(() => harness.Capture.IsRunning, "capture to run");

        harness.Capture.Started.Count.ShouldBe(2);
        harness.Recorder.CaptureFailure.ShouldBeNull();
        harness.Notifier.Shown.ShouldBeEmpty();
    }

    [Fact]
    public async Task Try_again_starts_capture_once_and_the_failure_clears_when_it_runs()
    {
        await using var harness = await NeverStartingAsync();
        var changes = 0;
        harness.Recorder.Changed += (_, _) => changes++;
        harness.Capture.StartResult = new CaptureStart.Running(ScriptedCaptureEngine.ProcessId);

        await harness.Recorder.TryAgainAsync(TestContext.Current.CancellationToken);
        await RecorderHarness.UntilAsync(() => harness.Capture.IsRunning && harness.Recorder.CaptureFailure is null, "the failure to clear");

        harness.Capture.Started.Count.ShouldBe(3, "Try again is one attempt, with no retry of its own");
        await RecorderHarness.UntilAsync(() => changes > 0, "the screens to be told");
        harness.Notifier.Shown.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Try_again_that_fails_too_leaves_the_failure_and_does_not_notify_again()
    {
        await using var harness = await NeverStartingAsync();

        await harness.Recorder.TryAgainAsync(TestContext.Current.CancellationToken);
        await RecorderHarness.UntilAsync(() => harness.Capture.Started.Count == 3, "Try again to start");
        await Task.Delay(100, TestContext.Current.CancellationToken);

        harness.Capture.Started.Count.ShouldBe(3);
        harness.Recorder.CaptureFailure.ShouldNotBeNull();
        harness.Notifier.Shown.Count.ShouldBe(1, "one notification per failure, never repeated");
    }

    [Fact]
    public async Task A_new_failure_after_capture_ran_again_is_notified_again()
    {
        await using var harness = await NeverStartingAsync();
        harness.Capture.StartResult = new CaptureStart.Running(ScriptedCaptureEngine.ProcessId);
        await harness.Recorder.TryAgainAsync(TestContext.Current.CancellationToken);
        await RecorderHarness.UntilAsync(() => harness.Recorder.CaptureFailure is null, "the failure to clear");

        harness.Capture.StartResult = Fails;
        await harness.Watcher.GoAwayAsync();
        await harness.Watcher.AppearAsync();
        await RecorderHarness.UntilAsync(() => harness.Recorder.CaptureFailure is not null, "the second failure");

        harness.Notifier.Shown.Count.ShouldBe(2);
    }

    [Fact]
    public async Task The_game_closing_clears_the_failure()
    {
        await using var harness = await NeverStartingAsync();

        await harness.Watcher.GoAwayAsync();

        await RecorderHarness.UntilAsync(() => harness.Recorder.CaptureFailure is null, "the failure to clear");
    }

    [Fact]
    public async Task A_picker_that_waits_is_no_failure_however_long_it_takes()
    {
        var harness = await RecorderHarness.StartedAsync();
        await using var _ = harness;
        harness.Tools.Found[Core.Tools.Tool.GpuScreenRecorder] = "/usr/bin/gpu-screen-recorder";
        harness.Capture.PickerGate = new TaskCompletionSource();
        await harness.Watcher.AppearAsync();
        await RecorderHarness.UntilAsync(() => harness.Capture.Started.Count == 1, "the engine to start");

        harness.Time.Advance(TimeSpan.FromMinutes(5));
        await Task.Delay(100, TestContext.Current.CancellationToken);

        harness.Capture.Started.Count.ShouldBe(1);
        harness.Recorder.CaptureFailure.ShouldBeNull();
        harness.Notifier.Shown.ShouldBeEmpty();

        harness.Capture.PickerGate.SetResult();
        await RecorderHarness.UntilAsync(() => harness.Capture.IsRunning, "capture to run");
        harness.Recorder.CaptureFailure.ShouldBeNull();
    }

    [Fact]
    public async Task A_declined_picker_is_not_retried_and_not_a_failure()
    {
        var harness = await RecorderHarness.StartedAsync();
        await using var _ = harness;
        harness.Tools.Found[Core.Tools.Tool.GpuScreenRecorder] = "/usr/bin/gpu-screen-recorder";
        harness.Capture.PickerGate = new TaskCompletionSource();
        harness.Capture.StartResult = new CaptureStart.Failed("The picker was cancelled");
        await harness.Watcher.AppearAsync();
        await RecorderHarness.UntilAsync(() => harness.Capture.Started.Count == 1, "the engine to start");

        harness.Capture.PickerGate.SetResult();
        await RecorderHarness.UntilAsync(() => harness.Capture.State == CaptureState.Declined, "the picker to be declined");
        await Task.Delay(100, TestContext.Current.CancellationToken);

        harness.Capture.Started.Count.ShouldBe(1, "a retry would only bring the picker back");
        harness.Recorder.CaptureFailure.ShouldBeNull();
        harness.Notifier.Shown.ShouldBeEmpty();
    }

    [Fact]
    public async Task Capture_that_ends_by_itself_outside_a_key_goes_back_through_the_retry()
    {
        await using var harness = await RecorderHarness.StartedWithCaptureAsync();
        harness.Capture.Started.Count.ShouldBe(1);

        harness.Capture.Crash();
        await RecorderHarness.UntilAsync(() => harness.Capture.Started.Count == 2 && harness.Capture.IsRunning, "capture to start again");

        harness.Recorder.CaptureFailure.ShouldBeNull();
        harness.Notifier.Shown.ShouldBeEmpty();
    }

    [Fact]
    public async Task Capture_that_ends_by_itself_and_cannot_start_again_is_a_failure()
    {
        await using var harness = await RecorderHarness.StartedWithCaptureAsync();
        harness.Capture.StartResult = Fails;

        harness.Capture.Crash();
        await RecorderHarness.UntilAsync(() => harness.Recorder.CaptureFailure is not null, "the failure");

        harness.Capture.Started.Count.ShouldBe(3, "the first start and the retry's two attempts");
        harness.Notifier.Shown.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Capture_that_starts_and_ends_again_at_once_is_a_failure_not_a_loop()
    {
        await using var harness = await RecorderHarness.StartedWithCaptureAsync();

        harness.Capture.Crash();
        await RecorderHarness.UntilAsync(() => harness.Capture.Started.Count == 2 && harness.Capture.IsRunning, "capture to start again");
        harness.Time.Advance(TimeSpan.FromSeconds(5));
        harness.Capture.Crash();
        await RecorderHarness.UntilAsync(() => harness.Recorder.CaptureFailure is not null, "the failure");
        await Task.Delay(100, TestContext.Current.CancellationToken);

        harness.Capture.Started.Count.ShouldBe(2, "one automatic restart, then no more");
        harness.Notifier.Shown.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Capture_that_ends_again_long_after_the_restart_is_restarted_again()
    {
        await using var harness = await RecorderHarness.StartedWithCaptureAsync();

        harness.Capture.Crash();
        await RecorderHarness.UntilAsync(() => harness.Capture.Started.Count == 2 && harness.Capture.IsRunning, "capture to start again");
        harness.Time.Advance(TimeSpan.FromMinutes(10));
        harness.Capture.Crash();
        await RecorderHarness.UntilAsync(() => harness.Capture.Started.Count == 3 && harness.Capture.IsRunning, "capture to start again");

        harness.Recorder.CaptureFailure.ShouldBeNull();
    }

    [Fact]
    public async Task Capture_that_ends_during_a_key_with_video_is_not_started_again_for_that_key()
    {
        await using var harness = await RecorderHarness.StartedWithCaptureAsync();
        await harness.PlayAsync(RecorderHarness.LinesOf(FixtureRuns.Voidscar).Take(3000).ToArray());
        harness.Capture.Begun.ShouldHaveSingleItem();

        harness.Capture.Crash();
        await Task.Delay(200, TestContext.Current.CancellationToken);

        harness.Capture.Started.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Stopping_capture_ourselves_is_no_crash()
    {
        await using var harness = await RecorderHarness.StartedWithCaptureAsync();

        await harness.Watcher.GoAwayAsync();
        await RecorderHarness.UntilAsync(() => !harness.Capture.IsRunning, "the engine to stop");
        await Task.Delay(100, TestContext.Current.CancellationToken);

        harness.Capture.Started.Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_key_that_starts_after_a_failure_makes_one_more_attempt_and_its_video_begins_late()
    {
        await using var harness = await NeverStartingAsync();
        harness.Capture.StartResult = new CaptureStart.Running(ScriptedCaptureEngine.ProcessId);

        await harness.PlayAsync(RecorderHarness.LinesOf(FixtureRuns.Voidscar));
        harness.Time.Advance(TimeSpan.FromSeconds(8));
        await RecorderHarness.UntilAsync(() => harness.Library.Runs.Count == 1, "the Run");

        harness.Capture.Started.Count.ShouldBe(3, "the start line made one more attempt");
        var run = harness.Library.Runs.Single();
        run.Video.ShouldBeOfType<VideoState.Recorded>();
        harness.Capture.Begun.ShouldHaveSingleItem().Run.ShouldBe(run.Id);
        harness.Recorder.CaptureFailure.ShouldBeNull("the error clears once capture runs again");
    }

    [Fact]
    public async Task A_key_without_video_is_Log_only_and_its_Run_is_kept_with_the_reason_never_Temporary()
    {
        await using var harness = await NeverStartingAsync();

        await harness.PlayAsync(RecorderHarness.LinesOf(FixtureRuns.Voidscar).Take(3000).ToArray());
        await RecorderHarness.UntilAsync(() => harness.Capture.Started.Count == 3, "the start line's attempt");
        await RecorderHarness.UntilAsync(() => harness.Recorder.Current is RecorderStatus.Recording { LogOnly: true }, "the status to read Log only");
        harness.Time.Advance(TimeSpan.FromMinutes(11));
        await RecorderHarness.UntilAsync(() => harness.Library.Runs.Count == 1, "the Run");

        var run = harness.Library.Runs.Single();
        run.Video.ShouldBe(new VideoState.NoVideo(CaptureFailure.DidNotStart));
        run.Footage.ShouldBeEmpty();
        run.IsTemporary.ShouldBeFalse();
        harness.Notifier.Shown.Count.ShouldBe(1, "a failed attempt in the same failure doesn't notify again");
    }

    [Fact]
    public async Task A_key_with_video_is_not_Log_only()
    {
        await using var harness = await RecorderHarness.StartedWithCaptureAsync();

        await harness.PlayAsync(RecorderHarness.LinesOf(FixtureRuns.Voidscar).Take(3000).ToArray());

        harness.Recorder.Current.ShouldBeOfType<RecorderStatus.Recording>().LogOnly.ShouldBeFalse();
    }
}
