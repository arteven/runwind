using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Runwind.Core.CombatLog;
using Runwind.Core.Footage;
using Runwind.Core.Library;
using Runwind.Core.Logs;
using Runwind.Core.Runs;
using Runwind.Core.Time;
using Runwind.Testing;
using Shouldly;

namespace Runwind.Core.Tests;

public class AddRecordedRunWorkflowTests
{
    private readonly InMemoryLibraryStore _store = new();
    private readonly FakeLogger<AddRecordedRunWorkflow> _logger = new();

    private AddRecordedRunWorkflow Workflow() => new(
        new RunFactsReaderRegistry([new RaiderIoRunFactsReader(), new RecordedRunFactsReader()]),
        new RunLibrary(_store, new FakeLogger<RunLibrary>()),
        _logger);

    private static RecordedRun Recording(RecordedFixtureRun fixture, VideoState? video = null, Outcome? outcome = null) =>
        new(fixture.Id, FixtureRuns.ReadSlice(fixture), fixture.FootageFile, video ?? new VideoState.Recorded(), outcome);

    [Fact]
    public async Task A_finished_Recording_is_kept_as_a_Run_whose_Log_is_its_slice()
    {
        var outcome = await Workflow().AddAsync(Recording(FixtureRuns.Voidscar), TestContext.Current.CancellationToken);

        var run = outcome.ShouldBeOfType<AddRecordedRunOutcome.Created>().Run;
        run.Id.ShouldBe(FixtureRuns.Voidscar.Id);
        run.Origin.ShouldBe(new RunOrigin.Recorded(FixtureRuns.Voidscar.Id));
        run.Log.ShouldBe(new LogLocator.Local());
        run.Summary.HasLog.ShouldBeTrue();
        run.Summary.Dungeon.ShouldBe("Voidscar Arena");
        run.Summary.Level.ShouldBe(16);
        run.Summary.Region.ShouldBeEmpty();
        run.Summary.Timer.ShouldBeNull();
        run.Summary.Outcome.ShouldBe(new Outcome.Timed());
        run.Video.ShouldBe(new VideoState.Recorded());
        var footage = run.Footage.ShouldHaveSingleItem();
        footage.Locator.ShouldBe(new FootageLocator.Local(FixtureRuns.Voidscar.FootageFile));
        footage.Pov.ShouldBe("Healer1");
        footage.Sync.ShouldBeNull();
        _store.Runs.ShouldHaveSingleItem().ShouldBe(run);
        _store.LogFiles[run.Id].ShouldHaveSingleItem().Name.ShouldBe("slice");
    }

    [Fact]
    public async Task The_unit_the_game_flagged_as_mine_is_the_character_the_Run_was_played_as_with_or_without_a_video()
    {
        var withVideo = await Workflow().AddAsync(Recording(FixtureRuns.Voidscar), TestContext.Current.CancellationToken);
        var logOnly = await Workflow().AddAsync(Recording(FixtureRuns.MurderRow, new VideoState.NoVideo("none")) with { FootageFile = null }, TestContext.Current.CancellationToken);

        withVideo.ShouldBeOfType<AddRecordedRunOutcome.Created>().Run.Summary.PlayedAs.ShouldBe("Healer1");
        logOnly.ShouldBeOfType<AddRecordedRunOutcome.Created>().Run.Summary.PlayedAs.ShouldBe("Healer1");
    }

    [Theory]
    [InlineData(23_400)]
    [InlineData(-6_000)]
    public async Task A_Recording_with_a_clock_gives_its_Footage_a_Recorded_Sync_at_the_start_stamp(long startInVideoMs)
    {
        var recording = Recording(FixtureRuns.Voidscar) with { StartInVideo = new FootageTime(startInVideoMs) };

        var run = (await Workflow().AddAsync(recording, TestContext.Current.CancellationToken)).ShouldBeOfType<AddRecordedRunOutcome.Created>().Run;

        run.Footage.ShouldHaveSingleItem().Sync.ShouldBe(Sync.FromRecording(new FootageTime(startInVideoMs)));
    }

    [Fact]
    public async Task The_stop_rules_outcome_replaces_what_the_Log_says_when_it_says_nothing()
    {
        var outcome = await Workflow().AddAsync(Recording(FixtureRuns.MurderRow, outcome: new Outcome.Unknown(UnknownReason.GameClosed)), TestContext.Current.CancellationToken);

        outcome.ShouldBeOfType<AddRecordedRunOutcome.Created>().Run.Summary.Outcome.ShouldBe(new Outcome.Unknown(UnknownReason.GameClosed));
    }

    [Fact]
    public async Task A_Run_with_no_video_keeps_its_reason_and_names_no_Footage()
    {
        var recording = Recording(FixtureRuns.MurderRow, new VideoState.NoVideo("screen capture didn't start")) with { FootageFile = null };

        var run = (await Workflow().AddAsync(recording, TestContext.Current.CancellationToken)).ShouldBeOfType<AddRecordedRunOutcome.Created>().Run;

        run.Footage.ShouldBeEmpty();
        run.Video.ShouldBe(new VideoState.NoVideo("screen capture didn't start"));
    }

    [Fact]
    public async Task A_slice_with_no_key_is_unreadable_and_nothing_is_kept()
    {
        var recording = new RecordedRun(FixtureRuns.MurderRow.Id, "no key here\n"u8.ToArray(), null, new VideoState.NoVideo("none"));

        var outcome = await Workflow().AddAsync(recording, TestContext.Current.CancellationToken);

        outcome.ShouldBeOfType<AddRecordedRunOutcome.Unreadable>();
        _store.Runs.ShouldBeEmpty();
        _logger.Collector.GetSnapshot().ShouldContain(record => record.Level == LogLevel.Error);
    }

    [Fact]
    public async Task A_Library_that_cannot_keep_the_Run_is_reported_and_keeps_nothing()
    {
        _store.AddFailure = new IOException("disk full");

        var outcome = await Workflow().AddAsync(Recording(FixtureRuns.MurderRow), TestContext.Current.CancellationToken);

        outcome.ShouldBeOfType<AddRecordedRunOutcome.NotSaved>();
        _store.Runs.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_kept_Run_survives_being_written_and_read_back_as_a_run_file()
    {
        var run = (await Workflow().AddAsync(Recording(FixtureRuns.Voidscar, new VideoState.Partial(FootageTime.FromSeconds(760), "capture stopped")), TestContext.Current.CancellationToken))
            .ShouldBeOfType<AddRecordedRunOutcome.Created>().Run;

        var read = RunFileCodec.Current.Decode(RunFileCodec.Current.Encode(run)).ShouldBeOfType<RunFileRead.Read>().Run;

        read.Origin.ShouldBe(run.Origin);
        read.Log.ShouldBe(new LogLocator.Local());
        read.Video.ShouldBe(new VideoState.Partial(FootageTime.FromSeconds(760), "capture stopped"));
        read.Footage.ShouldBe(run.Footage);
        read.Summary.Timer.ShouldBeNull();
        read.Summary.Region.ShouldBeEmpty();
        read.Summary.Outcome.ShouldBe(new Outcome.Timed());
        read.Summary.Roster.Select(member => (member.Name, member.Role, member.Spec)).ShouldBe(run.Summary.Roster.Select(member => (member.Name, member.Role, member.Spec)));
    }
}
