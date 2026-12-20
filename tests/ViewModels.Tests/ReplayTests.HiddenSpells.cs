using Runwind.Core.Replay;
using Runwind.Core.Settings;
using Runwind.Core.Time;
using Runwind.Testing;
using Runwind.ViewModels.Replay;
using Runwind.ViewModels.Status;
using Shouldly;
using Casting = Runwind.Testing.WarcraftLogsReportJson.EnemyCasting;
using Pressing = Runwind.Testing.WarcraftLogsReportJson.PlayerCasting;

namespace Runwind.ViewModels.Tests;

// Hiding a spell: what is under the pointer to hide, and that a hidden spell is gone from everywhere. Run A's spells
// are SampleLogs'.
public partial class ReplayTests
{
    private static async Task HideAsync(ReplayViewModel replay, SpellKey spell)
    {
        replay.HideSpellCommand.Execute(spell);
        await replay.SaveTask;
    }

    private static SpellKey EnemySpell(string name) => SpellKey.Of(SpellSide.Enemy, name, 0);

    private static SpellKey PlayerSpell(string name) => SpellKey.Of(SpellSide.Player, name, 0);

    private static IReadOnlyList<LaneDebuff> HealerDebuffs(ReplayViewModel replay) => replay.Party.Debuffs(HealerLane, LogTime.Zero, EndOf(replay));

    [Fact]
    public async Task The_Enemy_row_offers_the_spell_of_the_cast_under_the_pointer()
    {
        var replay = await ReplayOfRunAWithAsync(report => report with { EnemyCasts = [new Casting(489_000, 40, 9001) { CastMs = 2000 }] });

        replay.SpellsAt(TimelineRow.Enemy, Plot(replay), Seconds(489)).ShouldBe([EnemySpell("Crushing Smash")]);
        replay.SpellsAt(TimelineRow.Enemy, Plot(replay), Seconds(700)).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_bar_merged_from_several_spells_offers_each_of_them_once_the_most_cast_first()
    {
        // 100 ms apart: one bar in any view of the whole Run.
        var replay = await ReplayOfRunAWithAsync(report => report with
        {
            EnemyCasts = [new Casting(489_000, 40, 9001), new Casting(489_100, 41, 9002), new Casting(489_200, 41, 9002)],
        });
        replay.WholeRunCommand.Execute(null);

        replay.SpellsAt(TimelineRow.Enemy, Plot(replay), Seconds(489)).ShouldBe([EnemySpell("Primal Roar"), EnemySpell("Crushing Smash")]);
    }

    [Fact]
    public async Task A_cast_bar_offers_its_spell_after_its_mark_has_ended()
    {
        var replay = await ReplayOfRunAWithAsync(report => report with { EnemyCasts = [new Casting(489_000, 40, 9001) { CastMs = 10_000 }] });

        replay.SpellsAt(TimelineRow.Enemy, Plot(replay), Seconds(497)).ShouldBe([EnemySpell("Crushing Smash")]);
    }

    [Fact]
    public async Task The_healer_s_rows_offer_the_player_s_spell_pressed_there_and_the_Debuffs_row_the_enemy_s()
    {
        var replay = await ReplayOfRunAAsync();
        var debuff = HealerDebuffs(replay)[0].Debuff;

        replay.SpellsAt(TimelineRow.Casts, Plot(replay), Seconds(40), HealerLane).ShouldBe([PlayerSpell("Riptide")]);
        replay.SpellsAt(TimelineRow.Debuffs, Plot(replay), debuff.Start + TimeSpan.FromSeconds(3), HealerLane).ShouldBe([EnemySpell("Savage Rend")]);
        var interrupt = Presses(replay, TimelineRow.DispelsAndInterrupts).First(press => press.Ability == "Wind Shear");
        replay.SpellsAt(TimelineRow.DispelsAndInterrupts, Plot(replay), interrupt.Time, HealerLane).ShouldBe([PlayerSpell("Wind Shear")]);
    }

    [Fact]
    public async Task Deaths_the_mana_line_the_Pulls_and_the_axis_offer_nothing_to_hide()
    {
        var replay = await ReplayOfRunAAsync();

        replay.SpellsAt(TimelineRow.Lane, Plot(replay), Seconds(481), HealerLane).ShouldBeEmpty();
        replay.SpellsAt(TimelineRow.Mana, Plot(replay), Seconds(42), HealerLane).ShouldBeEmpty();
        replay.SpellsAt(TimelineRow.Pulls, Plot(replay), Seconds(50)).ShouldBeEmpty();
        replay.SpellsAt(TimelineRow.Axis, Plot(replay), Seconds(61)).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_hidden_Enemy_ability_is_gone_from_the_Enemy_row_and_the_Debuffs_row()
    {
        var replay = await ReplayOfRunAAsync();
        CastsOf(replay, "Savage Rend").ShouldBeGreaterThan(0);
        HealerDebuffs(replay).ShouldNotBeEmpty();
        var model = replay.Model;

        await HideAsync(replay, EnemySpell("Savage Rend"));

        CastsOf(replay, "Savage Rend").ShouldBe(0);
        HealerDebuffs(replay).ShouldBeEmpty();
        CastsOf(replay, "Crushing Smash").ShouldBeGreaterThan(0);
        replay.Model.ShouldBeSameAs(model, "a view filter needs no new model");
    }

    [Fact]
    public async Task Show_all_casts_leaves_a_hidden_spell_hidden()
    {
        var replay = await ReplayOfRunAAsync();
        await HideAsync(replay, EnemySpell("Shoot"));

        await ShowAllCastsAsync(replay);

        CastsOf(replay, "Shoot").ShouldBe(0);
        CastsOf(replay, "Healing Breeze").ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task A_hidden_ability_has_no_row_of_its_own_on_the_expanded_Enemy_row()
    {
        var replay = await ReplayOfRunAAsync();
        replay.ToggleEnemyRowCommand.Execute(null);
        replay.SeekTo(Seconds(1350));
        AbilityRows(replay).ShouldContain("Earthshatter Slam");

        await HideAsync(replay, EnemySpell("Earthshatter Slam"));

        AbilityRows(replay).ShouldNotContain("Earthshatter Slam");
        AbilityRows(replay).ShouldNotBeEmpty();
    }

    [Fact]
    public async Task A_hidden_player_spell_is_gone_from_every_row_of_the_lane()
    {
        var replay = await ReplayOfRunAAsync();

        await HideAsync(replay, PlayerSpell("Riptide"));
        await HideAsync(replay, PlayerSpell("Wind Shear"));

        var drawn = HealerRows.SelectMany(row => Presses(replay, row)).Select(press => press.Ability).Distinct().Order().ToList();
        drawn.ShouldBe(["Chain Heal", "Healing Wave", "Poison Cleansing Totem", "Purify Spirit"]);
        replay.HitTest(TimelineRow.Casts, Plot(replay), Seconds(40), HealerLane).ShouldBeNull();
        replay.MarksOn(replay.Layout.Of(TimelineRow.Casts, HealerLane), Plot(replay)).Items
            .ShouldNotContain(item => item.Start == Seconds(40));
    }

    [Fact]
    public async Task Hiding_an_enemy_s_spell_leaves_a_player_s_spell_of_the_same_name()
    {
        var replay = await ReplayOfRunAWithAsync(report => report with
        {
            EnemyCasts = [new Casting(489_000, 40, 9001)],
            PlayerCasts = [new Pressing(490_000, 2, 9001) { TargetId = 1 }],
        });

        await HideAsync(replay, EnemySpell("Crushing Smash"));

        replay.Enemies.Casts.ShouldBeEmpty();
        Presses(replay, TimelineRow.Casts).ShouldHaveSingleItem().Ability.ShouldBe("Crushing Smash");

        await HideAsync(replay, PlayerSpell("Crushing Smash"));

        Presses(replay, TimelineRow.Casts).ShouldBeEmpty();
    }

    [Fact]
    public async Task The_name_of_an_ability_s_row_offers_its_spell()
    {
        var replay = await ReplayOfRunAAsync();
        replay.ToggleEnemyRowCommand.Execute(null);

        replay.SpellsOfAbility("Savage Rend").ShouldBe([EnemySpell("Savage Rend")]);
        replay.SpellsOfAbility("No such ability").ShouldBeEmpty();
    }

    [Fact]
    public async Task A_death_from_a_hidden_spell_is_still_on_the_lane()
    {
        var replay = await ReplayOfRunAAsync();
        var events = replay.Party.Lanes[HealerLane].Events.Count;

        await HideAsync(replay, EnemySpell("Crushing Smash"));

        replay.Party.Lanes[HealerLane].Events.Count.ShouldBe(events);
    }

    [Fact]
    public async Task A_hidden_spell_stays_hidden_after_a_restart()
    {
        var replay = await ReplayOfRunAAsync();
        await HideAsync(replay, EnemySpell("Savage Rend"));
        await HideAsync(replay, PlayerSpell("Riptide"));
        replay.BackCommand.Execute(null);

        var library = _harness.Restart();
        var shell = new ShellViewModel(_session, library, _harness.NewSettings(_session), new StatusBarViewModel(_session, _harness.Budget, _harness.Time, new AppInfo("0.1.0"), _harness.GameDataView, _harness.ToolsView, _harness.RecorderView), _harness.Replays, _harness.ViewSettings, _harness.GameData, _harness.RunLibrary, _harness.ToolSession, _harness.Footage);
        await shell.StartAsync(Cancel);
        library.Runs.Single().OpenCommand.Execute(null);
        var reopened = shell.CurrentScreen.ShouldBeOfType<ReplayViewModel>();
        await reopened.LoadTask;

        CastsOf(reopened, "Savage Rend").ShouldBe(0);
        HealerDebuffs(reopened).ShouldBeEmpty();
        Presses(reopened, TimelineRow.Casts).ShouldNotContain(press => press.Ability == "Riptide");
    }

    [Fact]
    public async Task A_hidden_spell_that_cannot_be_saved_is_hidden_until_the_app_closes_and_the_screen_says_so()
    {
        var replay = await ReplayOfRunAAsync();
        _harness.ViewSettingsStore.SaveFailure = new IOException("The disk is full");

        await HideAsync(replay, EnemySpell("Savage Rend"));

        CastsOf(replay, "Savage Rend").ShouldBe(0);
        replay.ShowsViewSettingUnsaved.ShouldBeTrue();
    }

    [Fact]
    public async Task A_hidden_spell_is_not_named_in_a_Spike_s_tooltip()
    {
        var replay = await ReplayOfRunAAsync();

        await HideAsync(replay, EnemySpell("Primal Roar"));

        replay.HitTest(TimelineRow.Axis, Plot(replay), Seconds(145)).ShouldNotBeNull().Detail.ShouldBe("Savage Rend\nPrevious / next: PgUp PgDn");
    }
}
