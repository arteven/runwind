using Runwind.Core.Library;
using Runwind.Core.Recording;
using Runwind.Core.Runs;
using Runwind.Core.Time;
using Runwind.Testing;
using Shouldly;

namespace Runwind.Recorder.Tests;

// The main seam when capture fails mid-key: the real Recorder over a scripted capture engine, trimmer and notifier. A crash is the process
// exiting; a stall is the driver stopping a process that went quiet (GpuScreenRecorderEngineTests has the 10 s rule itself). Either way the
// Recorder sees the engine end during a key that has video.
public class RecorderMidKeyFailureTests
{
    private static readonly FootageTime VideoEnds = FootageTime.FromSeconds(20); // well before the key does

    // A key with video that is well under way when capture fails; the file turns out to stop short of it.
    private static async Task<RecorderHarness> MidKeyAsync()
    {
        var harness = await RecorderHarness.StartedWithCaptureAsync();
        harness.Trimmer.Duration = VideoEnds;
        await harness.PlayAsync(RecorderHarness.LinesOf(FixtureRuns.Voidscar).Take(3000).ToArray());
        harness.Capture.Begun.ShouldHaveSingleItem();
        return harness;
    }

    // Capture fails part-way through the key, and the key goes on to its end: the file stops where it had got to when capture did, which
    // is not where the key ends, and the Run's video must say so.
    private static async Task<FootageTime> FailPartWayAsync(RecorderHarness harness, Action fail)
    {
        var lines = RecorderHarness.LinesOf(FixtureRuns.Voidscar).Take(3000).ToArray();
        await harness.PlayAsync(lines.Take(1500).ToArray());
        harness.Capture.Begun.ShouldHaveSingleItem();

        fail();
        var written = FootageTime.FromSeconds((harness.Time.GetUtcNow() - harness.Capture.Begun.Single().At - harness.Capture.FirstFrameDelay).TotalSeconds);
        harness.Trimmer.Duration = written;
        await FailureShownAsync(harness);

        await harness.PlayAsync(lines.Skip(1500).ToArray(), openFile: false);
        return written;
    }

    // The Recorder holds off a moment before calling the end of capture a failure (the game may be closing), on the clock the tests drive.
    private static Task FailureShownAsync(RecorderHarness harness) => RecorderHarness.UntilAsync(
        () =>
        {
            harness.Time.Advance(TimeSpan.FromMilliseconds(500));
            return harness.Recorder.CaptureFailure is not null;
        },
        "the failure");

    private static async Task<RunRecord> FinishedAsync(RecorderHarness harness)
    {
        harness.Time.Advance(TimeSpan.FromMinutes(11)); // the log goes silent
        await RecorderHarness.UntilAsync(() => harness.Library.Runs.Count == 1, "the Run");
        return harness.Library.Runs.Single();
    }

    [Fact]
    public async Task A_crash_mid_key_gives_one_partial_Run_that_stops_where_the_video_does_and_says_why()
    {
        await using var harness = await RecorderHarness.StartedWithCaptureAsync();

        var stoppedAt = await FailPartWayAsync(harness, harness.Capture.Crash);
        var run = await FinishedAsync(harness);

        stoppedAt.Milliseconds.ShouldBeGreaterThan(5_000, "the video had a fair length when capture failed");
        run.Video.ShouldBe(new VideoState.Partial(stoppedAt, "capture stopped"));
        run.Footage.ShouldHaveSingleItem().IsRecording.ShouldBeTrue();
        harness.Library.Runs.Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_stall_mid_key_gives_one_partial_Run_that_stops_where_the_video_does_and_says_why()
    {
        await using var harness = await RecorderHarness.StartedWithCaptureAsync();

        var stoppedAt = await FailPartWayAsync(harness, harness.Capture.Stall);
        var run = await FinishedAsync(harness);

        stoppedAt.Milliseconds.ShouldBeGreaterThan(5_000, "the video had a fair length when capture failed");
        run.Video.ShouldBe(new VideoState.Partial(stoppedAt, "capture stopped"));
        run.Footage.ShouldHaveSingleItem().IsRecording.ShouldBeTrue();
        harness.Library.Runs.Count.ShouldBe(1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Capture_that_stops_mid_key_is_a_red_error_with_one_notification_and_the_status_reads_video_stopped(bool stall)
    {
        await using var harness = await MidKeyAsync();

        if (stall)
        {
            harness.Capture.Stall();
        }
        else
        {
            harness.Capture.Crash();
        }

        await FailureShownAsync(harness);
        await RecorderHarness.UntilAsync(() => harness.Recorder.Current is RecorderStatus.Recording { VideoStopped: true }, "the status to read video stopped");

        harness.Recorder.CaptureFailure.ShouldNotBeNull().Summary.ShouldBe("Screen capture stopped");
        harness.Recorder.Current.ShouldBeOfType<RecorderStatus.Recording>().LogOnly.ShouldBeFalse("the key has a video, which stops short");
        harness.Notifier.Shown.ShouldBe([("Runwind stopped recording video", "screen capture stopped")]);
    }

    [Fact]
    public async Task Capture_is_not_started_again_for_the_rest_of_that_key_and_the_Log_goes_on_to_the_end()
    {
        await using var harness = await MidKeyAsync();

        harness.Capture.Crash();
        await FailureShownAsync(harness);
        var run = await FinishedAsync(harness);

        harness.Capture.Started.Count.ShouldBe(1);
        harness.Capture.Begun.Count.ShouldBe(1);
        harness.Notifier.Shown.Count.ShouldBe(1);
        run.Summary.Outcome.ShouldBe(new Outcome.Unknown(UnknownReason.LogWentSilent), "the Run's Log was recorded to the end of the key");
    }

    [Fact]
    public async Task A_key_that_starts_after_the_failure_makes_another_attempt_and_the_error_clears_when_capture_runs()
    {
        await using var harness = await MidKeyAsync();
        harness.Capture.Crash();
        await FailureShownAsync(harness);
        await FinishedAsync(harness);

        // The next key's start line tries once more, and the error goes when capture runs again.
        harness.Capture.StartResult = new CaptureStart.Running(ScriptedCaptureEngine.ProcessId);
        await harness.PlayAsync(RecorderHarness.LinesOf(FixtureRuns.Voidscar).Take(3000).ToArray());

        await RecorderHarness.UntilAsync(() => harness.Recorder.CaptureFailure is null, "the error to clear");
        harness.Capture.Started.Count.ShouldBe(2);
    }

    [Fact]
    public async Task The_game_closing_mid_key_is_not_a_capture_failure()
    {
        await using var harness = await MidKeyAsync();

        harness.Capture.EndedEarly = "gpu-screen-recorder ended during the key (exit code 0)"; // the window went, so it did too
        await harness.Watcher.GoAwayAsync();
        await RecorderHarness.UntilAsync(() => harness.Library.Runs.Count == 1, "the Run");

        harness.Recorder.CaptureFailure.ShouldBeNull();
        harness.Notifier.Shown.ShouldBeEmpty();
        harness.Library.Runs.Single().Video.ShouldBeOfType<VideoState.Recorded>();
    }

    [Fact]
    public async Task Capture_ending_a_moment_before_the_game_is_seen_to_close_is_not_a_capture_failure()
    {
        await using var harness = await MidKeyAsync();

        harness.Capture.EndedEarly = "gpu-screen-recorder ended during the key (exit code 0)";
        harness.Capture.Crash(); // its window went first, and the Recorder hears of it before the watcher sees the game go
        harness.Time.Advance(TimeSpan.FromMilliseconds(500));
        await harness.Watcher.GoAwayAsync();
        await RecorderHarness.UntilAsync(() => harness.Library.Runs.Count == 1, "the Run");

        harness.Recorder.CaptureFailure.ShouldBeNull();
        harness.Notifier.Shown.ShouldBeEmpty();
        harness.Library.Runs.Single().Video.ShouldBeOfType<VideoState.Recorded>();
    }
}
