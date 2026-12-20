using Microsoft.Extensions.Logging.Testing;
using Runwind.Core.Recording;
using Runwind.Core.Runs;
using Runwind.Core.Settings;
using Runwind.Testing;
using Shouldly;

namespace Runwind.Recorder.Tests;

// The Recorder behind its interface: what it follows, what status it shows, and which Runs it keeps.
public class RecorderTests
{
    private const string Header = "12/15/2026 22:00:00.0001  COMBAT_LOG_VERSION,22,ADVANCED_LOG_ENABLED,1,BUILD_VERSION,12.1.7,PROJECT_ID,1";

    [Fact]
    public async Task With_Auto_record_off_it_follows_nothing_shows_nothing_and_starts_and_stops_cleanly()
    {
        await using var harness = await RecorderHarness.StartedAsync(new RecorderSettings(AutoRecord: false, WowLogsFolder: RecorderHarness.LogsFolder));
        await Task.Delay(50, TestContext.Current.CancellationToken);

        harness.Tail.Followed.ShouldBeEmpty();
        harness.Recorder.Current.ShouldBeOfType<RecorderStatus.Stopped>();

        await harness.Recorder.StopAsync(TestContext.Current.CancellationToken);
        harness.Library.Runs.ShouldBeEmpty();
        harness.Log.Collector.GetSnapshot().ShouldAllBe(record => record.Level < Microsoft.Extensions.Logging.LogLevel.Warning);
    }

    [Fact]
    public async Task Without_a_WoW_folder_it_follows_nothing_until_one_is_chosen()
    {
        await using var harness = await RecorderHarness.StartedAsync(new RecorderSettings(AutoRecord: true));
        await Task.Delay(50, TestContext.Current.CancellationToken);
        harness.Tail.Followed.ShouldBeEmpty();
        harness.Recorder.Current.ShouldBeOfType<RecorderStatus.Stopped>();

        await harness.Settings.SetWowLogsFolderAsync(RecorderHarness.LogsFolder, TestContext.Current.CancellationToken);

        await RecorderHarness.UntilAsync(() => harness.Tail.Followed.Count == 1, "following to begin");
        harness.Tail.Followed.ShouldBe([RecorderHarness.LogsFolder]);
        harness.Recorder.Current.ShouldBeOfType<RecorderStatus.Following>();
    }

    [Fact]
    public async Task Turning_Auto_record_on_starts_following_and_turning_it_off_stops()
    {
        await using var harness = await RecorderHarness.StartedAsync(new RecorderSettings(WowLogsFolder: RecorderHarness.LogsFolder));
        harness.Recorder.Current.ShouldBeOfType<RecorderStatus.Stopped>();

        await harness.Settings.SetAutoRecordAsync(true, TestContext.Current.CancellationToken);
        await RecorderHarness.UntilAsync(() => harness.Recorder.Current is RecorderStatus.Following, "following");

        await harness.Settings.SetAutoRecordAsync(false, TestContext.Current.CancellationToken);
        await RecorderHarness.UntilAsync(() => harness.Recorder.Current is RecorderStatus.Stopped, "the Recorder to stop");
    }

    [Fact]
    public async Task A_key_already_running_when_Runwind_opened_is_not_recorded_and_warns()
    {
        await using var harness = await RecorderHarness.StartedAsync();
        var lines = RecorderHarness.LinesOf(FixtureRuns.Voidscar);

        // The log existed with the key under way: its start line is backlog, and the rest is live.
        await harness.Tail.OpenAsync(RecorderHarness.LogFile, existing: true, lines.Take(3000).ToArray());
        await RecorderHarness.UntilAsync(() => harness.Recorder.Current is RecorderStatus.Following { Warning: not null }, "the warning");
        harness.Recorder.Current.ShouldBe(new RecorderStatus.Following(RecordingWarning.KeyRunningWhenRunwindOpened));
        foreach (var line in lines.Skip(3000).Take(500))
        {
            await harness.FeedAsync(line);
        }

        harness.Recorder.Current.ShouldBe(new RecorderStatus.Following(RecordingWarning.KeyRunningWhenRunwindOpened));
        harness.Library.Runs.ShouldBeEmpty();
        harness.Log.Collector.GetSnapshot().ShouldContain(record => record.Message.Contains("A key was running (KeyRunningWhenRunwindOpened)", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_new_log_whose_first_zone_is_a_keystone_dungeon_warns_that_logging_started_mid_key()
    {
        await using var harness = await RecorderHarness.StartedAsync();

        await harness.Tail.OpenAsync(RecorderHarness.LogFile, existing: false, Header, "12/15/2026 22:00:01.0001  ZONE_CHANGE,2923,\"Voidscar Arena\",8");
        await RecorderHarness.UntilAsync(() => harness.Recorder.Current is RecorderStatus.Following { Warning: not null }, "the warning");

        harness.Recorder.Current.ShouldBe(new RecorderStatus.Following(RecordingWarning.KeyRunningWhenLoggingStarted));
    }

    [Fact]
    public async Task A_new_log_that_starts_in_a_city_does_not_warn()
    {
        await using var harness = await RecorderHarness.StartedAsync();

        await harness.Tail.OpenAsync(RecorderHarness.LogFile, existing: false, Header, "12/15/2026 22:00:01.0001  ZONE_CHANGE,0,\"Silvermoon City\",0");
        await Task.Delay(50, TestContext.Current.CancellationToken);

        harness.Recorder.Current.ShouldBe(new RecorderStatus.Following());
    }

    [Fact]
    public async Task A_key_still_being_recorded_when_Runwind_stops_is_kept_as_it_is()
    {
        var harness = await RecorderHarness.StartedAsync();
        var lines = RecorderHarness.LinesOf(FixtureRuns.Voidscar);
        await harness.PlayAsync(lines.Take(4000).ToArray());
        harness.Recorder.Current.ShouldBeOfType<RecorderStatus.Recording>();

        await harness.Recorder.StopAsync(TestContext.Current.CancellationToken);

        var run = harness.Library.Runs.ShouldHaveSingleItem();
        run.Summary.Dungeon.ShouldBe("Voidscar Arena");
        run.Summary.Outcome.ShouldBeOfType<Outcome.Abandoned>();
        harness.Recorder.Current.ShouldBeOfType<RecorderStatus.Stopped>();
    }

    [Fact]
    public async Task A_log_that_goes_silent_ends_as_a_Run_of_unknown_outcome_cut_at_its_last_line()
    {
        await using var harness = await RecorderHarness.StartedAsync();
        var lines = RecorderHarness.LinesOf(FixtureRuns.Voidscar);
        await harness.PlayAsync(lines.Take(3000).ToArray());

        harness.Time.Advance(TimeSpan.FromMinutes(11));
        await RecorderHarness.UntilAsync(() => harness.Library.Runs.Count == 1, "the silent Run");

        var run = harness.Library.Runs.ShouldHaveSingleItem();
        run.Summary.Outcome.ShouldBe(new Outcome.Unknown(UnknownReason.LogWentSilent));
        System.Text.Encoding.UTF8.GetString(harness.Store.LogFiles[run.Id].Single().Body).Split('\n', StringSplitOptions.RemoveEmptyEntries).ShouldBe(lines.Take(3000));
    }

    [Fact]
    public async Task A_slice_that_cannot_be_read_keeps_no_Run_and_logs_the_error()
    {
        await using var harness = await RecorderHarness.StartedAsync();
        harness.Tail.SliceUnreadable = true;
        await harness.PlayAsync(RecorderHarness.LinesOf(FixtureRuns.Voidscar).Take(3000).ToArray());

        harness.Time.Advance(TimeSpan.FromMinutes(11));
        await RecorderHarness.UntilAsync(() => harness.Log.Collector.GetSnapshot().Any(record => record.Level == Microsoft.Extensions.Logging.LogLevel.Error), "the error");

        harness.Library.Runs.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_Run_added_by_the_Recorder_is_announced_by_the_Library()
    {
        await using var harness = await RecorderHarness.StartedAsync();
        var changes = 0;
        harness.Library.Changed += (_, _) => Interlocked.Increment(ref changes);

        await harness.PlayAsync(RecorderHarness.LinesOf(FixtureRuns.Voidscar));
        harness.Time.Advance(TimeSpan.FromSeconds(8));
        await RecorderHarness.UntilAsync(() => changes == 1, "the Library to change");

        harness.Library.Runs.Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_finished_Recording_is_kept_even_when_following_is_cancelled_while_it_is_being_kept()
    {
        var harness = await RecorderHarness.StartedAsync();
        harness.Tail.SliceGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await harness.PlayAsync(RecorderHarness.LinesOf(FixtureRuns.Voidscar));

        harness.Time.Advance(TimeSpan.FromSeconds(8)); // the tail after the key's end: the stop is now in flight, its slice being read
        await harness.Tail.SliceRequested.Task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
        var stopping = harness.Recorder.StopAsync(TestContext.Current.CancellationToken);
        await Task.Delay(50, TestContext.Current.CancellationToken);
        harness.Tail.SliceGate.SetResult();
        await stopping;

        var run = harness.Library.Runs.ShouldHaveSingleItem();
        run.Summary.Outcome.ShouldBeOfType<Outcome.Timed>();
    }

    [Fact]
    public async Task A_tailer_that_fails_mid_key_is_started_again_with_the_Recording_kept_and_the_key_reported_as_running()
    {
        await using var harness = await RecorderHarness.StartedAsync();
        var lines = RecorderHarness.LinesOf(FixtureRuns.Voidscar);
        await harness.PlayAsync(lines.Take(3000).ToArray());
        harness.Recorder.Current.ShouldBeOfType<RecorderStatus.Recording>();

        await harness.Tail.FailAsync(new IOException("the tailer failed"));
        await RecorderHarness.UntilAsync(() => harness.Log.Collector.GetSnapshot().Any(record => record.Level == Microsoft.Extensions.Logging.LogLevel.Error), "the failure to be logged");
        await RecorderHarness.UntilAsync(
            () =>
            {
                harness.Time.Advance(TimeSpan.FromSeconds(1)); // the wait before trying again
                return harness.Tail.Followed.Count == 2;
            },
            "following to begin again");

        // Lines were missed in between, so what was recorded is kept as it is, and the key is not taken up again half way.
        await harness.Tail.OpenAsync("/wow/_retail_/Logs/WoWCombatLog-121526_223700.txt", existing: true, lines.Take(3000).ToArray());
        await RecorderHarness.UntilAsync(() => harness.Recorder.Current is RecorderStatus.Following { Warning: not null }, "the warning");

        harness.Recorder.Current.ShouldBe(new RecorderStatus.Following(RecordingWarning.KeyRunningWhenRunwindOpened));
        harness.Library.Runs.ShouldHaveSingleItem().Summary.Outcome.ShouldBeOfType<Outcome.Abandoned>();
    }
}
