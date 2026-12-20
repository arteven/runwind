using System.Text;
using Runwind.Core.Footage;
using Runwind.Core.Runs;
using Runwind.Core.Time;
using Runwind.Testing;
using Shouldly;

namespace Runwind.Core.Tests;

public class RaiderIoRunParserTests
{
    private static RunFacts Facts(RaiderIoRunJson json)
    {
        var result = RaiderIoRunParser.Parse(json.Origin, json.ToBytes());
        return result.ShouldBeOfType<RunFactsResult.Parsed>().Facts;
    }

    [Fact]
    public void A_response_gives_the_Run_facts()
    {
        var facts = Facts(new RaiderIoRunJson
        {
            Season = "season-tww-2",
            Id = 77,
            Dungeon = "Darkflame Cleft",
            Level = 12,
            Region = "EU",
            CompletedAt = new DateTimeOffset(2025, 1, 18, 20, 29, 29, TimeSpan.Zero),
            ClearTime = TimeSpan.FromMilliseconds(1_605_877),
            Timer = TimeSpan.FromMilliseconds(1_800_999),
            Chests = 2,
            Loggers = ["Healer1", "Tank1", "Healer1"],
        });

        facts.Origin.ShouldBe(new RunOrigin.RaiderIo("season-tww-2", 77));
        facts.Dungeon.ShouldBe("Darkflame Cleft");
        facts.Level.ShouldBe(12);
        facts.Region.ShouldBe("EU");
        facts.CompletedAt.ShouldBe(new DateTimeOffset(2025, 1, 18, 20, 29, 29, TimeSpan.Zero));
        facts.ClearTime.ShouldBe(TimeSpan.FromMilliseconds(1_605_877));
        facts.Timer.ShouldBe(TimeSpan.FromMilliseconds(1_800_999));
        facts.Result.ShouldBe(new RunResult.Timed(2));
        facts.Loggers.ShouldBe(["Healer1", "Tank1"]);
    }

    [Fact]
    public void The_roster_has_role_spec_and_class()
    {
        var facts = Facts(new RaiderIoRunJson());

        facts.Roster.Select(member => (member.Name, member.Role)).ShouldBe(
            [("Tank1", PartyRole.Tank), ("Healer1", PartyRole.Healer), ("Dps1", PartyRole.Dps), ("Dps2", PartyRole.Dps), ("Dps3", PartyRole.Dps)]);
        var healer = facts.Roster.Single(member => member.Role == PartyRole.Healer);
        healer.Spec.ShouldBe("Restoration");
        healer.ClassName.ShouldBe("Shaman");
        healer.ClassSlug.ShouldBe("shaman");
        facts.Roster.Single(member => member.Name == "Dps1").ClassSlug.ShouldBe("demon-hunter");
    }

    [Fact]
    public void A_Run_with_no_chests_is_depleted()
    {
        Facts(new RaiderIoRunJson { Chests = 0 }).Result.ShouldBeOfType<RunResult.Depleted>();
    }

    [Fact]
    public void Footage_has_platform_video_id_Twitch_start_and_point_of_view()
    {
        var facts = Facts(new RaiderIoRunJson
        {
            Videos =
            [
                new("twitch", "2100000001", "Healer1", StartSeconds: 183.5),
                new("youtube", "abcDEF12345", "Tank1"),
                new("vimeo", "nope", "Dps1"),
            ],
        });

        facts.Footage.ShouldBe(
        [
            new FootageOffer(new FootageLocator.Twitch("2100000001"), new FootageTime(183_500), "Healer1"),
            new FootageOffer(new FootageLocator.YouTube("abcDEF12345"), null, "Tank1"),
        ]);
    }

    [Fact]
    public void A_Run_without_Footage_or_loggers_has_none()
    {
        var facts = Facts(new RaiderIoRunJson());

        facts.Footage.ShouldBeEmpty();
        facts.Loggers.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("""{"dungeon":{"name":"X"},"mythic_level":1,"clear_time_ms":1,"keystone_time_ms":1,"num_chests":1,"completed_at":"2026-01-01T00:00:00Z","roster":[]}""")]
    [InlineData("""{"dungeon":{"name":"X"},"mythic_level":1,"clear_time_ms":1,"keystone_time_ms":1,"num_chests":1,"completed_at":"yesterday","roster":[{"role":"tank","character":{"name":"A"}}]}""")]
    public void A_response_that_is_not_a_Run_is_unreadable(string body)
    {
        RaiderIoRunParser.Parse(new RunOrigin.RaiderIo("season-x", 1), Encoding.UTF8.GetBytes(body)).ShouldBeOfType<RunFactsResult.Unreadable>();
    }
}
