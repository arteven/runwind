using Runwind.Core.Runs;
using Runwind.Core.WarcraftLogs;
using Runwind.Testing;
using Shouldly;

namespace Runwind.Core.Tests;

// The Logs of the committed sample Runs: their fights are read, and the match rule finds the Run in them.
// The Logs are added by `mise run fixtures` (it needs $WCL_TOKEN); until they are committed these skip.
public class FixtureLogsTests
{
    private const string Missing = "The fixtures hold no Logs yet: run `mise run fixtures` with WCL_TOKEN set and commit the result.";

    public static TheoryData<string> Runs => new() { "A", "B" };

    private static FixtureRun Fixture(string name) => name == "A" ? FixtureRuns.A : FixtureRuns.B;

    [Theory]
    [MemberData(nameof(Runs))]
    public void The_Log_of_a_sample_Run_matches_its_Raider_IO_run_to_the_millisecond(string name)
    {
        Assert.SkipUnless(FixtureRuns.HasLogs, Missing);
        var run = Fixture(name);
        var facts = RaiderIoRunParser.Parse(run.Origin, FixtureRuns.ReadSnapshot(run)).ShouldBeOfType<RunFactsResult.Parsed>().Facts;
        var fights = WarcraftLogsReportParser.ReadFights(FixtureRuns.ReadLogFile(run, "report")).ShouldBeOfType<ReportRead.Fights>().Items;

        var match = LogMatch.Find(new LogRunKey(facts.Dungeon, facts.Level, facts.ClearTime), fights, named: null);

        match.ShouldBeOfType<LogMatchResult.Matched>().Fight.KeystoneTime.ShouldBe((long)facts.ClearTime.TotalMilliseconds);
    }

    [Theory]
    [MemberData(nameof(Runs))]
    public void A_sample_Log_holds_every_response_a_Log_is_made_of(string name)
    {
        Assert.SkipUnless(FixtureRuns.HasLogs, Missing);
        var run = Fixture(name);

        foreach (var file in new[] { "report", "fight", "abilities" })
        {
            FixtureRuns.ReadLogFile(run, file).ShouldNotBeEmpty();
        }

        foreach (var stream in new[] { "player-casts", "buffs", "debuffs", "damage-taken", "deaths", "interrupts", "dispels", "enemy-casts" })
        {
            FixtureRuns.ReadLogFile(run, $"events-{stream}-1").ShouldNotBeEmpty();
        }
    }
}
