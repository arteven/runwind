using Runwind.Core.Footage;
using Runwind.Core.Runs;
using Runwind.Testing;
using Shouldly;

namespace Runwind.Core.Tests;

// The committed sample Runs: what the parser reads from them, and that no real name is left in them.
public class FixtureRunsTests
{
    private static RunFacts Facts(FixtureRun run) =>
        RaiderIoRunParser.Parse(run.Origin, FixtureRuns.ReadSnapshot(run)).ShouldBeOfType<RunFactsResult.Parsed>().Facts;

    [Fact]
    public void Run_A_is_a_timed_Run_with_YouTube_Footage_and_a_character_that_logged_it()
    {
        var facts = Facts(FixtureRuns.A);

        facts.Origin.ShouldBe(FixtureRuns.A.Origin);
        facts.Dungeon.ShouldBe("Maisara Caverns");
        facts.Level.ShouldBe(25);
        facts.Region.ShouldBe("EU");
        facts.Outcome.ShouldBe(new Outcome.Timed(1));
        facts.Roster.Select(member => member.Name).ShouldBe(["Dps1", "Dps2", "Tank1", "Dps3", "Healer1"]);
        facts.Footage.Select(offer => (offer.Locator.Platform, offer.Pov)).ShouldBe([(FootagePlatform.YouTube, "Tank1"), (FootagePlatform.YouTube, "Healer1")]);
        facts.Loggers.ShouldBe(["Tank1"]);
        facts.CharactersToSearch().ShouldBe([new RunCharacter("Tank1", "eu", "hyjal")]);
    }

    [Fact]
    public void Run_B_is_a_depleted_Run_with_no_Footage()
    {
        var facts = Facts(FixtureRuns.B);

        facts.Outcome.ShouldBeOfType<Outcome.OverTime>();
        facts.Footage.ShouldBeEmpty();
        facts.ClearTime.ShouldBeGreaterThan(facts.Timer!.Value);
    }

    [Fact]
    public void No_fixture_holds_a_real_name()
    {
        var denyList = File.ReadAllLines(FixtureRuns.DenyListFile).Where(line => line.Length > 0).ToHashSet(StringComparer.Ordinal);
        denyList.ShouldNotBeEmpty("The deny-list is written by `mise run fixtures`.");

        var leaks = new List<string>();
        foreach (var file in Directory.EnumerateFiles(FixtureRuns.RunsFolder, "*", SearchOption.AllDirectories))
        {
            var content = file.EndsWith(".gz", StringComparison.Ordinal) ? Gunzip(file) : File.ReadAllBytes(file);
            var found = file.EndsWith(".txt.gz", StringComparison.Ordinal)
                ? LogPseudonymiser.FindDenied(content, denyList)
                : RunPseudonymiser.FindDenied(content, denyList);
            leaks.AddRange(found.Select(hash => $"{Path.GetRelativePath(FixtureRuns.RunsFolder, file)}: {hash}"));
        }

        leaks.ShouldBeEmpty();
    }

    private static byte[] Gunzip(string path)
    {
        using var input = new System.IO.Compression.GZipStream(File.OpenRead(path), System.IO.Compression.CompressionMode.Decompress);
        using var output = new MemoryStream();
        input.CopyTo(output);
        return output.ToArray();
    }

    [Fact]
    public void The_deny_list_check_does_catch_a_name_in_a_combat_log()
    {
        var denyList = new HashSet<string> { RunPseudonymiser.Hash("Someone"), RunPseudonymiser.Hash("Faraway") };

        LogPseudonymiser.FindDenied("""1/1/2026 00:00:00.0000  SPELL_CAST_SUCCESS,Player-1-0000ABCD,"Someone-Faraway",0x511"""u8, denyList)
            .ShouldBe([RunPseudonymiser.Hash("Faraway"), RunPseudonymiser.Hash("Someone")]);
        LogPseudonymiser.FindDenied("""1/1/2026 00:00:00.0000  SPELL_CAST_SUCCESS,Player-1-0000ABCD,"Healer1-Realm1",0x511"""u8, denyList).ShouldBeEmpty();
    }

    [Fact]
    public void The_deny_list_check_does_catch_a_name()
    {
        var denyList = new HashSet<string> { RunPseudonymiser.Hash("Someone") };

        RunPseudonymiser.FindDenied("""{"path":"/characters/eu/realm/Someone","name":"someone else"}"""u8, denyList).ShouldBe([RunPseudonymiser.Hash("Someone")]);
        RunPseudonymiser.FindDenied("""{"name":"SOMEONE"}"""u8, denyList).ShouldNotBeEmpty();
        RunPseudonymiser.FindDenied("""{"name":"Healer1"}"""u8, denyList).ShouldBeEmpty();
    }
}
