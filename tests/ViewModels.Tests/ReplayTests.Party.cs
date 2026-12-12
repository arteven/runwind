using Runwind.Core.Replay;
using Runwind.Core.Settings;
using Runwind.Core.Time;
using Runwind.Testing;
using Runwind.ViewModels.Replay;
using Runwind.ViewModels.Status;
using Shouldly;

namespace Runwind.ViewModels.Tests;

// The party lanes of the Replay: deaths and Near-deaths, their tooltips, selection, stepping between
// them and the Near-death threshold. Run A's party and what happens to it are SampleLogs'.
public partial class ReplayTests
{
    private const int TankLane = 0;
    private const int HealerLane = 1;

    private static LogTime Seconds(double seconds) => new((long)(seconds * 1000));

    private static PartyEvent[] EventsOf(ReplayViewModel replay) => [.. replay.Party.Lanes.SelectMany(lane => lane.Events)];

    private static int NearDeaths(ReplayViewModel replay) => EventsOf(replay).OfType<PartyEvent.NearDeath>().Count();

    // Changes Near-death at in Settings and waits for the save and for the Replay it rebuilds.
    private async Task ChooseNearDeathAtAsync(ReplayViewModel replay, int percent)
    {
        _shell.Settings.NearDeathAt = NearDeathThreshold.FromPercent(percent);
        await _shell.Settings.SaveTask;
        await replay.LoadTask;
    }

    // The lanes

    [Fact]
    public async Task There_is_a_lane_for_each_party_member_tank_first_then_healer_then_DPS()
    {
        var replay = await ReplayOfRunAAsync();

        replay.Party.Lanes.Select(lane => lane.Member.Name).ShouldBe(["Tank1", "Healer1", "Dps1", "Dps2", "Dps3"]);
        replay.Layout.Rows.Where(row => row.Row == TimelineRow.Lane).Select(row => (row.Label, row.Sublabel))
            .ShouldBe([("Tank1", "Tank"), ("Healer1", "Healer"), ("Dps1", "DPS"), ("Dps2", "DPS"), ("Dps3", "DPS")]);
        replay.Party.Lanes.ShouldAllBe(lane => lane.Gap == LaneGap.None);
    }

    [Fact]
    public async Task Run_A_has_five_Near_deaths_at_10_percent_four_of_them_the_healers_on_Nalorakk()
    {
        var replay = await ReplayOfRunAAsync();

        NearDeaths(replay).ShouldBe(5);
        replay.Party.Lanes[HealerLane].Events.OfType<PartyEvent.NearDeath>().Count(near => near.Source == "Nalorakk").ShouldBe(4);
        replay.Party.Lanes[TankLane].Events.ShouldHaveSingleItem().ShouldBeOfType<PartyEvent.NearDeath>().Time.ShouldBe(Seconds(450));
    }

    [Fact]
    public async Task Both_healer_deaths_show_on_the_healer_lane_and_cross_all_lanes()
    {
        var replay = await ReplayOfRunAAsync();

        replay.Party.Lanes[HealerLane].Events.OfType<PartyEvent.Death>().Select(death => death.Time).ShouldBe([Seconds(481), Seconds(961)]);
        replay.Party.DeathTimes(LogTime.Zero, replay.Model.ShouldNotBeNull().End).ShouldBe([Seconds(481), Seconds(961)]);
        replay.Party.DeathTimes(Seconds(900), Seconds(1000)).ShouldBe([Seconds(961)]);
        replay.Party.Visible(HealerLane, Seconds(470), Seconds(490)).ShouldHaveSingleItem().Time.ShouldBe(Seconds(481));
    }

    [Fact]
    public async Task A_player_the_Log_does_not_name_has_a_lane_that_says_so()
    {
        var run = new RaiderIoRunJson
        {
            Season = "season-design-1",
            Id = 1001,
            ClearTime = new TimeSpan(0, 28, 27),
            Roster = [new("Tank1", "tank", "Protection", "Paladin"), new("Renamed", "healer", "Holy", "Priest")],
        };
        _harness.Know(run);

        await StartAsync();
        await OpenRunAsync(run, _runALogLink);
        Library.Runs.Single().OpenCommand.Execute(null);
        var replay = _shell.CurrentScreen.ShouldBeOfType<ReplayViewModel>();
        await replay.LoadTask;

        replay.Layout.Rows.Where(row => row.Row == TimelineRow.Lane).Select(row => (row.Label, row.Warning))
            .ShouldBe([("Tank1", null), ("Renamed", new MarkTooltip("Not in this Log", "Deaths and Near-deaths are unknown"))]);
    }

    // As a Log downloaded before Runwind asked for the report's actors was saved.
    [Fact]
    public async Task A_Log_saved_without_player_names_says_so_on_every_lane()
    {
        _harness.KnowLogOf(RunA, playerNames: false);

        var replay = await ReplayOfRunAAsync();

        var warnings = replay.Layout.Rows.Where(row => row.Row == TimelineRow.Lane).Select(row => row.Warning).ToList();
        warnings.Count.ShouldBe(replay.Party.Lanes.Length);
        warnings.ShouldAllBe(warning => warning == new MarkTooltip("Log saved without player names", "Deaths and Near-deaths are unknown"));
    }

    // Tooltips and selection

    [Fact]
    public async Task A_death_tooltip_says_what_killed_whom_and_when_from_Key_start()
    {
        var replay = await ReplayOfRunAAsync();

        var tip = replay.HitTest(TimelineRow.Lane, Seconds(482), TimeSpan.FromSeconds(2), HealerLane).ShouldNotBeNull();

        tip.Title.ShouldBe("Death");
        tip.Detail.ShouldBe("Crushing Smash · 7:52.0\nTerritorial Matriarch → Healer1");
        replay.HitTest(TimelineRow.Lane, Seconds(482), TimeSpan.FromSeconds(2), TankLane).ShouldBeNull();
    }

    [Fact]
    public async Task A_Near_death_tooltip_adds_the_health_reached_and_the_threshold()
    {
        var replay = await ReplayOfRunAAsync();

        var tip = replay.HitTest(TimelineRow.Lane, Seconds(1371), TimeSpan.FromSeconds(2), HealerLane).ShouldNotBeNull();

        tip.Title.ShouldBe("Near-death: 6.5% health (threshold 10%)");
        tip.Detail.ShouldBe("Primal Roar · 22:42.0\nNalorakk → Healer1");
    }

    [Fact]
    public async Task Clicking_a_mark_selects_it_and_it_stays_selected_while_playing()
    {
        var replay = await ReplayOfRunAAsync();

        replay.Click(Seconds(481), TimelineRow.Lane, HealerLane, TimeSpan.FromSeconds(2));

        var selected = replay.Selected.ShouldBeOfType<PartyEvent.Death>();
        selected.Time.ShouldBe(Seconds(481));
        replay.Position.ShouldBe(Seconds(481));
        replay.TogglePlayCommand.Execute(null);
        _harness.Time.Advance(TimeSpan.FromSeconds(2));
        replay.SeekForwardCommand.Execute(null);
        replay.Selected.ShouldBe(selected);

        replay.Click(Seconds(600), TimelineRow.Lane, HealerLane, TimeSpan.FromSeconds(2));
        replay.Selected.ShouldBeNull();
        replay.Position.ShouldBe(Seconds(600));
    }

    // Stepping

    [Fact]
    public async Task Next_steps_through_every_death_and_Near_death_of_the_party_landing_3_seconds_early()
    {
        var replay = await ReplayOfRunAAsync();

        var landings = new List<(LogTime, LogTime)>();
        for (var step = 0; step < 7; step++)
        {
            replay.NextEventCommand.Execute(null);
            landings.Add((replay.Position, replay.Selected.ShouldNotBeNull().Time));
        }

        landings.ShouldBe(new[] { 450, 481, 961, 1350, 1371, 1395, 1410 }.Select(at => (Seconds(at - 3), Seconds(at))).ToList());
        replay.Note.IsShown.ShouldBeFalse();
    }

    [Fact]
    public async Task Previous_steps_back_from_the_playhead()
    {
        var replay = await ReplayOfRunAAsync();
        replay.SeekTo(Seconds(1000));

        replay.PreviousEventCommand.Execute(null);
        replay.Position.ShouldBe(Seconds(958));
        replay.PreviousEventCommand.Execute(null);
        replay.Position.ShouldBe(Seconds(478));
    }

    [Theory]
    [InlineData(477.4, 478, 447)] // More than half a second before the landing point: it is still ahead.
    [InlineData(477.6, 958, 447)]
    [InlineData(478.4, 958, 447)]
    [InlineData(478.6, 958, 478)] // More than half a second past it: previous goes back to it.
    public async Task A_step_skips_a_landing_point_within_half_a_second_of_the_playhead(double from, double next, double previous)
    {
        var replay = await ReplayOfRunAAsync();

        replay.SeekTo(Seconds(from));
        replay.NextEventCommand.Execute(null);
        replay.Position.ShouldBe(Seconds(next));

        replay.SeekTo(Seconds(from));
        replay.PreviousEventCommand.Execute(null);
        replay.Position.ShouldBe(Seconds(previous));
    }

    [Fact]
    public async Task A_step_keeps_the_play_state_and_brings_the_view_to_where_it_lands()
    {
        var replay = await ReplayOfRunAAsync();
        replay.SeekTo(Seconds(900));
        replay.TogglePlayCommand.Execute(null);

        replay.NextEventCommand.Execute(null);

        replay.IsPlaying.ShouldBeTrue();
        replay.Position.ShouldBe(Seconds(958));
        replay.Position.ShouldBeInRange(replay.ViewStart, replay.ViewStart + replay.ViewSpan);

        replay.TogglePlayCommand.Execute(null);
        replay.PreviousEventCommand.Execute(null);
        replay.IsPlaying.ShouldBeFalse();
        replay.Position.ShouldBeInRange(replay.ViewStart, replay.ViewStart + replay.ViewSpan);
    }

    [Fact]
    public async Task At_either_end_nothing_moves_and_a_note_fades()
    {
        var replay = await ReplayOfRunAAsync();

        replay.PreviousEventCommand.Execute(null);

        replay.Position.ShouldBe(LogTime.KeyStart);
        replay.Selected.ShouldBeNull();
        replay.Note.IsShown.ShouldBeTrue();
        replay.Note.Text.ShouldBe("No earlier death or Near-death");
        _harness.Time.Advance(TimeSpan.FromMilliseconds(1400));
        replay.Note.IsShown.ShouldBeTrue();
        _harness.Time.Advance(TimeSpan.FromMilliseconds(200));
        replay.Note.IsShown.ShouldBeFalse();

        replay.SeekTo(Seconds(1500));
        replay.NextEventCommand.Execute(null);
        replay.Position.ShouldBe(Seconds(1500));
        replay.Note.IsShown.ShouldBeTrue();
        replay.Note.Text.ShouldBe("No later death or Near-death");
    }

    [Fact]
    public async Task A_note_shown_again_stays_its_full_time_from_then()
    {
        var replay = await ReplayOfRunAAsync();
        replay.PreviousEventCommand.Execute(null);
        _harness.Time.Advance(TimeSpan.FromSeconds(1));

        replay.PreviousEventCommand.Execute(null);
        _harness.Time.Advance(TimeSpan.FromSeconds(1));

        replay.Note.IsShown.ShouldBeTrue();
    }

    // Near-death at

    [Fact]
    public async Task Changing_Near_death_at_rebuilds_the_open_Run_keeping_the_playhead_and_the_view()
    {
        var replay = await ReplayOfRunAAsync();
        replay.Click(Seconds(481), TimelineRow.Lane, HealerLane, TimeSpan.FromSeconds(2));
        replay.Pan(TimeSpan.FromSeconds(10));
        var (position, view, model) = (replay.Position, replay.ViewStart, replay.Model);
        _shell.StatusBar.OpenSettingsCommand.Execute(null);

        await ChooseNearDeathAtAsync(replay, 5);

        NearDeaths(replay).ShouldBe(1);
        replay.Model.ShouldNotBeSameAs(model);
        replay.Position.ShouldBe(position);
        replay.ViewStart.ShouldBe(view);
        replay.Selected.ShouldBeOfType<PartyEvent.Death>().Time.ShouldBe(Seconds(481));
        replay.IsLoading.ShouldBeFalse();
        _harness.ViewSettingsStore.Saved.NearDeathAt.ShouldBe(5);

        _shell.Settings.BackCommand.Execute(null);
        _shell.CurrentScreen.ShouldBeSameAs(replay);
    }

    [Fact]
    public async Task The_steps_and_tooltips_use_the_new_Near_deaths()
    {
        var replay = await ReplayOfRunAAsync();

        await ChooseNearDeathAtAsync(replay, 5);
        replay.SeekTo(Seconds(1000));
        replay.NextEventCommand.Execute(null);

        replay.Position.ShouldBe(Seconds(1407));
        replay.HitTest(TimelineRow.Lane, Seconds(1410), TimeSpan.FromSeconds(2), HealerLane).ShouldNotBeNull().Title.ShouldBe("Near-death: 4% health (threshold 5%)");
    }

    [Fact]
    public async Task A_selected_Near_death_that_the_new_threshold_drops_is_no_longer_selected()
    {
        var replay = await ReplayOfRunAAsync();
        replay.Click(Seconds(450), TimelineRow.Lane, TankLane, TimeSpan.FromSeconds(2));
        replay.Selected.ShouldNotBeNull();

        await ChooseNearDeathAtAsync(replay, 5);

        replay.Selected.ShouldBeNull();
    }

    [Fact]
    public async Task A_rebuild_shows_a_ring_only_after_a_second_and_keeps_the_timeline_until_the_new_one_is_in()
    {
        var replay = await ReplayOfRunAAsync();
        var model = replay.Model;
        var gate = new TaskCompletionSource();
        _harness.Store.ReadLogGate = gate.Task;

        _shell.Settings.NearDeathAt = NearDeathThreshold.FromPercent(20);

        _harness.Time.Advance(TimeSpan.FromMilliseconds(999));
        replay.IsLoading.ShouldBeFalse();
        _harness.Time.Advance(TimeSpan.FromMilliseconds(2));
        await WaitUntilAsync(() => replay.IsLoading);
        replay.Model.ShouldBeSameAs(model);
        replay.ShowsTimeline.ShouldBeTrue();

        gate.SetResult();
        await replay.LoadTask;
        replay.IsLoading.ShouldBeFalse();
        replay.Model.ShouldNotBeNull().NearDeathAt.Percent.ShouldBe(20);
    }

    [Fact]
    public async Task A_rebuild_that_fails_keeps_the_old_timeline_and_says_why()
    {
        var replay = await ReplayOfRunAAsync();
        var model = replay.Model;
        _harness.Store.ReadLogFailure = new IOException("disk gone");

        await ChooseNearDeathAtAsync(replay, 5);

        replay.Model.ShouldBeSameAs(model);
        replay.ErrorMessage.ShouldBeNull();
        replay.RebuildError.ShouldBe("Runwind can't read this Run's Log. Details are in the log.");

        _harness.Store.ReadLogFailure = null;
        await ChooseNearDeathAtAsync(replay, 20);
        replay.RebuildError.ShouldBeNull();
    }

    [Fact]
    public async Task Near_death_at_is_remembered_after_a_restart()
    {
        var replay = await ReplayOfRunAAsync();
        await ChooseNearDeathAtAsync(replay, 5);
        replay.BackCommand.Execute(null);

        var library = _harness.Restart();
        var shell = new ShellViewModel(_session, library, new SettingsViewModel(_session, _harness.ViewSettings), new StatusBarViewModel(_session, _harness.Budget, _harness.Time, new AppInfo("0.1.0")), _harness.Replays, _harness.ViewSettings);
        await shell.StartAsync(Cancel);
        library.Runs.Single().OpenCommand.Execute(null);
        var reopened = shell.CurrentScreen.ShouldBeOfType<ReplayViewModel>();
        await reopened.LoadTask;

        shell.Settings.NearDeathAt.ShouldNotBeNull().Percent.ShouldBe(5);
        NearDeaths(reopened).ShouldBe(1);
    }

    [Fact]
    public async Task A_setting_that_cannot_be_saved_still_applies_and_Settings_says_so()
    {
        var replay = await ReplayOfRunAAsync();
        _harness.ViewSettingsStore.SaveFailure = new UnauthorizedAccessException("read-only");

        await ChooseNearDeathAtAsync(replay, 5);

        NearDeaths(replay).ShouldBe(1);
        _shell.Settings.SaveError.ShouldBe("Couldn't save this. It lasts until Runwind closes.");

        _harness.ViewSettingsStore.SaveFailure = null;
        await ChooseNearDeathAtAsync(replay, 20);
        _shell.Settings.SaveError.ShouldBeNull();
    }

    [Fact]
    public async Task A_replaced_Replay_no_longer_rebuilds()
    {
        var replay = await ReplayOfRunAAsync();
        replay.BackCommand.Execute(null);
        var reads = _harness.Store.LogReads;

        _shell.Settings.NearDeathAt = NearDeathThreshold.FromPercent(5);
        await _shell.Settings.SaveTask;

        _harness.Store.LogReads.ShouldBe(reads);
    }

    [Fact]
    public async Task Opening_Settings_from_the_Replay_pauses_it()
    {
        var replay = await ReplayOfRunAAsync();
        replay.TogglePlayCommand.Execute(null);

        _shell.StatusBar.OpenSettingsCommand.Execute(null);

        replay.IsPlaying.ShouldBeFalse();
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var tries = 0; !condition() && tries < 200; tries++)
        {
            await Task.Delay(5, Cancel);
        }

        condition().ShouldBeTrue();
    }
}
