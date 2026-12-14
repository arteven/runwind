using System.Text;
using Runwind.Core.Logs;
using Runwind.Core.Replay;
using Runwind.Core.Time;
using Runwind.Core.WarcraftLogs;
using Runwind.Testing;
using Shouldly;
using Hit = Runwind.Testing.WarcraftLogsReportJson.DamageTaken;

namespace Runwind.Core.Tests;

public class WarcraftLogsLogParserTests
{
    private static readonly WarcraftLogsLogParser Parser = new();

    private static LogFile FightFile(WarcraftLogsReportJson report) =>
        new(WarcraftLogsLogParser.FightFileName, WarcraftLogsReportJson.Bytes(report.FightHeaderAnswer(report.Fights[0].Id)));

    [Fact]
    public void Pulls_are_timed_from_the_start_of_the_fight_not_the_start_of_the_report()
    {
        var report = new WarcraftLogsReportJson
        {
            Fights =
            [
                new WarcraftLogsReportJson.Fight(
                    3,
                    Start: 500_000,
                    End: 2_000_000,
                    Pulls: [new("Trash", 0, 20_000, 70_000), new("Boss", 2005, 100_000, 160_000)]),
            ],
        };

        var events = Parser.Parse([FightFile(report)]).ShouldBeOfType<LogParseResult.Parsed>().Events;

        events.End.Milliseconds.ShouldBe(1_500_000);
        events.Pulls.Select(pull => (pull.Name, pull.IsBoss, pull.Start.Milliseconds, pull.End.Milliseconds))
            .ShouldBe([("Trash", false, 20_000L, 70_000L), ("Boss", true, 100_000L, 160_000L)]);
    }

    [Fact]
    public void A_Pull_carries_the_enemy_actors_the_Log_lists_for_it()
    {
        var report = new WarcraftLogsReportJson
        {
            Fights = [new(1, Pulls: [new("Trash", 0, 1000, 2000) { Enemies = [(40, 2001)] }, new("Boss", 2005, 3000, 4000) { Enemies = [(41, 8801), (42, 8802)] }, new("Bare", 0, 5000, 6000)])],
        };

        var events = Parser.Parse([FightFile(report)]).ShouldBeOfType<LogParseResult.Parsed>().Events;

        events.Pulls.Select(pull => pull.Actors.Select(actor => (actor.Id, actor.GameId)).ToArray())
            .ShouldBe([[(40, 2001)], [(41, 8801), (42, 8802)], []]);
    }

    [Fact]
    public void An_encounter_id_of_zero_is_trash()
    {
        var report = new WarcraftLogsReportJson { Fights = [new(1, Pulls: [new("A", 0, 1000, 2000), new("B", 1, 3000, 4000)])] };

        var events = Parser.Parse([FightFile(report)]).ShouldBeOfType<LogParseResult.Parsed>().Events;

        events.Pulls.Select(pull => pull.IsBoss).ShouldBe([false, true]);
    }

    [Fact]
    public void A_fight_with_no_pulls_gives_none()
    {
        var report = new WarcraftLogsReportJson { Fights = [new(1)] };

        Parser.Parse([FightFile(report)]).ShouldBeOfType<LogParseResult.Parsed>().Events.Pulls.ShouldBeEmpty();
    }

    [Fact]
    public void A_Log_without_a_fight_header_is_unreadable()
    {
        Parser.Parse([new LogFile("abilities", "{}"u8.ToArray())]).ShouldBeOfType<LogParseResult.Unreadable>();
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("""{"data":{"reportData":{"report":{"fights":[]}}}}""")]
    [InlineData("""{"data":{"reportData":{"report":{"fights":[{"id":1}]}}}}""")]
    [InlineData("""{"errors":[{"message":"This report does not exist."}],"data":{"reportData":null}}""")]
    public void A_fight_header_that_is_not_one_fight_with_a_start_and_end_is_unreadable(string body)
    {
        Parser.Parse([new LogFile(WarcraftLogsLogParser.FightFileName, Encoding.UTF8.GetBytes(body))]).ShouldBeOfType<LogParseResult.Unreadable>();
    }

    [Fact]
    public void A_pull_without_times_is_skipped()
    {
        var body = """{"data":{"reportData":{"report":{"fights":[{"id":1,"startTime":0,"endTime":9000,"dungeonPulls":[{"name":"x"},{"name":"y","encounterID":0,"startTime":1000,"endTime":2000}]}]}}}}""";

        var events = Parser.Parse([new LogFile(WarcraftLogsLogParser.FightFileName, Encoding.UTF8.GetBytes(body))]).ShouldBeOfType<LogParseResult.Parsed>().Events;

        events.Pulls.Select(pull => pull.Name).ShouldBe(["y"]);
    }

    // The party is Tank (1) and Healer (2); enemy 40, the player's pet 60, and the player's own spell 9100.
    private static CombatEvents ParseDamage(params Hit[] damage)
    {
        var report = new WarcraftLogsReportJson
        {
            Players = [(1, "Tank1"), (2, "Healer1")],
            Enemies = [(40, "Territorial Matriarch")],
            Pets = [(60, "Imp")],
            Abilities = [(9001, "Crushing Smash"), (9100, "Spirit Link")],
            Damage = damage,
            Fights = [new(1)],
        };
        var fight = report.Fights[0];
        return Parser.Parse(
        [
            FightFile(report),
            new(WarcraftLogsLogParser.AbilitiesFileName, WarcraftLogsReportJson.Bytes(report.AbilitiesAnswer())),
            new($"{WarcraftLogsLogParser.DamageTakenFilePrefix}1", WarcraftLogsReportJson.Bytes(WarcraftLogsReportJson.EventsAnswer(null, report.DamageEvents(fight)))),
        ]).ShouldBeOfType<LogParseResult.Parsed>().Events;
    }

    [Fact]
    public void Damage_an_enemy_did_counts_with_what_the_shields_took_whether_or_not_the_event_says_the_health_left()
    {
        var events = ParseDamage(
            new Hit(5000, 1, 40, 9001, HitPoints: 700_000, Amount: 250_000, Absorbed: 50_000),
            new Hit(6000, 2, 40, 9001, HitPoints: null, Amount: 100_000));

        events.Damage.ShouldBe(
        [
            new PlayerDamage(new LogTime(5000), 1, "Crushing Smash", 300_000) { AbilityId = 9001, SourceId = 40 },
            new PlayerDamage(new LogTime(6000), 2, "Crushing Smash", 100_000) { AbilityId = 9001, SourceId = 40 },
        ]);
        events.Hits.ShouldHaveSingleItem().Time.ShouldBe(new LogTime(5000));
    }

    [Fact]
    public void Damage_that_took_nothing_or_that_a_friend_did_is_not_enemy_damage()
    {
        var events = ParseDamage(
            new Hit(1000, 1, 40, 9001, HitPoints: 900_000, Amount: 0),
            new Hit(2000, 1, 2, 9100, HitPoints: 800_000, Amount: 90_000), // another player: Spirit Link spreading damage
            new Hit(3000, 1, 60, 9001, HitPoints: 700_000, Amount: 90_000), // a pet
            new Hit(4000, 99, 40, 9001, HitPoints: 700_000, Amount: 90_000)); // someone who is not a player of the Log

        events.Damage.ShouldBeEmpty();
    }

    [Fact]
    public void Damage_to_a_player_is_counted_even_when_the_event_carries_the_source_s_health()
    {
        var events = ParseDamage(new Hit(1000, 1, 40, 9001, HitPoints: 30_000, ResourceActor: 1, Amount: 90_000));

        events.Damage.ShouldHaveSingleItem().Amount.ShouldBe(90_000);
        events.Hits.ShouldBeEmpty();
    }

    [Fact]
    public void A_player_s_health_is_the_middle_of_the_maximums_the_Log_gave_for_them()
    {
        var events = ParseDamage(
            new Hit(1000, 1, 40, 9001, HitPoints: 1, MaxHitPoints: 900_000),
            new Hit(2000, 1, 40, 9001, HitPoints: 1, MaxHitPoints: 1_000_000),
            new Hit(3000, 1, 40, 9001, HitPoints: 1, MaxHitPoints: 1_100_000),
            new Hit(4000, 1, 40, 9001, HitPoints: 1, MaxHitPoints: 7_000_000, ResourceActor: 1), // the enemy's, not theirs
            new Hit(5000, 2, 40, 9001, HitPoints: null, Amount: 5));

        events.Players.Single(player => player.Id == 1).MaxHitPoints.ShouldBe(1_000_000);
        events.Players.Single(player => player.Id == 2).MaxHitPoints.ShouldBe(0);
    }

    [Fact]
    public void Plain_swings_are_marked_as_auto_attacks()
    {
        var report = new WarcraftLogsReportJson { Players = [(1, "Tank1")], Enemies = [(40, "Matriarch")], Damage = [new(1000, 1, 40, 1, null, Amount: 5)], Fights = [new(1)] };
        var fight = report.Fights[0];

        var events = Parser.Parse(
        [
            FightFile(report),
            new(WarcraftLogsLogParser.AbilitiesFileName, WarcraftLogsReportJson.Bytes(report.AbilitiesAnswer())),
            new($"{WarcraftLogsLogParser.DamageTakenFilePrefix}1", WarcraftLogsReportJson.Bytes(WarcraftLogsReportJson.EventsAnswer(null, report.DamageEvents(fight)))),
        ]).ShouldBeOfType<LogParseResult.Parsed>().Events;

        var swing = events.Damage.ShouldHaveSingleItem();
        swing.Ability.ShouldBe("Melee");
        swing.IsAutoAttack.ShouldBeTrue();
    }

    [Fact]
    public void The_registry_picks_the_parser_for_the_kind_of_Log_and_fails_clearly_for_none()
    {
        new LogParserRegistry([Parser]).ParserFor(new LogLocator.WarcraftLogs("AbCd", 1)).ShouldBe(Parser);
        Should.Throw<InvalidOperationException>(() => new LogParserRegistry([]).ParserFor(new LogLocator.WarcraftLogs("AbCd", 1))).Message.ShouldContain("No Log parser");
    }
}
