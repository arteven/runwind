using Runwind.Core.Replay;
using Runwind.Core.Time;
using Runwind.Testing;
using Runwind.ViewModels.Replay;
using Runwind.ViewModels.Status;
using Shouldly;
using Casting = Runwind.Testing.WarcraftLogsReportJson.EnemyCasting;
using Hit = Runwind.Testing.WarcraftLogsReportJson.DamageTaken;

namespace Runwind.ViewModels.Tests;

// The Enemy row: what of the enemies' casts it shows, the toggle, the expanded rows and the tooltips.
// Run A's casts are SampleLogs'.
public partial class ReplayTests
{
    // The width of a mark's icon on the default 3-minute window: what the plot passes as tolerance.
    private static readonly TimeSpan MarkWidth = TimeSpan.FromSeconds(2);

    private static string[] AbilitiesShown(ReplayViewModel replay, PullKind kind) =>
    [
        .. replay.Enemies.Casts
            .Where(cast => cast.Pull?.Kind == kind)
            .Select(cast => $"{cast.Caster}: {cast.Ability}")
            .Distinct()
            .Order(StringComparer.Ordinal),
    ];

    private static int CastsOf(ReplayViewModel replay, string ability) => replay.Enemies.Casts.Count(cast => cast.Ability == ability);

    private static async Task ShowAllCastsAsync(ReplayViewModel replay)
    {
        replay.ToggleShowAllCastsCommand.Execute(null);
        await replay.SaveTask;
    }

    // Run A with another Log than SampleLogs': its own casts and damage.
    private async Task<ReplayViewModel> ReplayOfRunAWithAsync(Func<WarcraftLogsReportJson, WarcraftLogsReportJson> change)
    {
        _harness.LogSource.Add(change(SampleLogs.RunA(RunA.Dungeon, RunA.Level, (long)RunA.ClearTime.TotalMilliseconds)));
        return await ReplayOfRunAAsync();
    }

    [Fact]
    public async Task Run_A_has_769_enemy_casts_288_on_its_boss_Pulls_and_479_on_its_trash_Pulls()
    {
        var replay = await ReplayOfRunAAsync();
        await ShowAllCastsAsync(replay);

        replay.Enemies.Casts.Length.ShouldBe(769);
        replay.Enemies.Casts.Count(cast => cast.Pull?.Kind == PullKind.Boss).ShouldBe(288);
        replay.Enemies.Casts.Count(cast => cast.Pull?.Kind == PullKind.Trash).ShouldBe(479);
        replay.Enemies.Casts.Count(cast => cast.Pull is null).ShouldBe(2);
    }

    [Fact]
    public async Task A_cast_just_outside_a_Pull_s_edges_is_the_Pull_s()
    {
        // Pull 1 runs from 40 s to 100 s.
        var replay = await ReplayOfRunAWithAsync(report => report with { EnemyCasts = [new(38_500, 40, 9001), new(101_500, 40, 9001), new(101_600, 40, 9001)] });

        replay.Enemies.Casts.Select(cast => cast.Pull?.Number).ShouldBe([1, 1, null]);
    }

    [Fact]
    public async Task With_Show_all_casts_off_trash_shows_only_what_the_Log_promotes()
    {
        var replay = await ReplayOfRunAAsync();

        replay.ShowAllCasts.ShouldBeFalse();
        AbilitiesShown(replay, PullKind.Trash).ShouldBe(["Territorial Matriarch: Crushing Smash", "Territorial Matriarch: Savage Rend"]);
        replay.Enemies.Casts.Count(cast => cast.Pull?.Kind == PullKind.Trash).ShouldBe(117);
    }

    [Fact]
    public async Task With_Show_all_casts_off_a_boss_Pull_shows_everything_the_boss_casts_and_of_its_adds_only_what_is_dangerous()
    {
        var replay = await ReplayOfRunAAsync();

        AbilitiesShown(replay, PullKind.Boss).ShouldBe(
        [
            "Nalorakk: Earthshatter Slam",
            "Nalorakk: Echoing Maul",
            "Nalorakk: Primal Roar",
            "Sentinel of Winter: Earthshatter Slam",
            "Sentinel of Winter: Glacial Torment",
            "The Hoardmonger: Earthshatter Slam",
            "The Hoardmonger: Shoot",
        ]);
        replay.Enemies.Casts.Count(cast => cast.Pull?.Kind == PullKind.Boss).ShouldBe(192);
    }

    [Fact]
    public async Task Casts_between_Pulls_show_only_when_dangerous_even_a_boss_s()
    {
        var replay = await ReplayOfRunAWithAsync(report => report with { EnemyCasts = [new(200_000, 41, 9105), new(201_000, 41, 9002)] });

        replay.Enemies.Casts.ShouldHaveSingleItem().Ability.ShouldBe("Primal Roar");
    }

    [Fact]
    public async Task Show_all_casts_shows_every_cast_and_is_remembered_after_a_restart()
    {
        var replay = await ReplayOfRunAAsync();
        replay.Enemies.Casts.Length.ShouldBe(310);
        var model = replay.Model;

        await ShowAllCastsAsync(replay);

        replay.ShowAllCasts.ShouldBeTrue();
        replay.Enemies.Casts.Length.ShouldBe(769);
        replay.Model.ShouldBeSameAs(model, "a view filter needs no new model");
        _harness.ViewSettingsStore.Saved.ShowAllCasts.ShouldBe(true);
        replay.BackCommand.Execute(null);

        var library = _harness.Restart();
        var shell = new ShellViewModel(_session, library, new SettingsViewModel(_session, _harness.ViewSettings), new StatusBarViewModel(_session, _harness.Budget, _harness.Time, new AppInfo("0.1.0")), _harness.Replays, _harness.ViewSettings);
        await shell.StartAsync(Cancel);
        library.Runs.Single().OpenCommand.Execute(null);
        var reopened = shell.CurrentScreen.ShouldBeOfType<ReplayViewModel>();
        await reopened.LoadTask;

        reopened.ShowAllCasts.ShouldBeTrue();
        reopened.Enemies.Casts.Length.ShouldBe(769);
    }

    [Fact]
    public async Task Turning_Show_all_casts_off_hides_them_again()
    {
        var replay = await ReplayOfRunAAsync();
        await ShowAllCastsAsync(replay);

        await ShowAllCastsAsync(replay);

        replay.Enemies.Casts.Length.ShouldBe(310);
        _harness.ViewSettingsStore.Saved.ShowAllCasts.ShouldBe(false);
    }

    [Fact]
    public async Task A_toggle_that_cannot_be_saved_still_applies_and_the_row_says_so()
    {
        var replay = await ReplayOfRunAAsync();
        _harness.ViewSettingsStore.SaveFailure = new UnauthorizedAccessException("read-only");

        await ShowAllCastsAsync(replay);

        replay.Enemies.Casts.Length.ShouldBe(769);
        EnemyHeader(replay).Warning.ShouldNotBeNull().Title.ShouldBe("Couldn't save this");

        _harness.ViewSettingsStore.SaveFailure = null;
        await ShowAllCastsAsync(replay);
        EnemyHeader(replay).Warning.ShouldBeNull();
    }

    [Fact]
    public async Task The_row_s_header_says_which_casts_it_shows()
    {
        var replay = await ReplayOfRunAAsync();

        EnemyHeader(replay).Label.ShouldBe("Enemy abilities");
        EnemyHeader(replay).Sublabel.ShouldBe("Needs game data");

        await ShowAllCastsAsync(replay);

        EnemyHeader(replay).Sublabel.ShouldBe("All casts");
    }

    [Fact]
    public async Task The_Enemy_row_sits_between_the_Pull_strip_and_the_party_lanes()
    {
        var replay = await ReplayOfRunAAsync();

        replay.Layout.Rows.Take(4).Select(row => row.Row).ShouldBe([TimelineRow.Axis, TimelineRow.Pulls, TimelineRow.Enemy, TimelineRow.Lane]);
    }

    // The threshold

    [Fact]
    public async Task An_ability_that_caused_a_Near_death_at_10_percent_but_not_at_5_stops_being_dangerous_when_the_threshold_changes()
    {
        var replay = await ReplayOfRunAAsync();
        CastsOf(replay, "Savage Rend").ShouldBe(54);

        await ChooseNearDeathAtAsync(replay, 5);

        CastsOf(replay, "Savage Rend").ShouldBe(0);
        CastsOf(replay, "Crushing Smash").ShouldBe(64, "it killed the healer, whatever the threshold");

        await ChooseNearDeathAtAsync(replay, 10);

        CastsOf(replay, "Savage Rend").ShouldBe(54);
    }

    // Damage and cast ids

    [Fact]
    public async Task A_damage_id_that_killed_flags_the_casts_of_the_same_name_from_the_same_caster()
    {
        const int Tender = 44;
        const int Matriarch = 40;
        const int DiveCast = 1238440;
        const int DiveCastAgain = 1238441;
        const int DiveDamage = 1238439;
        var replay = await ReplayOfRunAWithAsync(report => report with
        {
            Abilities = [.. report.Abilities, (DiveCast, "Razor Dive"), (DiveCastAgain, "Razor Dive"), (DiveDamage, "Razor Dive")],
            Damage = [new Hit(61_000, 2, Tender, DiveDamage, HitPoints: 0)],
            Deaths = [new(61_000, 2, Tender, DiveDamage)],
            EnemyCasts =
            [
                new Casting(50_000, Tender, DiveCast),
                new Casting(60_000, Tender, DiveCastAgain),
                new Casting(70_000, Matriarch, DiveCast),
            ],
        });

        // The Matriarch's cast has the name but not the caster.
        replay.Enemies.Casts.Select(cast => (cast.Caster, cast.AbilityId))
            .ShouldBe([("Earthwhisper Tender", DiveCast), ("Earthwhisper Tender", DiveCastAgain)]);
        replay.Enemies.Casts.ShouldAllBe(cast => cast.Dangers.SequenceEqual(new[] { DangerReason.KillingBlow }));
    }

    [Fact]
    public async Task Another_danger_rule_s_flags_show_too_and_a_flagged_damage_id_finds_its_casts()
    {
        _harness.DangerRule.Flags.Add(new DangerFlag(9101, DangerReason.NearDeath));

        var replay = await ReplayOfRunAAsync();

        AbilitiesShown(replay, PullKind.Trash).ShouldContain("Earthwhisper Tender: Shoot");
    }

    // Interrupts

    [Fact]
    public async Task An_interrupted_cast_ends_at_the_interrupt()
    {
        var replay = await ReplayOfRunAWithAsync(report => report with
        {
            EnemyCasts = [new Casting(50_000, 40, 9001) { CastMs = 2000, InterruptedAfterMs = 1200 }],
        });

        var cast = replay.Enemies.Casts.ShouldHaveSingleItem();

        cast.IsInterrupted.ShouldBeTrue();
        cast.End.ShouldBe(new LogTime(51_200));
    }

    [Fact]
    public async Task A_non_dangerous_interrupted_trash_cast_stays_hidden()
    {
        var replay = await ReplayOfRunAAsync();

        replay.Enemies.Casts.ShouldNotContain(cast => cast.Ability == "Healing Breeze");
        replay.Enemies.Casts.ShouldContain(cast => cast.Ability == "Crushing Smash" && cast.IsInterrupted);

        await ShowAllCastsAsync(replay);

        replay.Enemies.Casts.ShouldContain(cast => cast.Ability == "Healing Breeze" && cast.IsInterrupted);
    }

    // Tooltips

    [Fact]
    public async Task A_cast_s_tooltip_gives_its_name_time_caster_target_and_why_it_is_dangerous()
    {
        var replay = await ReplayOfRunAWithAsync(report => report with { EnemyCasts = [new Casting(489_000, 40, 9001) { CastMs = 2000, TargetId = 2 }] });

        var tip = replay.HitTest(TimelineRow.Enemy, Seconds(490), MarkWidth).ShouldNotBeNull();

        tip.Title.ShouldBe("Crushing Smash");
        tip.Detail.ShouldBe("8:00.0\nTerritorial Matriarch → Healer1\nDangerous: killing blow in this Run\nDangerous: caused a Near-death in this Run");
    }

    [Fact]
    public async Task An_interrupted_cast_s_tooltip_says_so_and_one_on_nobody_names_only_the_caster()
    {
        var replay = await ReplayOfRunAWithAsync(report => report with { EnemyCasts = [new Casting(489_000, 41, 9002) { CastMs = 2000, InterruptedAfterMs = 500 }] });

        var tip = replay.HitTest(TimelineRow.Enemy, Seconds(489), MarkWidth).ShouldNotBeNull();

        tip.Detail.ShouldBe("8:00.0\nNalorakk\nInterrupted\nDangerous: killing blow in this Run\nDangerous: caused a Near-death in this Run");
    }

    [Fact]
    public async Task Casts_that_overlap_are_stacked_and_each_is_hovered_on_its_own_line()
    {
        var replay = await ReplayOfRunAWithAsync(report => report with { EnemyCasts = [new Casting(489_000, 40, 9001), new Casting(489_500, 41, 9002), new Casting(500_000, 40, 9003)] });

        var stacked = replay.Enemies.Stacked(Seconds(400), Seconds(600), MarkWidth);

        stacked.Select(mark => (mark.Cast.Ability, mark.Track)).ShouldBe([("Crushing Smash", 0), ("Primal Roar", 1), ("Savage Rend", 0)]);
        replay.HitTest(TimelineRow.Enemy, Seconds(490), MarkWidth, 0).ShouldNotBeNull().Title.ShouldBe("Crushing Smash");
        replay.HitTest(TimelineRow.Enemy, Seconds(490), MarkWidth, 1).ShouldNotBeNull().Title.ShouldBe("Primal Roar");
        replay.HitTest(TimelineRow.Enemy, Seconds(495), MarkWidth).ShouldBeNull();
    }

    // Expanded

    private static TimelineRowLayout EnemyHeader(ReplayViewModel replay) => replay.Layout.Rows.Single(row => row.Row == TimelineRow.Enemy);

    private static string[] AbilityRows(ReplayViewModel replay) =>
        [.. replay.Layout.Rows.Where(row => row.Row == TimelineRow.EnemyAbility).Select(row => row.Label)];

    [Fact]
    public async Task The_Enemy_row_is_one_row_until_it_is_expanded()
    {
        var replay = await ReplayOfRunAAsync();

        replay.IsEnemyRowExpanded.ShouldBeFalse();
        AbilityRows(replay).ShouldBeEmpty();
    }

    [Fact]
    public async Task Expanded_it_has_a_row_for_each_ability_shown_in_the_Pull_in_view()
    {
        var replay = await ReplayOfRunAAsync();

        replay.ToggleEnemyRowCommand.Execute(null);

        // Key start: the playhead is before Pull 1, which fills most of the view.
        replay.IsEnemyRowExpanded.ShouldBeTrue();
        AbilityRows(replay).ShouldBe(["Crushing Smash", "Savage Rend"]);
        replay.Layout.Rows.Select(row => row.Row).Skip(2).Take(4)
            .ShouldBe([TimelineRow.Enemy, TimelineRow.EnemyAbility, TimelineRow.EnemyAbility, TimelineRow.Lane]);

        replay.ToggleEnemyRowCommand.Execute(null);
        AbilityRows(replay).ShouldBeEmpty();
    }

    [Fact]
    public async Task The_ability_rows_follow_the_Pull_the_playhead_is_in()
    {
        var replay = await ReplayOfRunAAsync();
        replay.ToggleEnemyRowCommand.Execute(null);

        replay.SeekTo(Seconds(1350));

        AbilityRows(replay).ShouldBe(["Primal Roar", "Earthshatter Slam", "Echoing Maul"], ignoreOrder: true);
    }

    [Fact]
    public async Task Panned_away_from_the_playhead_the_ability_rows_follow_the_view()
    {
        var replay = await ReplayOfRunAAsync();
        replay.SeekTo(Seconds(1350));
        replay.ToggleEnemyRowCommand.Execute(null);

        replay.Pan(TimeSpan.FromSeconds(-1350));

        AbilityRows(replay).ShouldBe(["Crushing Smash", "Savage Rend"]);
    }

    [Fact]
    public async Task With_Show_all_casts_on_the_expanded_rows_list_every_ability_of_the_Pull()
    {
        var replay = await ReplayOfRunAAsync();
        replay.ToggleEnemyRowCommand.Execute(null);

        await ShowAllCastsAsync(replay);

        AbilityRows(replay).ShouldBe(["Shoot", "Crushing Smash", "Healing Breeze", "Savage Rend"]);
    }

    [Fact]
    public async Task An_ability_row_is_hovered_for_that_ability_only()
    {
        var replay = await ReplayOfRunAWithAsync(report => report with { EnemyCasts = [new Casting(50_000, 40, 9001), new Casting(50_500, 41, 9002)] });
        replay.ToggleEnemyRowCommand.Execute(null);

        replay.HitTest(TimelineRow.EnemyAbility, Seconds(51), MarkWidth, 0).ShouldNotBeNull().Title.ShouldBe("Crushing Smash");
        replay.HitTest(TimelineRow.EnemyAbility, Seconds(51), MarkWidth, 1).ShouldNotBeNull().Title.ShouldBe("Primal Roar");
        replay.HitTest(TimelineRow.EnemyAbility, Seconds(53), MarkWidth, 0).ShouldBeNull();
    }

    // Run A with a Crushing Smash in Pull 2 (350 to 410 s) and one in Pull 3 (420 to 500 s), expanded, the playhead at `at`.
    private async Task<ReplayViewModel> ExpandedWithSmashesInPulls2And3Async(int at)
    {
        var replay = await ReplayOfRunAWithAsync(report => report with { EnemyCasts = [new Casting(400_000, 40, 9001), new Casting(430_000, 40, 9001)] });
        replay.SeekTo(Seconds(at));
        replay.ToggleEnemyRowCommand.Execute(null);
        return replay;
    }

    private static long[] OnAbilityRow(ReplayViewModel replay, string ability) =>
        [.. replay.Enemies.Visible(ability, Seconds(0), Seconds(1700), MarkWidth).Select(cast => cast.Time.Milliseconds)];

    [Fact]
    public async Task An_ability_row_draws_only_the_casts_of_the_Pull_in_view()
    {
        var replay = await ExpandedWithSmashesInPulls2And3Async(430);

        OnAbilityRow(replay, "Crushing Smash").ShouldBe([430_000L]);
        replay.HitTest(TimelineRow.EnemyAbility, Seconds(400), MarkWidth).ShouldBeNull();
        replay.HitTest(TimelineRow.EnemyAbility, Seconds(430), MarkWidth).ShouldNotBeNull();
    }

    [Fact]
    public async Task Expanded_the_Enemy_row_itself_keeps_the_casts_of_every_other_Pull()
    {
        var replay = await ExpandedWithSmashesInPulls2And3Async(430);

        replay.Enemies.Stacked(Seconds(0), Seconds(1700), MarkWidth).Select(mark => mark.Cast.Time.Milliseconds).ShouldBe([400_000L]);
        replay.HitTest(TimelineRow.Enemy, Seconds(400), MarkWidth).ShouldNotBeNull().Title.ShouldBe("Crushing Smash");
        replay.HitTest(TimelineRow.Enemy, Seconds(430), MarkWidth).ShouldBeNull("it is on its ability row");
    }

    // The two Pulls have the same ability rows, so only the casts on them say which Pull they are.
    [Fact]
    public async Task Moving_to_a_Pull_with_the_same_abilities_moves_its_casts_to_the_ability_rows()
    {
        var replay = await ExpandedWithSmashesInPulls2And3Async(430);

        replay.SeekTo(Seconds(400));

        AbilityRows(replay).ShouldBe(["Crushing Smash"]);
        OnAbilityRow(replay, "Crushing Smash").ShouldBe([400_000L]);
    }

    [Fact]
    public async Task Ids_that_share_a_name_share_a_row_and_so_do_abilities_the_Log_names_nothing()
    {
        var replay = await ReplayOfRunAWithAsync(report => report with
        {
            Abilities = [.. report.Abilities, (9201, "Razor Dive"), (9202, "Razor Dive")],
            EnemyCasts = [new(50_000, 40, 9201), new(60_000, 40, 9202), new(70_000, 40, 9301), new(80_000, 40, 9302)],
        });
        await ShowAllCastsAsync(replay);

        replay.ToggleEnemyRowCommand.Execute(null);

        AbilityRows(replay).ShouldBe(["Razor Dive", "Unknown ability"]);
        OnAbilityRow(replay, "Razor Dive").ShouldBe([50_000L, 60_000L]);
        OnAbilityRow(replay, "").ShouldBe([70_000L, 80_000L]);
    }
}
