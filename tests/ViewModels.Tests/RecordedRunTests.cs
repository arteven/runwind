using Microsoft.Extensions.Logging.Abstractions;
using Runwind.Core.Library;
using Runwind.Core.Replay;
using Runwind.Core.Runs;
using Runwind.Core.WarcraftLogs;
using Runwind.Testing;
using Runwind.ViewModels.Replay;
using Runwind.ViewModels.Status;
using Shouldly;

namespace Runwind.ViewModels.Tests;

// The recorded sample Runs through the ViewModels over the real Core: the Library lists them, the Replay opens them from their
// Log slice, and the Footage, which Runwind can't play yet, is unavailable while the Replay runs along the Log.
public class RecordedRunTests
{
    private readonly Harness _harness;
    private readonly ShellViewModel _shell;

    public RecordedRunTests()
    {
        var session = new WarcraftLogsSession(new InMemoryWarcraftLogsAuthSource(TimeProvider.System), new InMemoryCredentialsStore(), TimeProvider.System, NullLogger<WarcraftLogsSession>.Instance);
        _harness = new Harness(session);
        _shell = new ShellViewModel(session, _harness.Library, _harness.NewSettings(session), new StatusBarViewModel(session, _harness.Budget, _harness.Time, new AppInfo("0.1.0"), _harness.GameDataView, _harness.ToolsView), _harness.Replays, _harness.ViewSettings, _harness.GameData, _harness.RunLibrary, _harness.ToolSession, _harness.Footage);
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private async Task<RunRecord> KeepAsync(RecordedFixtureRun fixture, Outcome? outcome = null)
    {
        var workflow = new AddRecordedRunWorkflow(new RunFactsReaderRegistry([new RecordedRunFactsReader()]), _harness.RunLibrary, NullLogger<AddRecordedRunWorkflow>.Instance);
        var added = await workflow.AddAsync(new RecordedRun(fixture.Id, FixtureRuns.ReadSlice(fixture), fixture.FootageFile, new VideoState.Recorded(), outcome), Cancel);
        return added.ShouldBeOfType<AddRecordedRunOutcome.Created>().Run;
    }

    [Fact]
    public async Task A_recorded_Run_lists_with_no_timer_the_outcome_as_text_and_its_Footage_as_Recorded()
    {
        await KeepAsync(FixtureRuns.Voidscar);
        await KeepAsync(FixtureRuns.MurderRow);

        var rows = _harness.Library.Runs;

        rows.Select(row => row.DungeonLevel).ShouldBe(["Murder Row +18", "Voidscar Arena +16"], ignoreOrder: true);
        var voidscar = rows.Single(row => row.DungeonLevel == "Voidscar Arena +16");
        voidscar.OutcomeText.ShouldBe("Timed");
        voidscar.IsOutcomeMuted.ShouldBeFalse();
        voidscar.Clear.ShouldBe("27:53");
        voidscar.HasTimer.ShouldBeFalse();
        voidscar.Date.ShouldBe("Dec 15");
        voidscar.HealerName.ShouldBe("Healer1");
        voidscar.Party.Split("  ").Order().ShouldBe(["Dps1", "Dps2", "Dps3", "Tank1"]);
        voidscar.FootagePlatforms.ShouldBe("Recorded");
        voidscar.ShowsNoLog.ShouldBeFalse();
        var murderRow = rows.Single(row => row.DungeonLevel == "Murder Row +18");
        murderRow.OutcomeText.ShouldBe("Abandoned");
        murderRow.IsOutcomeMuted.ShouldBeTrue();
        murderRow.HasTimer.ShouldBeFalse();
    }

    [Fact]
    public async Task A_recorded_Run_menu_offers_neither_Refresh_nor_the_Log_items_which_have_nothing_to_fetch_from()
    {
        await KeepAsync(FixtureRuns.Voidscar);
        await _shell.StartAsync(Cancel);
        var row = _harness.Library.Runs.Single();

        row.ShowsRefresh.ShouldBeFalse();
        row.ShowsLogItems.ShouldBeFalse();

        row.OpenCommand.Execute(null);
        var replay = _shell.CurrentScreen.ShouldBeOfType<ReplayViewModel>();
        await replay.LoadTask;

        replay.ShowsRefresh.ShouldBeFalse();
        replay.ShowsLogItems.ShouldBeFalse();
    }

    [Fact]
    public async Task A_recorded_Run_is_never_merged_with_a_Raider_IO_Run_of_the_same_key()
    {
        // The same dungeon and level as the recording, kept first from Raider.IO.
        var listing = new RaiderIoRunJson { Dungeon = "Voidscar Arena", Level = 16 };
        _harness.Know(listing);
        await _shell.StartAsync(Cancel);
        _harness.Library.Link = listing.Link;
        await _harness.Library.OpenCommand.ExecuteAsync(null);
        var fromRaiderIo = _harness.RunLibrary.Runs.Single();

        var run = await KeepAsync(FixtureRuns.Voidscar);

        _harness.RunLibrary.Runs.Count.ShouldBe(2);
        _harness.RunLibrary.Find(fromRaiderIo.Origin).ShouldBe(fromRaiderIo);
        _harness.RunLibrary.Find(run.Origin).ShouldBe(run);
        run.Origin.ShouldBe(new RunOrigin.Recorded(run.Id));
        run.Origin.ShouldNotBe(new RunOrigin.Recorded(RunId.New(TimeProvider.System)));
    }

    [Fact]
    public async Task A_recorded_Run_opens_in_the_Replay_with_the_party_deaths_Pulls_and_no_Footage_to_play()
    {
        await KeepAsync(FixtureRuns.Voidscar);
        await _shell.StartAsync(Cancel);
        _harness.Library.Runs.Single().OpenCommand.Execute(null);

        var replay = _shell.CurrentScreen.ShouldBeOfType<ReplayViewModel>();
        await replay.LoadTask;

        replay.ErrorMessage.ShouldBeNull();
        replay.Title.ShouldBe("Voidscar Arena +16");
        replay.OutcomeText.ShouldBe("Timed");
        replay.Subtitle.ShouldBe("Dec 15 · Clear 27:53");
        var model = replay.Model.ShouldNotBeNull();
        model.Pulls.Where(pull => pull.Kind == PullKind.Boss).Select(pull => pull.Name).Distinct().Order().ShouldBe(["Atroxus", "Charonus", "Taz'Rah"]);
        model.Party.Sum(lane => lane.Events.Count(item => item is PartyEvent.Death)).ShouldBe(8);
        replay.Footage.Items.Single().Pov.ShouldBe("Healer1");
        replay.Footage.Items.Single().Platform.ShouldBe("Recorded");
    }

    [Fact]
    public async Task The_Tracked_player_of_a_recorded_Run_is_the_healer()
    {
        await KeepAsync(FixtureRuns.MurderRow);
        await _shell.StartAsync(Cancel);
        _harness.Library.Runs.Single().OpenCommand.Execute(null);

        var replay = _shell.CurrentScreen.ShouldBeOfType<ReplayViewModel>();
        await replay.LoadTask;

        replay.Model.ShouldNotBeNull().Party.Length.ShouldBe(5);
        TrackedPlayers.IsTracked(_harness.RunLibrary.Runs.Single(), _harness.RunLibrary.Runs.Single().Summary.Roster.Single(member => member.Role == PartyRole.Healer)).ShouldBeTrue();
        TrackedPlayers.IsTracked(_harness.RunLibrary.Runs.Single(), _harness.RunLibrary.Runs.Single().Summary.Roster.Single(member => member.Role == PartyRole.Tank)).ShouldBeFalse();
    }
}
