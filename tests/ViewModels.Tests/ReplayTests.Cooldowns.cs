using Runwind.Core.GameData;
using Runwind.Core.Replay;
using Runwind.Core.Settings;
using Runwind.Core.Time;
using Runwind.Testing;
using Runwind.ViewModels.Replay;
using Shouldly;

namespace Runwind.ViewModels.Tests;

// The cooldown rows and the cooldowns on the compact lanes, from OmniCD's categories. The list is the committed excerpt
// (tests/fixtures/gamedata/omnicd); Run A's party is SampleLogs': Tank1 (Guardian), Healer1 (Resto Shaman), Dps1-3.
public partial class ReplayTests
{
    private const int Dps1Lane = 2;
    private const int Dps2Lane = 3;
    private const int Dps3Lane = 4;


    private static readonly TimeSpan Reach = TimeSpan.FromSeconds(2);

    // "Update game data" finds OmniCD in reach, and the open Replay is built again with what came.
    private async Task DownloadOmniCdAsync(ReplayViewModel replay)
    {
        _harness.OmniCdSource.Offline = null;
        await _harness.GameData.UpdateAsync(Cancel);
        await replay.LoadTask;
    }

    private async Task<ReplayViewModel> ReplayWithOmniCdAsync()
    {
        var replay = await ReplayOfRunAAsync();
        await DownloadOmniCdAsync(replay);
        return replay;
    }

    // Run A with a Rallying Cry from Dps2 at 11:55, which all five players get for 10 s, and a Pain Suppression from Dps1
    // on the tank at 10:00 for 8 s.
    private async Task<ReplayViewModel> ReplayWithRallyingCryAndPainSuppressionAsync()
    {
        var replay = await ReplayOfRunAAWithCooldownsAsync();
        await DownloadOmniCdAsync(replay);
        return replay;
    }

    private Task<ReplayViewModel> ReplayOfRunAAWithCooldownsAsync() => ReplayOfRunAWithAsync(SampleLogs.WithRallyingCryAndPainSuppression);

    // Every mark a row draws in view, in whatever look: alone, in a bar or in a column.
    private static IEnumerable<PointMark> MarksIn(RowMarks marks) => marks.Items.SelectMany(item => item switch
    {
        RowItem.Single single => [single.Mark],
        RowItem.Group group => group.Marks,
        RowItem.Column column => column.Marks,
        _ => throw new InvalidOperationException(item.GetType().Name),
    });

    private static IEnumerable<PointMark> SinglesOnLane(ReplayViewModel replay, int lane) => MarksIn(MarksOn(replay, TimelineRow.Lane, lane));

    private static IEnumerable<PointMark> SinglesOn(ReplayViewModel replay, TimelineRow row, int lane) => MarksIn(MarksOn(replay, row, lane));

    private static string[] Names(IEnumerable<PointMark> marks) => [.. marks.Select(mark => mark.Name).Distinct().Order()];

    private static ReplayViewModel WholeRun(ReplayViewModel replay)
    {
        replay.WholeRunCommand.Execute(null);
        return replay;
    }

    // Changes Cooldown rows from in Settings and waits for the save and for the Replay it rebuilds.
    private async Task ChooseCooldownFromAsync(ReplayViewModel replay, int seconds)
    {
        _shell.Settings.CooldownFrom = CooldownThreshold.FromSeconds(seconds);
        await _shell.Settings.SaveTask;
        await replay.LoadTask;
    }

    [Fact]
    public async Task With_OmniCD_the_healer_s_category_rows_fill_in_and_Needs_game_data_goes_away()
    {
        var replay = await ReplayWithOmniCdAsync();

        RowsOf(replay, HealerLane).Select(row => row.Note).ShouldBe(["", "", "", "", "", "", ""]);
        Presses(replay, TimelineRow.HealingCooldowns).Select(press => press.Ability).Distinct().Order().ShouldBe(["Healing Stream Totem", "Spirit Link Totem"]);
        Presses(replay, TimelineRow.HealingCooldowns).ShouldAllBe(press => press.Cooldown != null);
        TipOf(replay, TimelineRow.HealingCooldowns).Detail.ShouldNotContain("game data");
    }

    [Fact]
    public async Task A_cooldown_is_on_its_row_and_no_longer_among_the_casts()
    {
        var replay = await ReplayWithOmniCdAsync();

        Presses(replay, TimelineRow.Casts).Select(press => press.Ability).ShouldNotContain("Healing Stream Totem");
        Presses(replay, TimelineRow.Casts).Select(press => press.Ability).ShouldNotContain("Spirit Link Totem");
        Presses(replay, TimelineRow.Casts).Select(press => press.Ability).Distinct().Order().ShouldBe(["Chain Heal", "Chain Lightning", "Flame Shock", "Healing Wave", "Riptide"]);
    }

    [Fact]
    public async Task Run_A_has_no_externals_cast_so_its_Externals_rows_stay_empty_and_so_does_the_healer_s_Defensives_row()
    {
        var replay = await ReplayWithOmniCdAsync();

        Presses(replay, TimelineRow.Externals).ShouldBeEmpty();
        Presses(replay, TimelineRow.Defensives).ShouldBeEmpty();
        SinglesOn(replay, TimelineRow.Externals, HealerLane).ShouldBeEmpty();
        SinglesOn(replay, TimelineRow.Defensives, HealerLane).ShouldBeEmpty();
        replay.Party.Lanes.SelectMany(lane => lane.Received).ShouldAllBe(received => received.Category == AbilityCategory.Raid);
    }

    [Fact]
    public async Task Without_OmniCD_the_rows_read_Needs_game_data_as_before_and_the_lanes_keep_only_their_deaths_and_Near_deaths()
    {
        var replay = WholeRun(await ReplayOfRunAAsync());

        RowsOf(replay, HealerLane).Select(row => row.Note).Take(3).ShouldBe(["Needs game data", "Needs game data", "Needs game data"]);
        Enumerable.Range(0, 5).SelectMany(lane => SinglesOnLane(replay, lane)).Select(mark => mark.Kind).Distinct()
            .ShouldBe([MarkKind.NearDeath, MarkKind.Death], ignoreOrder: true);
        replay.Party.Lanes.SelectMany(lane => lane.Presses).ShouldAllBe(press => press.Cooldown == null);
    }

    [Fact]
    public async Task The_tables_without_OmniCD_still_leave_the_cooldown_rows_waiting_and_the_lanes_bare()
    {
        var replay = await ReplayWithGameDataAsync();

        RowsOf(replay, HealerLane).Select(row => row.Note).Take(3).ShouldBe(["Needs game data", "Needs game data", "Needs game data"]);
        replay.Party.Lanes.SelectMany(lane => lane.Presses).ShouldAllBe(press => press.Cooldown == null);
    }

    [Fact]
    public async Task A_healing_cooldown_is_a_green_mark_and_a_raid_cooldown_a_blue_one_on_the_row_and_each_says_what_it_is()
    {
        var replay = await ReplayWithOmniCdAsync();

        // Zoomed in on it, so that it and the Healing Stream Totem pressed a moment before are marks of their own.
        replay.SeekTo(Seconds(570));
        replay.ZoomInCommand.Execute(null);
        replay.ZoomInCommand.Execute(null);

        SinglesOn(replay, TimelineRow.HealingCooldowns, HealerLane).Where(mark => mark.Name == "Healing Stream Totem").ShouldAllBe(mark => mark.Kind == MarkKind.Healing);
        SinglesOn(replay, TimelineRow.HealingCooldowns, HealerLane).Single(mark => mark.Name == "Spirit Link Totem").Kind.ShouldBe(MarkKind.Raid);
        replay.HitTest(TimelineRow.HealingCooldowns, Plot(replay), Seconds(570), HealerLane).ShouldNotBeNull().Title.ShouldBe("Spirit Link Totem");
    }

    // Compact lanes

    [Fact]
    public async Task A_lane_that_is_not_expanded_shows_its_personal_defensives_each_with_how_long_it_lasted()
    {
        var replay = WholeRun(await ReplayWithOmniCdAsync());

        var tank = MarksOn(replay, TimelineRow.Lane, TankLane);
        MarksIn(tank).Select(mark => (mark.Name, mark.Kind, mark.Time)).Where(mark => mark.Kind != MarkKind.NearDeath).ShouldBe(
        [
            ("Barkskin", MarkKind.Personal, Seconds(355)),
            ("Survival Instincts", MarkKind.Personal, Seconds(470)),
            ("Spirit Link Totem", MarkKind.Raid, Seconds(570.08)),
        ]);

        // The effect is the buff, from the press to when it came off.
        var bars = tank.Bars.Select(bar => (bar.Name, bar.Start, bar.End, bar.Kind)).ToList();
        bars.ShouldBe(
        [
            ("Barkskin", Seconds(355), Seconds(363.01), MarkKind.Personal),
            ("Survival Instincts", Seconds(470), Seconds(476.01), MarkKind.Personal),
            ("Spirit Link Totem", Seconds(570.08), Seconds(576.08), MarkKind.Raid),
        ]);
    }

    [Fact]
    public async Task A_press_is_drawn_once_per_lane_in_its_row_while_the_lane_is_expanded_and_on_the_lane_once_it_is_collapsed()
    {
        var replay = WholeRun(await ReplayWithOmniCdAsync());

        SinglesOnLane(replay, HealerLane).Select(mark => mark.Kind).Distinct().ShouldBe([MarkKind.NearDeath, MarkKind.Death], ignoreOrder: true);
        Names(SinglesOn(replay, TimelineRow.HealingCooldowns, HealerLane)).ShouldBe(["Healing Stream Totem", "Spirit Link Totem"]);

        replay.ToggleTrackedCommand.Execute(HealerLane);

        // Its Spirit Link Totem is a raid cooldown given. Its Healing Stream Totems are the healer rows': there are none now.
        Names(SinglesOnLane(replay, HealerLane).Where(mark => mark.Kind is MarkKind.Healing or MarkKind.Raid or MarkKind.Personal or MarkKind.External))
            .ShouldBe(["Spirit Link Totem"]);
        RowsOf(replay, HealerLane).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_healing_cooldown_is_the_healer_rows_and_a_DPS_s_lane_does_not_show_it()
    {
        var replay = await ReplayOfRunAWithAsync(report => report with { PlayerCasts = [.. report.PlayerCasts, new(300_000, 5, 5394)] });
        await DownloadOmniCdAsync(replay);
        WholeRun(replay);

        replay.Party.Lanes[Dps3Lane].Presses.ShouldHaveSingleItem().Cooldown.ShouldBe(AbilityCategory.Healing);
        SinglesOnLane(replay, Dps3Lane).ShouldNotContain(mark => mark.Name == "Healing Stream Totem");
    }

    [Fact]
    public async Task A_cooldown_cast_by_a_player_whose_lane_cannot_expand_is_on_their_compact_lane()
    {
        var replay = WholeRun(await ReplayWithRallyingCryAndPainSuppressionAsync());

        var given = SinglesOnLane(replay, Dps2Lane).Single(mark => mark.Name == "Rallying Cry");
        given.Kind.ShouldBe(MarkKind.Raid);
        given.Subject.ShouldBeOfType<PlayerPress>();
    }

    // Externals and raid cooldowns, given and received

    [Fact]
    public async Task A_raid_cooldown_shows_once_as_given_on_the_caster_and_once_as_received_on_each_receiver()
    {
        var replay = WholeRun(await ReplayWithRallyingCryAndPainSuppressionAsync());

        // Given: the press, on Dps2's lane. Received: on the other four, the healer's on its Externals row.
        SinglesOnLane(replay, Dps2Lane).Where(mark => mark.Name == "Rallying Cry").Select(mark => mark.Subject).ShouldAllBe(subject => subject is PlayerPress);
        foreach (var lane in new[] { TankLane, Dps1Lane, Dps3Lane })
        {
            SinglesOnLane(replay, lane).Where(mark => mark.Name == "Rallying Cry").Select(mark => mark.Subject).ShouldAllBe(subject => subject is ReceivedCooldown);
            SinglesOnLane(replay, lane).Count(mark => mark.Name == "Rallying Cry").ShouldBe(1);
        }

        SinglesOn(replay, TimelineRow.Externals, HealerLane).Where(mark => mark.Name == "Rallying Cry").Select(mark => mark.Subject).ShouldAllBe(subject => subject is ReceivedCooldown);
        SinglesOn(replay, TimelineRow.Externals, HealerLane).Count(mark => mark.Name == "Rallying Cry").ShouldBe(1);
        Enumerable.Range(0, 5).Sum(lane => SinglesOnLane(replay, lane).Count(mark => mark.Name == "Rallying Cry"))
            .ShouldBe(1 + 3);
        replay.Party.Lanes[Dps2Lane].Received.ShouldNotContain(cooldown => cooldown.Ability == "Rallying Cry");
    }

    [Fact]
    public async Task A_received_raid_cooldown_says_from_whom_and_for_how_long_and_a_given_one_how_long_it_lasted()
    {
        var replay = await ReplayWithRallyingCryAndPainSuppressionAsync();
        replay.SeekTo(Seconds(715));

        var received = replay.HitTest(TimelineRow.Externals, Plot(replay), Seconds(715), HealerLane).ShouldNotBeNull();
        var given = replay.HitTest(TimelineRow.Lane, Plot(replay), Seconds(715), Dps2Lane).ShouldNotBeNull();

        received.Title.ShouldBe("Rallying Cry");
        received.Detail.ShouldBe($"{ReplayTime.Clock(Seconds(715.003))} · 10.0 s\nDps2 → Healer1\nRaid cooldown received");
        given.Title.ShouldBe("Rallying Cry");
        given.Detail.ShouldContain("Lasts 10.0 s");
    }

    [Fact]
    public async Task Spirit_Link_Totem_is_received_and_has_its_effect_bar_though_the_Log_knows_its_aura_by_another_id_than_its_cast()
    {
        var replay = WholeRun(await ReplayWithOmniCdAsync());

        foreach (var lane in new[] { TankLane, Dps1Lane, Dps2Lane, Dps3Lane })
        {
            var mark = SinglesOnLane(replay, lane).Single(mark => mark.Name == "Spirit Link Totem");
            mark.Kind.ShouldBe(MarkKind.Raid);
            mark.Subject.ShouldBeOfType<ReceivedCooldown>().Source.ShouldBe("Healer1");
        }

        MarksOn(replay, TimelineRow.HealingCooldowns, HealerLane).Bars
            .ShouldContain(bar => bar.Name == "Spirit Link Totem" && bar.Start == Seconds(570) && bar.End == Seconds(576.08));
    }

    [Fact]
    public async Task A_raid_cooldown_that_drops_off_a_player_and_comes_back_is_received_once_for_as_long_as_it_was_on_and_off()
    {
        // Dps1 steps out of the Spirit Link and back in.
        var replay = WholeRun(await ReplayWithOmniCdAsync());

        SinglesOnLane(replay, Dps1Lane).Count(mark => mark.Name == "Spirit Link Totem").ShouldBe(1);
        MarksOn(replay, TimelineRow.Lane, Dps1Lane).Bars.Where(bar => bar.Name == "Spirit Link Totem").Select(bar => (bar.Start, bar.End))
            .ShouldBe([(Seconds(570.08), Seconds(576.08))]);
    }

    [Fact]
    public async Task Each_press_is_received_on_its_own_though_the_one_before_could_not_have_come_back_yet()
    {
        // Two charges of Pain Suppression on the tank, 20 s apart.
        var replay = WholeRun(await ReplayOfRunAWithAsync(run => SampleLogs.WithRallyingCryAndPainSuppression(run) is var with
            ? with with
            {
                PlayerCasts = [.. with.PlayerCasts, new(620_000, 3, 33206) { TargetId = 1, Resource = 3 }],
                Buffs = [.. with.Buffs, new(620_020, 1, 3, 33206, 8000)],
            }
            : run));
        await DownloadOmniCdAsync(replay);

        replay.Party.Lanes[TankLane].Received.Where(cooldown => cooldown.Ability == "Pain Suppression").Select(cooldown => cooldown.Time)
            .ShouldBe([Seconds(600.02), Seconds(620.02)]);
    }

    [Fact]
    public async Task With_no_cast_in_the_Log_a_buff_that_comes_back_before_its_cooldown_could_have_is_still_one()
    {
        var replay = await ReplayOfRunAWithAsync(run => run with { PlayerCasts = [.. run.PlayerCasts.Where(cast => cast.AbilityId != 98008)] });
        await DownloadOmniCdAsync(replay);

        replay.Party.Lanes[Dps1Lane].Received.ShouldHaveSingleItem().End.ShouldBe(Seconds(576.08));
    }

    [Fact]
    public async Task An_external_is_given_on_the_caster_s_lane_and_received_on_the_target_s_and_nobody_else_s()
    {
        var replay = WholeRun(await ReplayWithRallyingCryAndPainSuppressionAsync());

        SinglesOnLane(replay, Dps1Lane).Single(mark => mark.Name == "Pain Suppression").Kind.ShouldBe(MarkKind.External);
        SinglesOnLane(replay, Dps1Lane).Single(mark => mark.Name == "Pain Suppression").Subject.ShouldBeOfType<PlayerPress>().Target.ShouldBe("Tank1");
        SinglesOnLane(replay, TankLane).Single(mark => mark.Name == "Pain Suppression").Subject.ShouldBeOfType<ReceivedCooldown>().Source.ShouldBe("Dps1");
        foreach (var lane in new[] { Dps2Lane, Dps3Lane })
        {
            SinglesOnLane(replay, lane).ShouldNotContain(mark => mark.Name == "Pain Suppression");
        }

        SinglesOn(replay, TimelineRow.Externals, HealerLane).ShouldNotContain(mark => mark.Name == "Pain Suppression");
    }

    [Fact]
    public async Task A_given_and_a_received_cooldown_are_bars_for_as_long_as_what_they_did_lasted()
    {
        var replay = WholeRun(await ReplayWithRallyingCryAndPainSuppressionAsync());

        MarksOn(replay, TimelineRow.Lane, Dps1Lane).Bars.ShouldContain(bar => bar.Name == "Pain Suppression" && bar.Start == Seconds(600) && bar.End == Seconds(608.02));
        MarksOn(replay, TimelineRow.Lane, TankLane).Bars.ShouldContain(bar => bar.Name == "Pain Suppression" && bar.Start == Seconds(600.02) && bar.End == Seconds(608.02));
    }

    // The threshold

    [Fact]
    public async Task A_row_header_says_the_threshold_it_filters_by()
    {
        var replay = await ReplayWithOmniCdAsync();

        foreach (var row in new[] { TimelineRow.HealingCooldowns, TimelineRow.Defensives, TimelineRow.Externals })
        {
            TipOf(replay, row).Detail.ShouldBe("Cooldowns of 30 s or longer");
        }

        await ChooseCooldownFromAsync(replay, 90);

        TipOf(replay, TimelineRow.HealingCooldowns).Detail.ShouldBe("Cooldowns of 1.5 min or longer");
    }

    [Fact]
    public async Task A_new_threshold_adds_and_removes_marks_at_once_one_threshold_for_every_cooldown_mark()
    {
        var replay = WholeRun(await ReplayWithRallyingCryAndPainSuppressionAsync());
        SinglesOn(replay, TimelineRow.HealingCooldowns, HealerLane).ShouldContain(mark => mark.Name == "Healing Stream Totem");
        SinglesOnLane(replay, TankLane).ShouldContain(mark => mark.Name == "Barkskin");

        // At 1 minute Healing Stream Totem (30 s) is a plain cast again, and Barkskin (60 s) stays.
        await ChooseCooldownFromAsync(replay, 60);

        replay.Model.ShouldNotBeNull().CooldownFrom.Length.ShouldBe(TimeSpan.FromMinutes(1));
        SinglesOn(replay, TimelineRow.HealingCooldowns, HealerLane).ShouldNotContain(mark => mark.Name == "Healing Stream Totem");
        Presses(replay, TimelineRow.Casts).Select(press => press.Ability).ShouldContain("Healing Stream Totem");
        SinglesOnLane(replay, TankLane).ShouldContain(mark => mark.Name == "Barkskin");

        // At 1.5 minutes Barkskin goes too, Survival Instincts (3 min), Spirit Link Totem and Pain Suppression stay.
        await ChooseCooldownFromAsync(replay, 90);

        SinglesOnLane(replay, TankLane).ShouldNotContain(mark => mark.Name == "Barkskin");
        SinglesOnLane(replay, TankLane).ShouldContain(mark => mark.Name == "Survival Instincts");
        SinglesOn(replay, TimelineRow.HealingCooldowns, HealerLane).Select(mark => mark.Name).Distinct().ShouldBe(["Spirit Link Totem"]);
        SinglesOnLane(replay, TankLane).ShouldContain(mark => mark.Name == "Pain Suppression");

        // At 15 s everything with a cooldown of 15 s or more is one, and back to 30 s it is as it was.
        await ChooseCooldownFromAsync(replay, 15);
        SinglesOn(replay, TimelineRow.HealingCooldowns, HealerLane).Select(mark => mark.Name).Distinct().Order().ShouldBe(["Healing Stream Totem", "Spirit Link Totem"]);
        await ChooseCooldownFromAsync(replay, 30);
        SinglesOnLane(replay, TankLane).ShouldContain(mark => mark.Name == "Barkskin");
    }

    [Fact]
    public async Task Changing_Cooldown_rows_from_rebuilds_the_open_Run_keeping_the_playhead_and_the_view()
    {
        var replay = await ReplayWithOmniCdAsync();
        replay.Click(Seconds(481), TimelineRow.Lane, HealerLane, TimeSpan.FromSeconds(2));
        replay.Pan(TimeSpan.FromSeconds(10));
        var (position, view, model) = (replay.Position, replay.ViewStart, replay.Model);
        _shell.StatusBar.OpenSettingsCommand.Execute(null);

        await ChooseCooldownFromAsync(replay, 120);

        replay.Model.ShouldNotBeSameAs(model);
        replay.Position.ShouldBe(position);
        replay.ViewStart.ShouldBe(view);
        replay.Selected.ShouldBeOfType<PartyEvent.Death>().Time.ShouldBe(Seconds(481));
        replay.IsLoading.ShouldBeFalse();

        _shell.Settings.BackCommand.Execute(null);
        _shell.CurrentScreen.ShouldBeSameAs(replay);
    }

    [Fact]
    public async Task The_threshold_is_saved_and_a_Run_opened_after_a_restart_is_built_with_it()
    {
        var replay = await ReplayWithOmniCdAsync();
        await ChooseCooldownFromAsync(replay, 120);
        _harness.ViewSettingsStore.Saved.CooldownFromSeconds.ShouldBe(120);

        var restarted = new ViewSettingsSession(_harness.ViewSettingsStore, Microsoft.Extensions.Logging.Abstractions.NullLogger<ViewSettingsSession>.Instance);
        await restarted.LoadAsync(Cancel);

        restarted.CooldownFrom.Length.ShouldBe(TimeSpan.FromMinutes(2));
    }

    [Fact]
    public async Task A_threshold_that_could_not_be_saved_lasts_until_the_app_closes_and_says_so_on_the_page()
    {
        var replay = await ReplayWithOmniCdAsync();
        _harness.ViewSettingsStore.SaveFailure = new IOException("disk full");

        await ChooseCooldownFromAsync(replay, 60);

        _shell.Settings.ShowsCooldownSaveError.ShouldBeTrue();
        _shell.Settings.CooldownSaveError.ShouldBe(SettingsViewModel.CouldNotSave);
        replay.Model.ShouldNotBeNull().CooldownFrom.Length.ShouldBe(TimeSpan.FromMinutes(1));
    }

    [Fact]
    public async Task Reset_view_settings_puts_the_threshold_back_to_30_s_and_the_marks_with_it()
    {
        var replay = WholeRun(await ReplayWithOmniCdAsync());
        await ChooseCooldownFromAsync(replay, 180);
        SinglesOn(replay, TimelineRow.HealingCooldowns, HealerLane).Select(mark => mark.Name).Distinct().ShouldBe(["Spirit Link Totem"]);

        await ResetViewSettingsAsync();
        await replay.LoadTask;
        WholeRun(replay);

        _shell.Settings.CooldownFrom.ShouldBe(CooldownThreshold.Default);
        replay.Model.ShouldNotBeNull().CooldownFrom.ShouldBe(CooldownThreshold.Default);
        Names(SinglesOn(replay, TimelineRow.HealingCooldowns, HealerLane)).ShouldBe(["Healing Stream Totem", "Spirit Link Totem"]);
    }

    [Fact]
    public async Task Settings_offers_the_six_lengths()
    {
        await ReplayOfRunAAsync();

        _shell.Settings.CooldownChoices.Select(choice => choice.ToString()).ShouldBe(["15 s", "30 s", "1 min", "1.5 min", "2 min", "3 min"]);
        _shell.Settings.CooldownFrom.ShouldBe(CooldownThreshold.Default);
    }

    [Fact]
    public async Task A_cooldown_s_tooltip_says_how_long_it_takes_to_come_back_and_what_it_does_from_the_game_s_tables()
    {
        var replay = await ReplayOfRunAAsync();
        await DownloadGameDataAsync(replay);
        await DownloadOmniCdAsync(replay);
        replay.SeekTo(Seconds(570));

        var link = replay.HitTest(TimelineRow.HealingCooldowns, Plot(replay), Seconds(570), HealerLane).ShouldNotBeNull();

        link.Title.ShouldBe("Spirit Link Totem");
        link.Detail.ShouldBe($"{ReplayTime.Clock(Seconds(570))}\nLasts 6.1 s\nCooldown 3 min");
        link.Description.ShouldBe("Summons a totem at the target location for 6 sec, which redistributes health among all party and raid members within 10 yards.");
    }

    [Fact]
    public async Task A_spell_that_comes_back_a_charge_at_a_time_is_held_to_the_threshold_by_that_time()
    {
        // Survival Instincts: two charges of 3 minutes each in the tables, and 3 minutes in the list.
        var replay = WholeRun(await ReplayOfRunAAsync());
        await DownloadGameDataAsync(replay);
        await DownloadOmniCdAsync(replay);
        await ChooseCooldownFromAsync(replay, 180);

        SinglesOnLane(replay, TankLane).Select(mark => mark.Name).ShouldContain("Survival Instincts");
        SinglesOnLane(replay, TankLane).Select(mark => mark.Name).ShouldNotContain("Barkskin");
        replay.Model.ShouldNotBeNull().Spells[61336].Charges.ShouldBe(2);
    }

    // Spells hidden, and the cooldowns of the game's tables

    [Fact]
    public async Task A_hidden_spell_is_gone_from_the_cooldown_rows_and_the_compact_lanes_too()
    {
        var replay = WholeRun(await ReplayWithOmniCdAsync());

        await HideAsync(replay, PlayerSpell("Spirit Link Totem"));
        await HideAsync(replay, PlayerSpell("Barkskin"));

        Names(SinglesOn(replay, TimelineRow.HealingCooldowns, HealerLane)).ShouldBe(["Healing Stream Totem"]);
        SinglesOnLane(replay, TankLane).ShouldNotContain(mark => mark.Name == "Barkskin");
        SinglesOnLane(replay, TankLane).ShouldContain(mark => mark.Name == "Survival Instincts");
    }

    [Fact]
    public async Task The_cooldown_of_the_game_s_tables_wins_over_the_list_s()
    {
        // The tables say Healing Stream Totem takes 20 s (the list says 30 s): under 30 s it is not a cooldown mark.
        var replay = await ReplayOfRunAAsync();
        _harness.GameDataSource.Offline = null;
        _harness.GameDataSource.Files = SampleGameData.Db2();
        _harness.GameDataSource.Files = new Dictionary<string, string>(SampleGameData.Db2()) { ["SpellCooldowns"] = SampleGameData.Db2()["SpellCooldowns"] + "5394,0,20000,0\n" };
        await DownloadOmniCdAsync(replay);

        Presses(replay, TimelineRow.HealingCooldowns).Select(press => press.Ability).Distinct().ShouldBe(["Spirit Link Totem"]);
        Presses(replay, TimelineRow.Casts).Select(press => press.Ability).ShouldContain("Healing Stream Totem");
    }

    [Fact]
    public async Task A_spell_with_charges_is_held_to_the_threshold_by_how_long_a_charge_takes()
    {
        // The tables give Riptide 2 charges of 6 s: a cooldown of 6 s, whatever OmniCD says. Here the list calls it a heal at 60 s.
        var replay = await ReplayOfRunAAsync();
        _harness.OmniCdSource.Files = new Dictionary<string, string>
        {
            [Runwind.Core.GameData.OmniCd.OmniCdGameDataReader.ListFile] =
                """E.spell_db = { ["SHAMAN"] = { { ["type"]="heal",["buff"]=61295,["duration"]=60,["spellID"]=61295, }, }, }""",
        };
        _harness.GameDataSource.Offline = null;
        _harness.GameDataSource.Files = SampleGameData.Db2();
        await DownloadOmniCdAsync(replay);

        Presses(replay, TimelineRow.HealingCooldowns).ShouldBeEmpty();
        Presses(replay, TimelineRow.Casts).Select(press => press.Ability).ShouldContain("Riptide");
    }
}
