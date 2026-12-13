using Runwind.Core.Settings;
using Runwind.Testing;
using Runwind.ViewModels.Replay;
using Shouldly;

namespace Runwind.ViewModels.Tests;

// The tank's rows: one per defensive cooldown with its length and uptime, then damage taken, externals, interrupts and
// dispels, and debuffs. Tank1 presses Barkskin at 5:55 (8 s) and Survival Instincts at 7:50 (6 s) from dungeonstart,
// in a Run of 28:11 from Key start.
public partial class ReplayTests
{
    // SampleLogs' ids of Run A's actors and abilities.
    private const int TankId = 1;
    private const int Dps2Id = 4;
    private const int MatriarchId = 40;
    private const int CrushingSmashId = 9001;
    private const int HealingStreamTotemId = 5394;

    private static TimelineRowLayout[] TrackedRowsOf(ReplayViewModel replay, int lane) =>
        [.. replay.Layout.Rows.Where(row => row.Lane == lane && row.Row > TimelineRow.Lane)];

    private static TimelineRowLayout[] CooldownRowsOf(ReplayViewModel replay, int lane = TankLane) =>
        [.. TrackedRowsOf(replay, lane).Where(row => row.Row == TimelineRow.Cooldown)];

    private static RowMarks MarksOnCooldown(ReplayViewModel replay, string ability, int lane = TankLane) =>
        replay.MarksOn(replay.Layout.Of(TimelineRow.Cooldown, lane, ability), Plot(replay));

    // Run A with OmniCD downloaded and the tank tracked.
    private async Task<ReplayViewModel> TrackedTankAsync(ReplayViewModel? replay = null)
    {
        replay ??= await ReplayOfRunAAsync();
        await DownloadOmniCdAsync(replay);
        await ToggleTrackedAsync(replay, TankLane);
        return replay;
    }

    [Fact]
    public async Task Tracking_the_tank_shows_one_row_per_defensive_cooldown_then_the_tank_s_category_rows()
    {
        var replay = await TrackedTankAsync();

        TrackedRowsOf(replay, TankLane).Select(row => (row.Row, row.Label)).ShouldBe(
        [
            (TimelineRow.Cooldown, "Survival Instincts"),
            (TimelineRow.Cooldown, "Barkskin"),
            (TimelineRow.DamageTaken, "Damage taken"),
            (TimelineRow.Externals, "Externals ↙ ↗"),
            (TimelineRow.DispelsAndInterrupts, "Dispels & interrupts"),
            (TimelineRow.Debuffs, "Debuffs"),
        ]);
        TrackedRowsOf(replay, TankLane).ShouldAllBe(row => row.Note == "");
    }

    [Fact]
    public async Task Each_cooldown_row_says_its_cooldown_length_and_uptime()
    {
        var replay = await TrackedTankAsync();

        CooldownRowsOf(replay).Select(row => row.Sublabel).ShouldBe(["3 min · <1%", "1 min · <1%"]);
        var tip = CooldownRowsOf(replay)[1].Tip.ShouldNotBeNull();
        (tip.Title, tip.Detail).ShouldBe(("Barkskin", "Cooldown 1 min\nUp for 8 s of 28:11\nCooldowns of 30 s or longer"));
    }

    [Fact]
    public async Task Uptime_is_the_share_of_the_Run_the_cooldown_s_buff_was_on()
    {
        // Barkskin four more times: 40 s of 1691 s in all.
        var more = new[] { 600_000L, 800_000, 1_000_000, 1_200_000 };
        var replay = await TrackedTankAsync(await ReplayOfRunAWithAsync(report => report with
        {
            PlayerCasts = [.. report.PlayerCasts, .. more.Select(at => new WarcraftLogsReportJson.PlayerCasting(at, TankId, SampleGameData.Barkskin) { Resource = 1 })],
            Buffs = [.. report.Buffs, .. more.Select(at => new WarcraftLogsReportJson.Buffing(at + 10, TankId, TankId, SampleGameData.Barkskin, 8000))],
        }));

        replay.Layout.Of(TimelineRow.Cooldown, TankLane, "Barkskin").Sublabel.ShouldBe("1 min · 2%");
    }

    [Fact]
    public async Task A_cooldown_with_no_buff_in_the_Log_says_no_uptime()
    {
        var replay = await TrackedTankAsync(await ReplayOfRunAWithAsync(report => report with
        {
            Buffs = [.. report.Buffs.Where(buff => buff.AbilityId != SampleGameData.SurvivalInstincts)],
        }));

        var row = replay.Layout.Of(TimelineRow.Cooldown, TankLane, "Survival Instincts");
        row.Sublabel.ShouldBe("3 min");
        row.Tip.ShouldNotBeNull().Detail.ShouldContain("No buff in the Log");
    }

    [Fact]
    public async Task Each_cooldown_row_draws_only_its_own_presses_with_their_buff_as_a_bar()
    {
        var replay = WholeRun(await TrackedTankAsync());

        Names(MarksIn(MarksOnCooldown(replay, "Barkskin"))).ShouldBe(["Barkskin"]);
        var bar = MarksOnCooldown(replay, "Barkskin").Bars.ShouldHaveSingleItem();
        (bar.Start, bar.End).ShouldBe((Seconds(355), Seconds(363.01)));
        Names(MarksIn(MarksOnCooldown(replay, "Survival Instincts"))).ShouldBe(["Survival Instincts"]);

        // Each press is drawn once per lane: the lane's header gives its cooldowns up to the rows.
        SinglesOnLane(replay, TankLane).ShouldNotContain(mark => mark.Subject is Core.Replay.PlayerPress);
        replay.HitTest(TimelineRow.Cooldown, Plot(replay), Seconds(470), TankLane, "Survival Instincts").ShouldNotBeNull().Title.ShouldBe("Survival Instincts");
    }

    [Fact]
    public async Task Without_game_data_one_Defensives_row_waits_for_it_and_there_is_no_casts_or_mana_row()
    {
        var replay = await ReplayOfRunAAsync();

        await ToggleTrackedAsync(replay, TankLane);

        TrackedRowsOf(replay, TankLane).Select(row => (row.Row, row.Note)).ShouldBe(
        [
            (TimelineRow.Defensives, "Needs game data"),
            (TimelineRow.DamageTaken, ""),
            (TimelineRow.Externals, "Needs game data"),
            (TimelineRow.DispelsAndInterrupts, ""),
            (TimelineRow.Debuffs, ""),
        ]);
    }

    [Fact]
    public async Task A_cooldown_under_the_threshold_has_no_row()
    {
        var replay = await TrackedTankAsync();

        await ChooseCooldownFromAsync(replay, 90);

        CooldownRowsOf(replay).Select(row => row.Label).ShouldBe(["Survival Instincts"]);
    }

    [Fact]
    public async Task A_tank_with_no_cooldown_left_to_show_keeps_an_empty_Defensives_row()
    {
        var replay = await TrackedTankAsync();

        await ChooseCooldownFromAsync(replay, 180);
        await HideAsync(replay, PlayerSpell("Survival Instincts"));

        CooldownRowsOf(replay).ShouldBeEmpty();
        TrackedRowsOf(replay, TankLane)[0].Row.ShouldBe(TimelineRow.Defensives);
    }

    [Fact]
    public async Task A_cooldown_row_s_name_offers_to_hide_its_spell_and_the_row_goes_with_it()
    {
        var replay = await TrackedTankAsync();

        var spell = replay.SpellsOfCooldownRow(TankLane, "Barkskin").ShouldHaveSingleItem();
        await HideAsync(replay, spell);

        CooldownRowsOf(replay).Select(row => row.Label).ShouldBe(["Survival Instincts"]);
    }

    [Fact]
    public async Task A_tank_s_healing_cooldown_has_its_own_row_and_externals_given_and_received_are_on_Externals()
    {
        var replay = await TrackedTankAsync(await ReplayOfRunAWithAsync(report =>
        {
            var changed = SampleLogs.WithRallyingCryAndPainSuppression(report);
            return changed with
            {
                PlayerCasts = [.. changed.PlayerCasts, new(500_000, TankId, HealingStreamTotemId) { Resource = 1 }],
            };
        }));
        WholeRun(replay);

        CooldownRowsOf(replay).Select(row => row.Label).ShouldContain("Healing Stream Totem");
        // Spirit Link Totem is the healer's raid cooldown, received like Dps2's Rallying Cry.
        Names(SinglesOn(replay, TimelineRow.Externals, TankLane)).ShouldBe(["Pain Suppression", "Rallying Cry", "Spirit Link Totem"]);
    }

    [Fact]
    public async Task A_DPS_gives_raid_cooldowns_on_Externals_and_has_their_healing_cooldowns_among_their_casts()
    {
        var replay = await ReplayOfRunAWithAsync(report =>
        {
            var changed = SampleLogs.WithRallyingCryAndPainSuppression(report);
            return changed with
            {
                PlayerCasts = [.. changed.PlayerCasts, new(500_000, Dps2Id, HealingStreamTotemId) { Resource = 1 }],
            };
        });
        await DownloadOmniCdAsync(replay);
        await ToggleTrackedAsync(replay, Dps2Lane);
        WholeRun(replay);

        // The one given, and the healer's Spirit Link Totem received.
        Names(SinglesOn(replay, TimelineRow.Externals, Dps2Lane)).ShouldBe(["Rallying Cry", "Spirit Link Totem"]);
        replay.Party.Presses(Dps2Lane, TimelineRow.Externals).Select(press => press.Ability).ShouldBe(["Rallying Cry"]);
        Names(SinglesOn(replay, TimelineRow.Casts, Dps2Lane)).ShouldContain("Healing Stream Totem");
    }

    // Damage taken

    [Fact]
    public async Task The_damage_taken_row_adds_up_what_the_tank_took_in_columns()
    {
        var replay = WholeRun(await TrackedTankAsync());

        var columns = replay.DamageColumns(TankLane, Plot(replay));

        // 27 places hit for 200k a second for 5 s.
        columns.Sum(column => column.Amount).ShouldBe(27_000_000);
        columns.ShouldAllBe(column => column.Fill > 0 && column.Fill <= 1);
    }

    [Fact]
    public async Task A_column_stands_as_tall_as_its_damage_against_the_tallest()
    {
        var replay = await TrackedTankAsync(await ReplayOfRunAWithAsync(report => report with
        {
            Damage = [.. report.Damage, new(100_500, TankId, MatriarchId, CrushingSmashId, 900_000, Amount: 600_000)],
        }));
        var columns = replay.DamageColumns(TankLane, Plot(replay));

        columns.Single(column => column.Start == Seconds(100)).Fill.ShouldBe(1);
        columns.Single(column => column.Start == Seconds(60)).Fill.ShouldBe(1 / 3.0, 0.001);
        var tip = replay.HitTest(TimelineRow.DamageTaken, Plot(replay), Seconds(100.5), TankLane).ShouldNotBeNull();
        (tip.Title, tip.Detail).ShouldBe(("600k damage taken", "1:31.0 – 1:32.0\nCrushing Smash 600k"));
    }

    [Fact]
    public async Task A_hidden_spell_s_damage_still_counts_but_is_not_named()
    {
        var replay = await TrackedTankAsync();
        var before = replay.HitTest(TimelineRow.DamageTaken, Plot(replay), Seconds(60.5), TankLane).ShouldNotBeNull();
        var named = before.Detail.Split('\n')[1];

        await HideAsync(replay, EnemySpell(named[..named.LastIndexOf(' ')]));

        var after = replay.HitTest(TimelineRow.DamageTaken, Plot(replay), Seconds(60.5), TankLane).ShouldNotBeNull();
        after.Title.ShouldBe(before.Title);
        after.Detail.ShouldNotContain(named);
    }
}
