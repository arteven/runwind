using System.Collections.Immutable;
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

    [Fact]
    public void Run_A_builds_from_its_real_Log_to_three_boss_Pulls_and_nine_trash_Pulls()
    {
        Assert.SkipUnless(FixtureRuns.HasLogs, Missing);
        var facts = RaiderIoRunParser.Parse(FixtureRuns.A.Origin, FixtureRuns.ReadSnapshot(FixtureRuns.A)).ShouldBeOfType<RunFactsResult.Parsed>().Facts;
        var files = Directory.EnumerateFiles(FixtureRuns.LogFolder(FixtureRuns.A), "*.json.gz", SearchOption.AllDirectories)
            .Select(path => new Runwind.Core.Logs.LogFile(Path.GetFileName(path)[..^".json.gz".Length], FixtureRuns.ReadLogFile(FixtureRuns.A, Path.GetFileName(path)[..^".json.gz".Length])))
            .ToList();

        var events = new WarcraftLogsLogParser().Parse(files).ShouldBeOfType<Runwind.Core.Logs.LogParseResult.Parsed>().Events;
        var model = Runwind.Core.Replay.RunModel.Build(facts, events, catalog: null);

        model.Pulls.Count(pull => pull.Kind == Runwind.Core.Replay.PullKind.Boss).ShouldBe(3);
        model.Pulls.Count(pull => pull.Kind == Runwind.Core.Replay.PullKind.Trash).ShouldBe(9);
        model.Warnings.ShouldBeEmpty();
    }

    // The p95 rule on the real Log of Run A: its threshold is 454, and it has 27 Spikes that merge into 20, and neither healer death is in one.
    [Fact]
    public void Run_A_s_real_Log_has_a_threshold_of_454_and_27_detected_Spikes_that_merge_into_20_and_neither_healer_death_is_in_one()
    {
        Assert.SkipUnless(FixtureRuns.HasLogs, Missing);
        var files = Directory.EnumerateFiles(FixtureRuns.LogFolder(FixtureRuns.A), "*.json.gz", SearchOption.AllDirectories)
            .Select(path => Path.GetFileName(path)[..^".json.gz".Length])
            .Select(name => new Runwind.Core.Logs.LogFile(name, FixtureRuns.ReadLogFile(FixtureRuns.A, name)))
            .ToList();

        var events = new WarcraftLogsLogParser().Parse(files).ShouldBeOfType<Runwind.Core.Logs.LogParseResult.Parsed>().Events;
        var spikes = Runwind.Core.Replay.SpikeRule.Find(events);

        Math.Round(Runwind.Core.Replay.SpikeRule.ThresholdOf(events).ShouldNotBeNull()).ShouldBe(454);
        Runwind.Core.Replay.SpikeRule.Detect(events).Length.ShouldBe(27);
        spikes.Length.ShouldBe(20);
        events.Deaths.Length.ShouldBe(2);
        events.Deaths.ShouldAllBe(death => !spikes.Any(spike => death.Time >= spike.Start && death.Time <= spike.End));
    }

    // Sated is sourced by its wearer on a real Log, and goes on the party a few milliseconds apart.
    [Fact]
    public void Run_A_s_real_Log_has_three_Lust_windows()
    {
        Assert.SkipUnless(FixtureRuns.HasLogs, Missing);
        var files = Directory.EnumerateFiles(FixtureRuns.LogFolder(FixtureRuns.A), "*.json.gz", SearchOption.AllDirectories)
            .Select(path => Path.GetFileName(path)[..^".json.gz".Length])
            .Select(name => new Runwind.Core.Logs.LogFile(name, FixtureRuns.ReadLogFile(FixtureRuns.A, name)))
            .ToList();
        var events = new WarcraftLogsLogParser().Parse(files).ShouldBeOfType<Runwind.Core.Logs.LogParseResult.Parsed>().Events;
        var reader = new Runwind.Core.GameData.Db2.Db2GameDataReader(Runwind.Core.GameData.Db2.Db2Expectations.None);
        var copy = reader.Read(FixtureGameData.Db2()).ShouldBeOfType<Runwind.Core.GameData.GameDataRead.Copy>();

        var windows = Runwind.Core.Replay.LustRule.Find(events, new Runwind.Core.GameData.GameDataCatalog([reader.Load(copy.Content)]));

        windows.Select(window => window.Start.Milliseconds).ShouldBe([38_566, 711_507, 1_352_122]);
    }

    // The counts of the Enemy row on Run A's real Log, and what promotion by the Log finds in it: damage ids that killed
    // or nearly killed someone stand for casts with other ids (#56).
    [Fact]
    public void Run_A_s_real_Log_has_769_enemy_casts_290_on_boss_Pulls_and_477_on_trash_and_promotes_the_casts_behind_split_damage_ids()
    {
        Assert.SkipUnless(FixtureRuns.HasLogs, Missing);
        var facts = RaiderIoRunParser.Parse(FixtureRuns.A.Origin, FixtureRuns.ReadSnapshot(FixtureRuns.A)).ShouldBeOfType<RunFactsResult.Parsed>().Facts;
        var files = Directory.EnumerateFiles(FixtureRuns.LogFolder(FixtureRuns.A), "*.json.gz", SearchOption.AllDirectories)
            .Select(path => Path.GetFileName(path)[..^".json.gz".Length])
            .Select(name => new Runwind.Core.Logs.LogFile(name, FixtureRuns.ReadLogFile(FixtureRuns.A, name)))
            .ToList();
        var events = new WarcraftLogsLogParser().Parse(files).ShouldBeOfType<Runwind.Core.Logs.LogParseResult.Parsed>().Events;
        // The fixture's roster names are not the Log's (#107), so the party is taken from the Log.
        var party = events.Deaths.Select(death => death.PlayerId).Concat(events.Hits.Select(hit => hit.PlayerId)).Distinct().Order()
            .Select(id => facts.Roster[0] with { Name = events.Players.Single(player => player.Id == id).Name })
            .ToImmutableArray();

        var model = Runwind.Core.Replay.RunModel.Build(facts with { Roster = party }, events, catalog: null, dangerRules: [new Runwind.Core.Replay.LogPromotionRule()]);

        model.EnemyCasts.Length.ShouldBe(769);
        model.EnemyCasts.Count(cast => cast.Pull?.Kind == Runwind.Core.Replay.PullKind.Boss).ShouldBe(290);
        model.EnemyCasts.Count(cast => cast.Pull?.Kind == Runwind.Core.Replay.PullKind.Trash).ShouldBe(477);
        // Razor Dive and Echoing Maul are cast as 1238440 and 1242860 and damage as 1238439 and 1242887.
        var dangerous = model.EnemyCasts.Where(cast => cast.IsDangerous).Select(cast => cast.AbilityId).ToHashSet();
        dangerous.ShouldContain(1238440);
        dangerous.ShouldContain(1242860);
    }
}
