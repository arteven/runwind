using Microsoft.Extensions.Logging.Abstractions;
using Runwind.Core.Footage;
using Runwind.Core.GameData;
using Runwind.Core.Library;
using Runwind.Core.Replay;
using Runwind.Core.Runs;
using Runwind.Core.Time;
using Runwind.Core.WarcraftLogs;
using Runwind.Testing;
using Runwind.ViewModels.Replay;
using Runwind.ViewModels.Status;
using Shouldly;

namespace Runwind.ViewModels.Tests;

// The recorded sample Runs through the ViewModels over the real Core: the Library lists them, the Replay opens them from their
// Log slice, and the Footage is a file in the recordings folder: found and played when it is there, unavailable when it is not.
public sealed class RecordedRunTests : IDisposable
{
    private readonly Harness _harness;
    private readonly ShellViewModel _shell;

    public RecordedRunTests()
    {
        var session = new WarcraftLogsSession(new InMemoryWarcraftLogsAuthSource(TimeProvider.System), new InMemoryCredentialsStore(), TimeProvider.System, NullLogger<WarcraftLogsSession>.Instance);
        // Out of reach until a test downloads: most Replays here are built with no game data.
        _harness = new Harness(session, gameData: true);
        _harness.GameDataSource.Offline = "offline";
        _harness.OmniCdSource.Offline = "offline";
        _harness.BossModsSource.Offline = "offline";
        _harness.MdtSource.Offline = "offline";
        _shell = new ShellViewModel(session, _harness.Library, _harness.NewSettings(session), new StatusBarViewModel(session, _harness.Budget, _harness.Time, new AppInfo("0.1.0"), _harness.GameDataView, _harness.ToolsView, _harness.RecorderView), _harness.Replays, _harness.ViewSettings, _harness.GameData, _harness.RunLibrary, _harness.ToolSession, _harness.Footage);
    }

    private readonly string _recordings = Directory.CreateTempSubdirectory("runwind-recordings-").FullName;

    public void Dispose() => Directory.Delete(_recordings, recursive: true);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private async Task<RunRecord> KeepAsync(RecordedFixtureRun fixture, Outcome? outcome = null, FootageTime? startInVideo = null)
    {
        var workflow = new AddRecordedRunWorkflow(new RunFactsReaderRegistry([new RecordedRunFactsReader()]), _harness.RunLibrary, NullLogger<AddRecordedRunWorkflow>.Instance);
        var added = await workflow.AddAsync(new RecordedRun(fixture.Id, FixtureRuns.ReadSlice(fixture), fixture.FootageFile, new VideoState.Recorded(), outcome, startInVideo), Cancel);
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
        voidscar.IsClearMuted.ShouldBeFalse();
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
        murderRow.IsClearMuted.ShouldBeTrue("an abandoned key's time is where it was left, not a clear");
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
        replay.Footage.Items.Single().IsUnavailable.ShouldBeTrue();
    }

    // A recorded Run's Log is a combat log, which names no icons: game data does, and the Replay asks for them.
    [Fact]
    public async Task A_recorded_Run_draws_the_spell_icons_game_data_names_and_asks_for_them()
    {
        await KeepAsync(FixtureRuns.Voidscar);
        await _shell.StartAsync(Cancel);
        _harness.Library.Runs.Single().OpenCommand.Execute(null);
        var replay = _shell.CurrentScreen.ShouldBeOfType<ReplayViewModel>();
        await replay.LoadTask;
        replay.Model.ShouldNotBeNull().Icons.ShouldBeEmpty("no game data yet");
        _harness.IconSource.Requests.ShouldBeEmpty();

        _harness.GameDataSource.Offline = null;
        _harness.GameDataSource.Files = FixtureGameData.Db2Tables();
        await _harness.GameData.UpdateAsync(Cancel);
        await replay.LoadTask;
        await replay.IconsTask;

        var flameShock = IconName.Of("spell_fire_flameshock").ShouldNotBeNull();
        replay.Model.ShouldNotBeNull().Icons[188389].ShouldBe(flameShock);
        _harness.IconSource.Requests.ShouldContain(flameShock);
        _harness.GameDataStore.Icons.ShouldContainKey(flameShock);
    }

    [Fact]
    public async Task The_Tracked_player_of_a_recorded_Run_is_the_healer()
    {
        await KeepAsync(FixtureRuns.MurderRow);
        await _shell.StartAsync(Cancel);
        _harness.Library.Runs.Single().OpenCommand.Execute(null);

        var replay = _shell.CurrentScreen.ShouldBeOfType<ReplayViewModel>();
        await replay.LoadTask;

        var model = replay.Model.ShouldNotBeNull();
        model.Party.Length.ShouldBe(5);
        var expanded = replay.Layout.Rows.Where(row => row.Row == TimelineRow.Lane && row.IsExpanded).Select(row => replay.Party.Lanes[row.Lane].Member.Role);
        expanded.ShouldBe([PartyRole.Healer]);
    }

    // The committed 2 s clip is the sample Run's Recording, in a recordings folder the Replay finds it in.
    private async Task<ReplayViewModel> ReplayWithRecordingAsync(FootageTime startInVideo, bool recordingIsThere = true)
    {
        var fixture = FixtureRuns.Voidscar;
        if (recordingIsThere)
        {
            var file = Path.Combine(_recordings, fixture.FootageFile);
            File.Copy(FixtureRuns.Clip, file);
            _harness.Player.AddFootage(new FootageSource.LocalFile(file), FootageTime.FromSeconds(2));
        }

        _harness.Resolver.RecordingsFolder = _recordings;
        await KeepAsync(fixture, startInVideo: startInVideo);
        await _shell.StartAsync(Cancel);
        _harness.Library.Runs.Single().OpenCommand.Execute(null);
        var replay = _shell.CurrentScreen.ShouldBeOfType<ReplayViewModel>();
        await replay.LoadTask;
        await replay.FootageTask;
        return replay;
    }

    [Fact]
    public async Task A_recorded_Run_opens_with_its_Footage_in_a_Recorded_Sync_and_Resync_turns_it_into_a_set_one()
    {
        // The clip begins 8.5 s after the key's start stamp, so Key start (+9 s) is 0.5 s into it.
        var replay = await ReplayWithRecordingAsync(new FootageTime(-8_500));

        replay.Footage.Items.Single().IsUnavailable.ShouldBeFalse();
        replay.Footage.ShowsVideo.ShouldBeTrue();
        var status = replay.SyncStatus.ShouldNotBeNull();
        status.State.ShouldBe(SyncState.Recorded);
        status.Title.ShouldBe("Synced from the recording");
        status.Detail.ShouldBe("From the recording's clock, good to about 0.2 s. Resync if it looks off.");
        replay.ShowsRecordedSync.ShouldBeTrue();
        replay.ShowsUnlinked.ShouldBeFalse();
        replay.CanRestoreSync.ShouldBeFalse();

        replay.ResyncCommand.Execute(null);
        replay.ShowsUnlinked.ShouldBeTrue();
        replay.SyncHereCommand.Execute(null);
        await replay.SyncSaveTask;

        replay.SyncStatus.ShouldNotBeNull().State.ShouldBe(SyncState.SetByUser);
        replay.ShowsRecordedSync.ShouldBeFalse();
        _harness.RunLibrary.Runs.Single().Footage.Single().Sync.ShouldNotBeNull().Origin.ShouldBe(SyncOrigin.Set);
    }

    [Fact]
    public async Task A_Recording_that_started_late_keeps_its_clock_Sync_and_plays_the_part_the_video_covers()
    {
        // The key's start stamp is 7 s before the video: dungeonstart is at -7 s, Key start is 2 s into the clip.
        var replay = await ReplayWithRecordingAsync(new FootageTime(-7_000));

        replay.ShowsRecordedSync.ShouldBeTrue();
        _harness.Player.Position.ShouldBe(new FootageTime(2_000));
        replay.Position.ShouldBe(LogTime.KeyStart);
        var sync = _harness.RunLibrary.Runs.Single().Footage.Single().Sync.ShouldNotBeNull();
        sync.Anchor.ShouldBe(new Anchor(new FootageTime(-7_000), LogTime.Zero));
    }

    [Fact]
    public async Task A_Log_time_before_the_late_Recording_began_puts_the_playhead_where_the_video_starts()
    {
        // Log time 3 s is 4 s before the video, which began 7 s after the key's start stamp.
        var replay = await ReplayWithRecordingAsync(new FootageTime(-7_000));

        replay.SeekTo(LogTime.FromSeconds(3));

        // The playhead comes to the Log time the video begins at: 7 s into the Log.
        replay.Position.ShouldBe(LogTime.FromSeconds(7));
        _harness.Player.Position.ShouldBe(new FootageTime(0));
    }

    [Fact]
    public async Task A_recording_that_is_not_in_the_recordings_folder_is_Footage_unavailable_and_the_Replay_runs_along_the_Log()
    {
        var replay = await ReplayWithRecordingAsync(new FootageTime(0), recordingIsThere: false);

        replay.Footage.Items.Single().IsUnavailable.ShouldBeTrue();
        replay.Footage.ShowsVideo.ShouldBeFalse();
        replay.ErrorMessage.ShouldBeNull();
    }
}
