using System.Text;
using Runwind.Core.Logs;
using Runwind.Core.WarcraftLogs;
using Runwind.Testing;
using Shouldly;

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

    [Fact]
    public void The_registry_picks_the_parser_for_the_kind_of_Log_and_fails_clearly_for_none()
    {
        new LogParserRegistry([Parser]).ParserFor(new LogLocator.WarcraftLogs("AbCd", 1)).ShouldBe(Parser);
        Should.Throw<InvalidOperationException>(() => new LogParserRegistry([]).ParserFor(new LogLocator.WarcraftLogs("AbCd", 1))).Message.ShouldContain("No Log parser");
    }
}
