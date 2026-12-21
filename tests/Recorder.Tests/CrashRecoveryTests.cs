using System.Text;
using Runwind.Core.Footage;
using Runwind.Core.Library;
using Runwind.Core.Logs;
using Runwind.Core.Recording;
using Runwind.Core.Runs;
using Runwind.Core.Settings;
using Runwind.Core.Time;
using Runwind.Testing;
using Shouldly;

namespace Runwind.Recorder.Tests;

// The main seam for crash recovery: a recordings folder holding what an earlier Runwind left (a sidecar and an MP4, no Run), then the
// real Recorder started over it, as it is at launch.
public class CrashRecoveryTests
{
    private const string OldLog = "/wow/_retail_/Logs/WoWCombatLog-121526_193000.txt";
    private static readonly RunId Id = RunId.Parse("01J0KEYCCCCCCCCCCCCCCCCCCC");
    private static readonly DateTimeOffset StartedAt = new(2026, 12, 15, 21, 34, 56, TimeSpan.Zero);

    private static readonly string[] Lines = RecorderHarness.LinesOf(FixtureRuns.MurderRow);

    private static string Folder(RecorderHarness harness) => harness.Settings.RecordingsFolder;

    // What the crashed Runwind wrote at the start line: the log from the start line on, and the video the engine was writing.
    private static Action<RecorderHarness> Left(
        string? videoFile = "Replay_2026-12-15_21-34-56.mp4",
        long? clockMark = 1_000_000_000L,
        int? pid = 4242,
        string logFile = OldLog)
    {
        return harness =>
        {
            harness.Tail.Preload(OldLog, Lines);
            var sidecar = new RecordingSidecar(Id.Value, StartedAt, logFile, Encoding.UTF8.GetByteCount(Lines[0] + "\n"), clockMark, pid, videoFile);
            harness.Recordings.Files[(Folder(harness), RecordingSidecar.FileNameOf(Id.Value))] = sidecar.Encode();
            if (videoFile is not null)
            {
                harness.Recordings.Files[(Folder(harness), videoFile)] = [1, 2, 3];
            }
        };
    }

    [Fact]
    public async Task A_sidecar_and_an_MP4_with_no_Run_become_one_Unknown_Run_recovered_after_a_crash()
    {
        await using var harness = await RecorderHarness.StartedAsync(Left());

        var run = harness.Library.Runs.ShouldHaveSingleItem();
        run.Id.ShouldBe(Id);
        run.Origin.ShouldBe(new RunOrigin.Recorded(Id));
        run.Summary.Outcome.ShouldBe(new Outcome.Unknown(UnknownReason.RecoveredAfterCrash));
        run.Summary.Dungeon.ShouldBe("Murder Row");
        run.Summary.Level.ShouldBe(18);
        run.Summary.Roster.Length.ShouldBe(5);
        run.Video.ShouldBeOfType<VideoState.Recorded>();
    }

    [Fact]
    public async Task The_recovered_Run_keeps_the_log_slice_the_video_named_by_the_Run_and_its_Sync_from_the_clocks()
    {
        await using var harness = await RecorderHarness.StartedAsync(Left(clockMark: 1_000_000_000L));

        var run = harness.Library.Runs.ShouldHaveSingleItem();
        var kept = harness.Store.LogFiles[run.Id].ShouldHaveSingleItem();
        kept.Name.ShouldBe(LogRegistry.LocalSliceName);
        var fixtureSlice = FixtureRuns.ReadSlice(FixtureRuns.MurderRow);
        kept.Body.ShouldBe(fixtureSlice, "from the sidecar's offset to the end of what was written");

        var footage = run.Footage.ShouldHaveSingleItem();
        footage.Locator.ShouldBe(new FootageLocator.Local(Id.Value + ".mp4"));
        var firstFrame = DateTimeOffset.UnixEpoch.AddSeconds(1000);
        footage.Sync.ShouldBe(Sync.FromRecording(FootageTime.FromSeconds((StartedAt - firstFrame).TotalSeconds)));

        var folder = Folder(harness);
        harness.Recordings.Files.ContainsKey((folder, Id.Value + ".mp4")).ShouldBeTrue("the engine's file is renamed by the Run's id");
        harness.Recordings.Files.ContainsKey((folder, "Replay_2026-12-15_21-34-56.mp4")).ShouldBeFalse();
        harness.Recordings.Files.ContainsKey((folder, RecordingSidecar.FileNameOf(Id.Value))).ShouldBeFalse("the sidecar goes once the Run exists");
    }

    [Fact]
    public async Task A_first_frame_time_the_sidecar_lacks_is_read_from_the_engines_own_file_which_then_goes()
    {
        await using var harness = await RecorderHarness.StartedAsync(harness =>
        {
            Left(clockMark: null)(harness);
            harness.Recordings.Files[(Folder(harness), "Replay_2026-12-15_21-34-56.mp4.ts")] = "123 1000000000\n"u8.ToArray();
        });

        var footage = harness.Library.Runs.ShouldHaveSingleItem().Footage.ShouldHaveSingleItem();
        footage.Sync.ShouldNotBeNull().Origin.ShouldBe(SyncOrigin.Recorded);
        footage.Sync.Anchor.Footage.ShouldBe(FootageTime.FromSeconds((StartedAt - DateTimeOffset.UnixEpoch.AddSeconds(1000)).TotalSeconds));
        harness.Recordings.Files.Keys.Select(key => key.Name).ShouldBe([Id.Value + ".mp4"]);
    }

    [Fact]
    public async Task A_video_named_by_the_Run_already_is_found_with_no_engine_name_in_the_sidecar()
    {
        await using var harness = await RecorderHarness.StartedAsync(harness =>
        {
            Left(videoFile: null)(harness);
            harness.Recordings.Files[(Folder(harness), Id.Value + ".mp4")] = [1, 2, 3];
        });

        harness.Library.Runs.ShouldHaveSingleItem().Footage.ShouldHaveSingleItem().Locator.ShouldBe(new FootageLocator.Local(Id.Value + ".mp4"));
    }

    [Fact]
    public async Task A_sidecar_with_no_video_file_still_keeps_the_key_as_a_Run_with_no_video()
    {
        await using var harness = await RecorderHarness.StartedAsync(Left(videoFile: null));

        var run = harness.Library.Runs.ShouldHaveSingleItem();
        run.Footage.ShouldBeEmpty();
        run.Video.ShouldBeOfType<VideoState.NoVideo>();
        run.Summary.Outcome.ShouldBe(new Outcome.Unknown(UnknownReason.RecoveredAfterCrash));
        harness.Recordings.Files.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_leftover_capture_child_is_stopped_before_the_Run_is_made()
    {
        await using var harness = await RecorderHarness.StartedAsync(harness =>
        {
            Left(pid: 31337)(harness);
            harness.Leftovers.Answer = new LeftoverStop.Stopped();
        });

        harness.Leftovers.Asked.ShouldBe([31337]);
        harness.Library.Runs.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task A_sidecar_whose_child_is_gone_is_recovered_all_the_same()
    {
        await using var harness = await RecorderHarness.StartedAsync(Left(pid: null));

        harness.Leftovers.Asked.ShouldBeEmpty();
        harness.Library.Runs.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task A_sidecar_whose_Run_exists_is_only_removed()
    {
        await using var harness = await RecorderHarness.StartedAsync(Left());
        harness.Library.Runs.ShouldHaveSingleItem();
        await harness.Recorder.StopAsync(TestContext.Current.CancellationToken);
        var folder = Folder(harness);
        harness.Recordings.Files[(folder, RecordingSidecar.FileNameOf(Id.Value))] = new RecordingSidecar(Id.Value, StartedAt, OldLog, 0, null, 4242).Encode();
        harness.Leftovers.Asked.Clear();

        await harness.Recorder.StartAsync(TestContext.Current.CancellationToken);

        harness.Library.Runs.ShouldHaveSingleItem();
        harness.Recordings.Files.ContainsKey((folder, RecordingSidecar.FileNameOf(Id.Value))).ShouldBeFalse();
        harness.Leftovers.Asked.ShouldBeEmpty("no child is looked for when the Run was made");
    }

    [Fact]
    public async Task A_log_that_can_no_longer_be_read_leaves_the_sidecar_and_the_video_for_the_next_launch()
    {
        await using var harness = await RecorderHarness.StartedAsync(Left(logFile: "/gone/WoWCombatLog.txt"));

        harness.Library.Runs.ShouldBeEmpty();
        harness.Recordings.Files.Keys.Select(key => key.Name).ShouldContain(RecordingSidecar.FileNameOf(Id.Value));
        harness.Recordings.Files.Keys.Select(key => key.Name).ShouldContain("Replay_2026-12-15_21-34-56.mp4", "the video keeps the engine's name until the Run exists");
        harness.Recorder.Current.ShouldBeOfType<RecorderStatus.Following>();
    }

    [Fact]
    public async Task A_launch_that_could_not_read_the_log_leaves_the_next_one_its_Sync_from_the_engines_own_file()
    {
        await using var harness = await RecorderHarness.StartedAsync(harness =>
        {
            Left(clockMark: null)(harness);
            harness.Recordings.Files[(Folder(harness), "Replay_2026-12-15_21-34-56.mp4.ts")] = "123 1000000000\n"u8.ToArray();
            harness.Tail.SliceUnreadable = true;
        });
        harness.Library.Runs.ShouldBeEmpty();

        await harness.Recorder.StopAsync(TestContext.Current.CancellationToken);
        harness.Tail.SliceUnreadable = false;
        await harness.Recorder.StartAsync(TestContext.Current.CancellationToken);

        var footage = harness.Library.Runs.ShouldHaveSingleItem().Footage.ShouldHaveSingleItem();
        footage.Sync.ShouldNotBeNull().Origin.ShouldBe(SyncOrigin.Recorded);
        harness.Recordings.Files.Keys.Select(key => key.Name).ShouldBe([Id.Value + ".mp4"], "the engine's file goes with the sidecar");
    }

    [Fact]
    public async Task A_leftover_capture_child_that_could_not_be_stopped_leaves_the_Recording_for_the_next_launch()
    {
        await using var harness = await RecorderHarness.StartedAsync(harness =>
        {
            Left(pid: 31337)(harness);
            harness.Leftovers.Answer = new LeftoverStop.Failed("It did not end");
        });

        harness.Library.Runs.ShouldBeEmpty();
        harness.Recordings.Files.Keys.Select(key => key.Name).ShouldBe([RecordingSidecar.FileNameOf(Id.Value), "Replay_2026-12-15_21-34-56.mp4"], ignoreOrder: true);
    }

    [Fact]
    public async Task A_sidecar_that_is_not_one_is_left_alone_and_does_not_stop_the_others()
    {
        await using var harness = await RecorderHarness.StartedAsync(harness =>
        {
            harness.Recordings.Files[(Folder(harness), "01KBROKEN.recording.json")] = "not json"u8.ToArray();
            Left()(harness);
        });

        harness.Library.Runs.ShouldHaveSingleItem().Id.ShouldBe(Id);
        harness.Recordings.Files.Keys.Select(key => key.Name).ShouldContain("01KBROKEN.recording.json");
    }

    [Fact]
    public async Task Recovery_happens_with_Auto_record_off_and_the_log_is_followed_once_it_is_on()
    {
        await using var harness = await RecorderHarness.StartedAsync(new RecorderSettings(AutoRecord: false, WowLogsFolder: RecorderHarness.LogsFolder), Left());
        harness.Library.Runs.ShouldHaveSingleItem();
        harness.Tail.Followed.ShouldBeEmpty();

        await harness.Settings.SetAutoRecordAsync(true, TestContext.Current.CancellationToken);
        await RecorderHarness.UntilAsync(() => harness.Recorder.Current is RecorderStatus.Following, "following");
        harness.Library.Runs.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Recovery_is_once_per_launch_so_a_Recording_of_this_launch_is_never_taken_for_a_crashed_one()
    {
        await using var harness = await RecorderHarness.StartedWithCaptureAsync();
        await harness.PlayAsync(RecorderHarness.LinesOf(FixtureRuns.Voidscar).Take(50).ToArray());
        await RecorderHarness.UntilAsync(() => harness.Recordings.Files.Count == 1, "the sidecar");

        // Settings change while the key records: the Recorder reconciles again, and the open Recording's sidecar stays as it is.
        await harness.Settings.SetTailAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);

        harness.Library.Runs.ShouldBeEmpty();
        harness.Recorder.Current.ShouldBeOfType<RecorderStatus.Recording>();
        harness.Recordings.Files.Count.ShouldBe(1);
    }
}
