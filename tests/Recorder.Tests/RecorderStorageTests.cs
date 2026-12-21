using Runwind.Core.Footage;
using Runwind.Core.Library;
using Runwind.Core.Recording;
using Runwind.Core.Runs;
using Runwind.Core.Settings;
using Runwind.Core.Time;
using Runwind.Testing;
using Shouldly;

namespace Runwind.Recorder.Tests;

// The main seam for rolling storage: the real Recorder, pruner and Core over an in-memory recordings folder (sizes and free space),
// the in-memory Library store and a scripted capture engine.
public class RecorderStorageTests
{
    private const long Gb = StorageLimits.Gigabyte;

    private static readonly DateTimeOffset Noon = new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);

    private static readonly RunId Oldest = RunId.Parse("01J0KEYAAAAAAAAAAAAAAAAAA1");
    private static readonly RunId Middle = RunId.Parse("01J0KEYAAAAAAAAAAAAAAAAAA2");
    private static readonly RunId Newest = RunId.Parse("01J0KEYAAAAAAAAAAAAAAAAAA3");
    private static readonly RunId Kept = RunId.Parse("01J0KEYAAAAAAAAAAAAAAAAAA4");

    private static readonly RecorderSettings On = new(AutoRecord: true, WowLogsFolder: RecorderHarness.LogsFolder);

    private static string Folder(RecorderHarness harness) => harness.Settings.RecordingsFolder;

    private static RunRecord Recorded(RunId id, int hoursAfterNoon, bool saved = false) =>
        new(
            id,
            new RunOrigin.Recorded(id),
            new RunSummary("Murder Row", 18, "eu", Noon.AddHours(hoursAfterNoon), TimeSpan.FromMinutes(31), TimeSpan.FromMinutes(33), new Outcome.Timed(), [], HasLog: false),
            [new RunFootage(new FootageLocator.Local(id.Value + ".mp4"), null, "Healer1", null)])
        {
            Video = new VideoState.Recorded(),
            Saved = saved,
        };

    // A Run of the Library with a video of this many GB beside it, as an earlier Runwind left them.
    private static Action<RecorderHarness> Holding(params (RunId Id, int HoursAfterNoon, long Gb, bool Saved)[] runs) => harness =>
    {
        foreach (var (id, hours, gb, saved) in runs)
        {
            harness.Library.AddAsync(Recorded(id, hours, saved), [], TestContext.Current.CancellationToken).GetAwaiter().GetResult();
            harness.Recordings.AddVideo(Folder(harness), id.Value + ".mp4", gb * Gb);
        }
    };

    private static bool Has(RecorderHarness harness, RunId id) => harness.Library.Runs.Any(run => run.Id == id);

    private static bool HasVideo(RecorderHarness harness, RunId id) => harness.Recordings.Videos.ContainsKey((Folder(harness), id.Value + ".mp4"));

    [Fact]
    public async Task At_launch_the_oldest_Temporary_Runs_go_until_the_Temporary_recordings_are_within_the_cap()
    {
        await using var harness = await RecorderHarness.StartedAsync(On, Holding((Oldest, 1, 40, false), (Middle, 2, 40, false), (Newest, 3, 40, false)));

        Has(harness, Oldest).ShouldBeFalse("its whole Run goes with its Recording");
        HasVideo(harness, Oldest).ShouldBeFalse();
        Has(harness, Middle).ShouldBeTrue();
        Has(harness, Newest).ShouldBeTrue();
        harness.Recorder.Storage.ShouldNotBeNull().TemporaryBytes.ShouldBe(80 * Gb);
    }

    [Fact]
    public async Task The_oldest_goes_by_when_the_Run_ended_not_by_when_it_was_made()
    {
        // Middle was made last but ended first.
        await using var harness = await RecorderHarness.StartedAsync(On, Holding((Oldest, 3, 60, false), (Middle, 1, 60, false), (Newest, 2, 30, false)));

        Has(harness, Middle).ShouldBeFalse();
        Has(harness, Oldest).ShouldBeTrue();
        Has(harness, Newest).ShouldBeTrue();
    }

    [Fact]
    public async Task A_Saved_Run_is_outside_the_cap_and_kept_however_big_and_old()
    {
        await using var harness = await RecorderHarness.StartedAsync(On, Holding((Kept, 0, 300, true), (Oldest, 1, 60, false), (Middle, 2, 60, false)));

        Has(harness, Kept).ShouldBeTrue();
        HasVideo(harness, Kept).ShouldBeTrue();
        Has(harness, Oldest).ShouldBeFalse();
        Has(harness, Middle).ShouldBeTrue();
        harness.Recorder.Storage.ShouldNotBeNull().TemporaryBytes.ShouldBe(60 * Gb);
    }

    [Fact]
    public async Task A_video_no_Run_names_and_a_sidecar_are_never_counted_or_deleted()
    {
        await using var harness = await RecorderHarness.StartedAsync(On, harness =>
        {
            Holding((Oldest, 1, 60, false), (Middle, 2, 60, false))(harness);
            harness.Recordings.AddVideo(Folder(harness), "Replay_2026-12-15_21-34-56.mp4", 500 * Gb); // a Recording in progress, or a crash's
            harness.Recordings.AddVideo(Folder(harness), "holiday.mp4", 500 * Gb);
            harness.Recordings.Files[(Folder(harness), RecordingSidecar.FileNameOf("01J0KEYCCCCCCCCCCCCCCCCCCC"))] = [1];
        });

        harness.Recordings.Videos.ShouldContainKey((Folder(harness), "Replay_2026-12-15_21-34-56.mp4"));
        harness.Recordings.Videos.ShouldContainKey((Folder(harness), "holiday.mp4"));
        harness.Recordings.Files.ShouldContainKey((Folder(harness), RecordingSidecar.FileNameOf("01J0KEYCCCCCCCCCCCCCCCCCCC")));
        Has(harness, Oldest).ShouldBeFalse("the Runs' 120 GB is over the cap, whatever else is in the folder");
        harness.Recorder.Storage.ShouldNotBeNull().TemporaryBytes.ShouldBe(60 * Gb, "only the Runs' videos are counted");
    }

    [Fact]
    public async Task A_Run_with_no_video_is_never_pruned()
    {
        await using var harness = await RecorderHarness.StartedAsync(
            On with { SizeCapGb = 1 },
            harness =>
            {
                var noVideo = Recorded(Oldest, 1) with { Footage = [], Video = new VideoState.NoVideo("Log only") };
                harness.Library.AddAsync(noVideo, [], TestContext.Current.CancellationToken).GetAwaiter().GetResult();
            });

        Has(harness, Oldest).ShouldBeTrue();
    }

    [Fact]
    public async Task Pruning_runs_with_Auto_record_off_too()
    {
        await using var harness = await RecorderHarness.StartedAsync(new RecorderSettings(), Holding((Oldest, 1, 60, false), (Middle, 2, 60, false)));

        Has(harness, Oldest).ShouldBeFalse();
        harness.Recorder.Current.ShouldBeOfType<RecorderStatus.Stopped>();
    }

    [Fact]
    public async Task Lowering_the_cap_prunes_at_once_and_raising_it_again_deletes_nothing_more()
    {
        await using var harness = await RecorderHarness.StartedAsync(On, Holding((Oldest, 1, 30, false), (Middle, 2, 30, false), (Newest, 3, 30, false)));
        Has(harness, Oldest).ShouldBeTrue();

        (await harness.Settings.SetSizeCapAsync(50, TestContext.Current.CancellationToken)).Problem.ShouldBeNull();
        await RecorderHarness.UntilAsync(() => !Has(harness, Oldest) && !Has(harness, Middle), "the two oldest to go");

        Has(harness, Newest).ShouldBeTrue();
        harness.Recorder.Storage.ShouldNotBeNull().Limits.CapBytes.ShouldBe(50 * Gb);

        await harness.Settings.SetSizeCapAsync(500, TestContext.Current.CancellationToken);
        await RecorderHarness.UntilAsync(() => harness.Recorder.Storage?.Limits.CapBytes == 500 * Gb, "the new cap");
        Has(harness, Newest).ShouldBeTrue();
    }

    [Fact]
    public async Task Under_the_floor_at_launch_the_oldest_Temporary_Runs_go_until_there_is_room_and_Saved_Runs_stay()
    {
        await using var harness = await RecorderHarness.StartedAsync(On, harness =>
        {
            Holding((Kept, 0, 200, true), (Oldest, 1, 5, false), (Middle, 2, 5, false), (Newest, 3, 5, false))(harness);
            harness.Recordings.FreeBytes = 8 * Gb; // the floor is 10
        });

        Has(harness, Oldest).ShouldBeFalse();
        Has(harness, Middle).ShouldBeTrue("one Run's 5 GB lifts the free space to 13 GB, over the floor");
        Has(harness, Kept).ShouldBeTrue();
        var storage = harness.Recorder.Storage.ShouldNotBeNull();
        storage.FreeBytes.ShouldBe(13 * Gb);
        storage.FloorUnmet.ShouldBeFalse();
    }

    [Fact]
    public async Task Under_the_floor_with_no_Temporary_Run_left_the_storage_says_so()
    {
        await using var harness = await RecorderHarness.StartedAsync(On, harness =>
        {
            Holding((Kept, 0, 200, true))(harness);
            harness.Recordings.FreeBytes = 8 * Gb;
        });

        var storage = harness.Recorder.Storage.ShouldNotBeNull();
        storage.FloorUnmet.ShouldBeTrue();
        storage.FreeBytes.ShouldBe(8 * Gb);
        Has(harness, Kept).ShouldBeTrue();
    }

    [Fact]
    public async Task A_finished_Recording_is_followed_by_a_prune()
    {
        await using var harness = await RecorderHarness.StartedWithCaptureAsync(Holding((Oldest, 1, 60, false)));
        var lines = RecorderHarness.LinesOf(FixtureRuns.Voidscar);
        await harness.PlayAsync(lines.Take(3000).ToArray());
        await RecorderHarness.UntilAsync(() => harness.Capture.Begun.Count == 1, "the recording to begin");
        var recording = harness.Capture.Begun.Single().Run;
        harness.Recordings.AddVideo(Folder(harness), recording.Value + ".mp4", 60 * Gb); // what the engine writes
        Has(harness, Oldest).ShouldBeTrue("60 GB is within the cap, and the key is not a Run yet");

        await harness.PlayAsync(lines.Skip(3000).ToArray(), openFile: false);
        harness.Time.Advance(TimeSpan.FromSeconds(8));
        await RecorderHarness.UntilAsync(() => Has(harness, recording) && !Has(harness, Oldest), "the new Run, and the old one gone: 120 GB is over the 100 GB cap");

        HasVideo(harness, recording).ShouldBeTrue();
        harness.Library.Runs.ShouldHaveSingleItem().IsTemporary.ShouldBeTrue();
    }

    [Fact]
    public async Task While_a_key_records_under_the_floor_the_oldest_Temporary_Run_goes_and_recording_goes_on()
    {
        await using var harness = await RecorderHarness.StartedWithCaptureAsync(Holding((Oldest, 1, 30, false)));
        var lines = RecorderHarness.LinesOf(FixtureRuns.Voidscar);
        await harness.PlayAsync(lines.Take(3000).ToArray());
        await RecorderHarness.UntilAsync(() => harness.Capture.Begun.Count == 1, "the recording to begin");

        harness.Recordings.FreeBytes = 5 * Gb;
        harness.Time.Advance(TimeSpan.FromSeconds(6));
        await RecorderHarness.UntilAsync(() => !Has(harness, Oldest), "the Temporary Run to go");

        harness.Recordings.FreeBytes.ShouldBe(35 * Gb);
        harness.Capture.Ended.ShouldBeEmpty("the key is still being recorded");
        harness.Recorder.Current.ShouldBeOfType<RecorderStatus.Recording>();
    }

    [Fact]
    public async Task Under_the_floor_with_nothing_to_delete_the_key_still_records_with_the_floor_unmet()
    {
        await using var harness = await RecorderHarness.StartedWithCaptureAsync();
        var lines = RecorderHarness.LinesOf(FixtureRuns.Voidscar);
        harness.Recordings.FreeBytes = 5 * Gb;

        await harness.PlayAsync(lines.Take(3000).ToArray());
        await RecorderHarness.UntilAsync(() => harness.Capture.Begun.Count == 1, "the key to record");
        harness.Time.Advance(TimeSpan.FromSeconds(6));
        await RecorderHarness.UntilAsync(() => harness.Recorder.Storage is { FloorUnmet: true }, "the floor to be unmet");

        harness.Capture.Ended.ShouldBeEmpty("5 GB is under the floor, not under 2 GB: nothing stops");
        await harness.PlayAsync(lines.Skip(3000).ToArray(), openFile: false);
        harness.Time.Advance(TimeSpan.FromSeconds(8));
        await RecorderHarness.UntilAsync(() => harness.Library.Runs.Count == 1, "the Run");
        harness.Library.Runs.Single().Video.ShouldBeOfType<VideoState.Recorded>();
    }

    [Fact]
    public async Task Under_2_GB_free_the_video_stops_cleanly_and_the_Run_is_partial_with_the_key_still_logged()
    {
        await using var harness = await RecorderHarness.StartedWithCaptureAsync();
        harness.Trimmer.Duration = FootageTime.FromSeconds(900);
        var lines = RecorderHarness.LinesOf(FixtureRuns.Voidscar);
        await harness.PlayAsync(lines.Take(3000).ToArray());
        await RecorderHarness.UntilAsync(() => harness.Capture.Begun.Count == 1, "the recording to begin");

        harness.Recordings.FreeBytes = 1 * Gb;
        harness.Time.Advance(TimeSpan.FromSeconds(6));
        await RecorderHarness.UntilAsync(() => harness.Capture.Ended.Count == 1, "the video to stop");
        harness.Recorder.Current.ShouldBeOfType<RecorderStatus.Recording>("the key goes on being followed");

        await harness.PlayAsync(lines.Skip(3000).ToArray(), openFile: false);
        harness.Time.Advance(TimeSpan.FromSeconds(8));
        await RecorderHarness.UntilAsync(() => harness.Library.Runs.Count == 1, "the Run");

        var run = harness.Library.Runs.Single();
        run.Summary.Outcome.ShouldBe(new Outcome.Timed());
        run.Video.ShouldBe(new VideoState.Partial(FootageTime.FromSeconds(900), "disk full"));
        run.Footage.ShouldHaveSingleItem().Locator.ShouldBe(new FootageLocator.Local(run.Id.Value + ".mp4"));
        harness.Capture.Ended.ShouldBe([run.Id], "the video was stopped once, when room ran out, and not again at the key's end");
    }

    [Fact]
    public async Task Under_2_GB_free_the_oldest_Temporary_Runs_go_first_and_the_video_stops_only_if_that_is_not_enough()
    {
        await using var harness = await RecorderHarness.StartedWithCaptureAsync(Holding((Oldest, 1, 30, false)));
        var lines = RecorderHarness.LinesOf(FixtureRuns.Voidscar);
        await harness.PlayAsync(lines.Take(3000).ToArray());
        await RecorderHarness.UntilAsync(() => harness.Capture.Begun.Count == 1, "the recording to begin");

        harness.Recordings.FreeBytes = 1 * Gb;
        harness.Time.Advance(TimeSpan.FromSeconds(6));
        await RecorderHarness.UntilAsync(() => !Has(harness, Oldest), "the Temporary Run to go");

        harness.Capture.Ended.ShouldBeEmpty("31 GB free is room enough to go on");
    }

    [Fact]
    public async Task The_Recording_in_progress_is_never_deleted_by_a_prune()
    {
        await using var harness = await RecorderHarness.StartedWithCaptureAsync(Holding((Oldest, 1, 30, false)));
        var lines = RecorderHarness.LinesOf(FixtureRuns.Voidscar);
        await harness.PlayAsync(lines.Take(3000).ToArray());
        await RecorderHarness.UntilAsync(() => harness.Capture.Begun.Count == 1, "the recording to begin");
        var video = harness.Capture.Begun.Single().Run.Value + ".mp4";
        harness.Recordings.AddVideo(Folder(harness), video, 300 * Gb);
        harness.Recordings.AddVideo(Folder(harness), ScriptedCaptureEngine.WrittenAs(harness.Capture.Begun.Single().Run), 300 * Gb);

        await harness.Settings.SetSizeCapAsync(1, TestContext.Current.CancellationToken);
        await RecorderHarness.UntilAsync(() => !Has(harness, Oldest), "the Temporary Run to go");

        harness.Recordings.Videos.ShouldContainKey((Folder(harness), video));
        harness.Recordings.Videos.ShouldContainKey((Folder(harness), ScriptedCaptureEngine.WrittenAs(harness.Capture.Begun.Single().Run)));
    }

    [Fact]
    public async Task A_Run_the_user_Saves_while_a_pass_is_under_way_is_not_deleted()
    {
        await using var harness = await RecorderHarness.StartedAsync(
            new RecorderSettings(),
            Holding((Oldest, 1, 60, false), (Middle, 2, 30, false)));
        harness.Recorder.Storage.ShouldNotBeNull();

        // The pass has listed the folder and chosen the oldest when the user clicks Save on it.
        harness.Recordings.AfterNextListing = () => harness.Library.SetSavedAsync(Oldest, true, TestContext.Current.CancellationToken).GetAwaiter().GetResult();
        await harness.Settings.SetSizeCapAsync(70, TestContext.Current.CancellationToken);
        await RecorderHarness.UntilAsync(() => harness.Recorder.Storage?.Limits.CapBytes == 70 * Gb, "the new cap to be acted on");

        Has(harness, Oldest).ShouldBeTrue("Saved runs are never deleted to make room");
        HasVideo(harness, Oldest).ShouldBeTrue();
        harness.Library.Runs.Single(run => run.Id == Oldest).IsTemporary.ShouldBeFalse();
    }

    [Fact]
    public async Task Without_the_free_space_the_cap_still_applies_and_there_is_no_space_line()
    {
        await using var harness = await RecorderHarness.StartedAsync(On, harness =>
        {
            Holding((Oldest, 1, 60, false), (Middle, 2, 60, false))(harness);
            harness.Recordings.FreeSpaceUnknown = true;
        });

        Has(harness, Oldest).ShouldBeFalse("120 GB is over the cap, whether or not the free space can be told");
        Has(harness, Middle).ShouldBeTrue();
        harness.Recorder.Storage.ShouldBeNull();
    }

    [Fact]
    public async Task A_change_that_is_not_the_cap_or_the_floor_does_not_prune()
    {
        await using var harness = await RecorderHarness.StartedAsync(On, Holding((Oldest, 1, 30, false)));
        var asked = harness.Recordings.FreeSpaceAsked.Count;

        // A Run Saved, a Run added, and a setting that is neither the cap nor the floor.
        await harness.Library.SetSavedAsync(Oldest, true, TestContext.Current.CancellationToken);
        await harness.Library.SetSavedAsync(Oldest, false, TestContext.Current.CancellationToken);
        await harness.Settings.SetAutoRecordAsync(false, TestContext.Current.CancellationToken);
        await harness.Recorder.StopAsync(TestContext.Current.CancellationToken); // after every change before it has been followed

        harness.Recordings.FreeSpaceAsked.Count.ShouldBe(asked);
    }
}
