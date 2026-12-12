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

    private static CombatEvents Events(params CombatPull[] pulls) => new(new LogTime(600_000), [.. pulls]);

    private static CombatPull Pull(string name, bool boss, long start, long end) => new(name, boss, new LogTime(start), new LogTime(end), []);

    // Run A's Log, through the real parser: three bosses and nine trash Pulls.
    private static CombatEvents RunAEvents()
    {
        var report = SampleLogs.RunA(Facts.Dungeon, Facts.Level, (long)Facts.ClearTime.TotalMilliseconds);
        var file = new Logs.LogFile(WarcraftLogsLogParser.FightFileName, WarcraftLogsReportJson.Bytes(report.FightHeaderAnswer(SampleLogs.RunAFight)));
        return new WarcraftLogsLogParser().Parse([file]).ShouldBeOfType<Logs.LogParseResult.Parsed>().Events;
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
        model.Pulls[0].ShouldBe(new Pull(1, PullKind.Trash, "Pull 1", new LogTime(290_000), new LogTime(340_000), []));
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
        model.Result.ShouldBe(Facts.Result);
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
}
