using System.Collections.Immutable;
using Runwind.Core.Replay;
using Runwind.Core.Runs;
using Runwind.Core.Time;
using Runwind.Core.WarcraftLogs;
using Runwind.Testing;
using Shouldly;

namespace Runwind.Core.Tests;

public class RunModelTests
{
    private static readonly RunFacts Facts = RaiderIoRunParser.Parse(
        FixtureRuns.A.Origin,
        FixtureRuns.ReadSnapshot(FixtureRuns.A)).ShouldBeOfType<RunFactsResult.Parsed>().Facts;

    // A Log that names the whole party, so the only warnings are the ones a test is about.
    private static CombatEvents Events(params CombatPull[] pulls) => new(new LogTime(600_000), [.. pulls])
    {
        Players = [.. Facts.Roster.Select((member, index) => new LogPlayer(index + 1, member.Name))],
    };

    private static CombatPull Pull(string name, bool boss, long start, long end) => new(name, boss, new LogTime(start), new LogTime(end), []);

    // Run A's Log, through the real parser: three bosses and nine trash Pulls.
    private static CombatEvents RunAEvents()
    {
        var report = SampleLogs.RunA(Facts.Dungeon, Facts.Level, (long)Facts.ClearTime.TotalMilliseconds);
        var file = new Logs.LogFile(WarcraftLogsLogParser.FightFileName, WarcraftLogsReportJson.Bytes(report.FightHeaderAnswer(SampleLogs.RunAFight)));
        return new WarcraftLogsLogParser().Parse([file]).ShouldBeOfType<Logs.LogParseResult.Parsed>().Events;
    }

    // The number of the Pull each cast is filed under: trash from 0 to 60 s, then a boss Pull from 61 to 120 s.
    private static int? PullOfCast(long at, bool byBoss = false)
    {
        var events = Events(Pull("Trash", false, 0, 60_000), Pull("Boss", true, 61_000, 120_000)) with
        {
            EnemyCasts = [new EnemyCast(new LogTime(at), 40, "Caster", 9001, "Smash") { ByBoss = byBoss }],
        };
        return RunModel.Build(Facts, events, catalog: null).EnemyCasts.Single().Pull?.Number;
    }

    [Fact]
    public void A_cast_inside_one_Pull_is_that_Pull_s_even_at_the_edge_of_the_one_before()
    {
        PullOfCast(61_200).ShouldBe(2);
    }

    [Theory]
    [InlineData(60_200, 1)]
    [InlineData(60_800, 2)]
    public void A_cast_between_two_Pulls_near_both_is_the_nearer_one_s(long at, int pull)
    {
        PullOfCast(at).ShouldBe(pull);
    }

    // The boss's opening cast, begun before its Pull is marked as started.
    [Fact]
    public void A_boss_s_cast_between_Pulls_is_the_boss_Pull_s_even_when_the_trash_one_is_nearer()
    {
        PullOfCast(60_200, byBoss: true).ShouldBe(2);
    }

    [Fact]
    public void A_Pull_keeps_the_enemy_actors_the_Log_listed_for_it()
    {
        ImmutableArray<EnemyActor> boss = [new EnemyActor(41, 8801), new EnemyActor(42, 8802)];
        var events = Events(Pull("Boss", true, 10_000, 40_000) with { Actors = boss });

        var model = RunModel.Build(Facts, events, catalog: null);

        model.Pulls.Single().Actors.ShouldBe(boss);
    }

    [Fact]
    public void Run_A_builds_to_three_boss_Pulls_and_nine_trash_Pulls_at_the_right_times()
    {
        var model = RunModel.Build(Facts, RunAEvents(), catalog: null);

        model.Pulls.Count(pull => pull.Kind == PullKind.Boss).ShouldBe(3);
        model.Pulls.Count(pull => pull.Kind == PullKind.Trash).ShouldBe(9);
        model.Pulls.Select(pull => pull.Number).ShouldBe(Enumerable.Range(1, 12));

        // Seconds from dungeonstart, as the Log's fight header lists them.
        model.Pulls[0].ShouldBe(new Pull(1, PullKind.Trash, "Pull 1", new LogTime(40_000), new LogTime(100_000), []));
        model.Pulls[3].ShouldBe(new Pull(4, PullKind.Boss, "Hoardmonger", new LogTime(540_000), new LogTime(600_000), []));
        model.Pulls[11].ShouldBe(new Pull(12, PullKind.Boss, "Nalorakk", new LogTime(1_340_000), new LogTime(1_440_000), []));
        model.Pulls.Where(pull => pull.Kind == PullKind.Boss).Select(pull => pull.Name).ShouldBe(["Hoardmonger", "Sentinel of Winter", "Nalorakk"]);
    }

    [Fact]
    public void The_model_holds_the_Run_and_how_long_the_Replay_lasts_from_Key_start()
    {
        var model = RunModel.Build(Facts, Events(), catalog: null);

        model.Dungeon.ShouldBe(Facts.Dungeon);
        model.Level.ShouldBe(Facts.Level);
        model.Outcome.ShouldBe(Facts.Outcome);
        model.End.ShouldBe(new LogTime(600_000));
        model.Duration.ShouldBe(TimeSpan.FromMilliseconds(591_000));
    }

    [Fact]
    public void Build_is_pure_the_same_input_gives_the_same_model()
    {
        var events = RunAEvents();

        var first = RunModel.Build(Facts, events, catalog: null);
        var second = RunModel.Build(Facts, events, catalog: null);

        second.Pulls.ShouldBe(first.Pulls);
        second.Warnings.ShouldBe(first.Warnings);
        second.End.ShouldBe(first.End);
    }

    [Fact]
    public void Build_does_not_change_its_input_and_the_model_is_immutable()
    {
        var pulls = ImmutableArray.Create(Pull("B", false, 30_000, 40_000), Pull("A", false, 10_000, 20_000));
        var events = new CombatEvents(new LogTime(600_000), pulls);

        var model = RunModel.Build(Facts, events, catalog: null);

        events.Pulls.ShouldBe(pulls);
        model.Pulls.Select(pull => pull.Name).ShouldBe(["A", "B"]);
    }

    [Fact]
    public void Pulls_are_numbered_in_the_order_they_began_whatever_order_the_Log_listed_them()
    {
        var model = RunModel.Build(Facts, Events(Pull("late", true, 300_000, 360_000), Pull("early", false, 20_000, 80_000)), catalog: null);

        model.Pulls.Select(pull => (pull.Number, pull.Name)).ShouldBe([(1, "early"), (2, "late")]);
    }

    [Fact]
    public void A_Pull_with_no_usable_time_is_left_out_and_reported_with_a_count()
    {
        var model = RunModel.Build(
            Facts,
            Events(
                Pull("ends before it starts", false, 50_000, 40_000),
                Pull("before the Log", false, -5_000, 40_000),
                Pull("after the Log", false, 700_000, 710_000),
                Pull("fine", false, 60_000, 90_000)),
            catalog: null);

        model.Pulls.Select(pull => pull.Name).ShouldBe(["fine"]);
        model.Warnings.ShouldBe([new BuildWarning("Pulls with no usable time were left out", 3)]);
    }

    [Fact]
    public void A_Pull_that_runs_past_the_end_of_the_Log_is_cut_there()
    {
        var model = RunModel.Build(Facts, Events(Pull("long", false, 590_000, 650_000)), catalog: null);

        model.Pulls.ShouldHaveSingleItem().End.ShouldBe(new LogTime(600_000));
    }

    [Fact]
    public void A_Log_with_no_Pulls_builds_an_empty_model_without_warnings()
    {
        var model = RunModel.Build(Facts, Events(), catalog: null);

        model.Pulls.ShouldBeEmpty();
        model.Warnings.ShouldBeEmpty();
    }

    // Some damage events carry the attacker's health instead of the victim's: the Log says whose it is.
    [Fact]
    public void Damage_that_reports_the_health_of_its_source_is_not_a_Near_death()
    {
        var model = ModelOfRunAWith(
            new WarcraftLogsReportJson.DamageTaken(100_000, 1, 40, 9001, HitPoints: 30_000, ResourceActor: 1),
            new WarcraftLogsReportJson.DamageTaken(200_000, 1, 40, 9001, HitPoints: 40_000));

        var near = model.Party.SelectMany(lane => lane.Events).ShouldHaveSingleItem().ShouldBeOfType<PartyEvent.NearDeath>();
        near.Time.ShouldBe(new LogTime(200_000));
        near.HealthPercent.ShouldBe(4);
    }

    // 8% at 100 s, then 15% every 4 s until 116 s, then the death at 120 s.
    [Theory]
    [InlineData(5, new int[0])]
    [InlineData(10, new[] { 100 })]
    [InlineData(20, new[] { 100 })] // The hits at 15% lead on to the death, but they don't take the 8% moment with them.
    public void A_higher_threshold_keeps_the_Near_deaths_of_a_lower_one(int percent, int[] seconds)
    {
        var model = ModelOfRunAWith(
            NearDeathThreshold.FromPercent(percent),
            [(1, 120_000)],
            Low(100_000, 80_000),
            Low(104_000, 150_000),
            Low(108_000, 150_000),
            Low(112_000, 150_000),
            Low(116_000, 150_000));

        NearDeathSeconds(model).ShouldBe(seconds);
    }

    [Theory]
    [InlineData(10)]
    [InlineData(20)] // The hit at 15% is now low too, but it doesn't make the two moments one.
    public void Two_Near_deaths_are_not_made_one_by_a_higher_threshold(int percent)
    {
        var model = ModelOfRunAWith(
            NearDeathThreshold.FromPercent(percent),
            [],
            Low(100_000, 80_000),
            Low(104_000, 150_000),
            Low(108_000, 90_000));

        NearDeathSeconds(model).ShouldBe([100, 108]);
    }

    [Fact]
    public void Low_health_after_a_death_is_not_part_of_the_run_up_to_it()
    {
        var model = ModelOfRunAWith(null, [(1, 102_000)], Low(100_000, 50_000), Low(104_000, 80_000));

        NearDeathSeconds(model).ShouldBe([104]);
    }

    private static WarcraftLogsReportJson.DamageTaken Low(long at, long hitPoints) => new(at, 1, 40, 9001, hitPoints);

    private static int[] NearDeathSeconds(RunModel model) =>
        [.. model.Party.SelectMany(lane => lane.Events).OfType<PartyEvent.NearDeath>().Select(near => (int)((near.Time - LogTime.Zero).TotalSeconds))];

    [Fact]
    public void A_party_member_the_Log_does_not_name_has_an_empty_lane_marked_as_such_and_is_reported()
    {
        var events = new CombatEvents(new LogTime(600_000), []) { Players = [new LogPlayer(1, "Somebody else")] };

        var model = RunModel.Build(Facts, events, catalog: null);

        model.Party.Select(lane => lane.Member).ShouldBe(Facts.Roster);
        model.Party.ShouldAllBe(lane => lane.Gap == LaneGap.NotInLog && lane.Events.Count == 0);
        model.Warnings.ShouldBe([new BuildWarning("Party members the Log does not name have no deaths or Near-deaths", Facts.Roster.Length)]);
    }

    [Fact]
    public void A_Log_with_no_player_names_is_marked_and_reported_as_that()
    {
        var model = RunModel.Build(Facts, new CombatEvents(new LogTime(600_000), []), catalog: null);

        model.Party.ShouldAllBe(lane => lane.Gap == LaneGap.NoPlayerNames && lane.Events.Count == 0);
        model.Warnings.ShouldBe([new BuildWarning("The Log holds no player names, so there are no deaths or Near-deaths", Facts.Roster.Length)]);
    }

    // Run A's roster against a Log that names it, with the given damage.
    private static RunModel ModelOfRunAWith(params WarcraftLogsReportJson.DamageTaken[] damage) => ModelOfRunAWith(null, [], damage);

    private static RunModel ModelOfRunAWith(
        NearDeathThreshold? nearDeathAt,
        (int Player, long At)[] deaths,
        params WarcraftLogsReportJson.DamageTaken[] damage)
    {
        var report = new WarcraftLogsReportJson
        {
            Players = [.. Facts.Roster.Select((member, index) => (index + 1, member.Name))],
            Enemies = [(40, "Territorial Matriarch")],
            Abilities = [(9001, "Crushing Smash")],
            Damage = damage,
            Deaths = [.. deaths.Select(death => new WarcraftLogsReportJson.Death(death.At, death.Player, 40, 9001))],
            Fights = SampleLogs.RunA(Facts.Dungeon, Facts.Level, (long)Facts.ClearTime.TotalMilliseconds).Fights,
        };
        var fight = report.Fights[0];
        Logs.LogFile[] files =
        [
            new(WarcraftLogsLogParser.FightFileName, WarcraftLogsReportJson.Bytes(report.FightHeaderAnswer(SampleLogs.RunAFight))),
            new(WarcraftLogsLogParser.AbilitiesFileName, WarcraftLogsReportJson.Bytes(report.AbilitiesAnswer())),
            new($"{WarcraftLogsLogParser.DamageTakenFilePrefix}1", WarcraftLogsReportJson.Bytes(WarcraftLogsReportJson.EventsAnswer(null, report.DamageEvents(fight)))),
            new($"{WarcraftLogsLogParser.DeathsFilePrefix}1", WarcraftLogsReportJson.Bytes(WarcraftLogsReportJson.EventsAnswer(null, report.DeathEvents(fight)))),
        ];
        var events = new WarcraftLogsLogParser().Parse(files).ShouldBeOfType<Logs.LogParseResult.Parsed>().Events;
        return RunModel.Build(Facts, events, catalog: null, nearDeathAt);
    }
}
