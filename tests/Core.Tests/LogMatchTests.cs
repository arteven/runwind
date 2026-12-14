using Runwind.Core.WarcraftLogs;
using Shouldly;

namespace Runwind.Core.Tests;

// The match rule is pure and fiddly enough to pin down on its own, below the ViewModel tests.
public class LogMatchTests
{
    private static readonly LogRunKey Run = new("Den of Nalorakk", 24, TimeSpan.FromMilliseconds(1707217));

    private static ReportFight Fight(
        int id,
        int? difficulty = 10,
        int? level = 24,
        long? time = 1707217,
        string? zone = "Den of Nalorakk",
        long start = 0) => new(id, difficulty, level, time, zone, start, start + 1800000);

    [Fact]
    public void The_linked_fight_is_used_when_it_matches()
    {
        var result = LogMatch.Find(Run, [Fight(1), Fight(2)], named: 2);

        result.ShouldBeOfType<LogMatchResult.Matched>().Fight.Id.ShouldBe(2);
    }

    [Fact]
    public void Another_fight_is_used_when_the_linked_one_does_not_match()
    {
        var result = LogMatch.Find(Run, [Fight(1, level: 20, time: 900000), Fight(2)], named: 1);

        result.ShouldBeOfType<LogMatchResult.Matched>().Fight.Id.ShouldBe(2);
    }

    [Fact]
    public void A_link_without_a_fight_searches_the_whole_report()
    {
        var result = LogMatch.Find(Run, [Fight(1, level: 20, time: 900000), Fight(2, difficulty: null, level: null, time: null), Fight(3)], named: null);

        result.ShouldBeOfType<LogMatchResult.Matched>().Fight.Id.ShouldBe(3);
    }

    [Fact]
    public void A_linked_fight_the_report_does_not_have_falls_back_to_the_search()
    {
        var result = LogMatch.Find(Run, [Fight(4)], named: 99);

        result.ShouldBeOfType<LogMatchResult.Matched>().Fight.Id.ShouldBe(4);
    }

    [Fact]
    public void Absolute_time_is_never_compared()
    {
        // Two uploaders of one key agree on the clear time and nothing else.
        var result = LogMatch.Find(Run, [Fight(1, start: 5_000_000)], named: null);

        result.ShouldBeOfType<LogMatchResult.Matched>();
    }

    [Theory]
    [InlineData(1707216)]
    [InlineData(1707218)]
    public void The_clear_time_has_to_be_equal_to_the_millisecond(long time)
    {
        var result = LogMatch.Find(Run, [Fight(1, time: time)], named: 1);

        result.ShouldBeOfType<LogMatchResult.Mismatched>().Differences.ShouldBe([new LogDifference.ClearTime(TimeSpan.FromMilliseconds(time), Run.ClearTime)]);
    }

    [Fact]
    public void A_Log_with_no_dungeon_or_clear_time_says_what_it_lacks()
    {
        LogMatch.Differences(Run, Fight(1, time: null, zone: null)).ShouldBe(
        [
            new LogDifference.Dungeon(null, "Den of Nalorakk"),
            new LogDifference.ClearTime(null, Run.ClearTime),
        ]);
    }

    [Fact]
    public void A_different_key_level_is_named()
    {
        LogMatch.Find(Run, [Fight(1, level: 25)], named: 1).ShouldBeOfType<LogMatchResult.Mismatched>().Differences.ShouldBe([new LogDifference.KeyLevel(25, 24)]);
    }

    [Fact]
    public void A_different_dungeon_is_named()
    {
        LogMatch.Find(Run, [Fight(1, zone: "Blinding Vale")], named: 1).ShouldBeOfType<LogMatchResult.Mismatched>().Differences.ShouldBe([new LogDifference.Dungeon("Blinding Vale", "Den of Nalorakk")]);
    }

    [Fact]
    public void Several_differences_are_all_named()
    {
        LogMatch.Find(Run, [Fight(1, level: 20, time: 1, zone: "Blinding Vale")], named: 1)
            .ShouldBeOfType<LogMatchResult.Mismatched>().Differences.ShouldBe([
                new LogDifference.Dungeon("Blinding Vale", "Den of Nalorakk"),
                new LogDifference.KeyLevel(20, 24),
                new LogDifference.ClearTime(TimeSpan.FromMilliseconds(1), Run.ClearTime),
            ]);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void A_fight_that_is_not_Mythic_plus_does_not_match(int difficulty)
    {
        LogMatch.Find(Run, [Fight(1, difficulty: difficulty)], named: 1).ShouldBeOfType<LogMatchResult.Mismatched>().Differences.ShouldBe([new LogDifference.NotMythicPlus()]);
    }

    [Fact]
    public void A_report_with_no_Mythic_plus_fight_says_so()
    {
        LogMatch.Find(Run, [Fight(1, difficulty: 5, level: null, time: null)], named: null)
            .ShouldBeOfType<LogMatchResult.Mismatched>().Differences.ShouldBe([new LogDifference.NotMythicPlus()]);
    }

    [Fact]
    public void An_empty_report_does_not_match()
    {
        LogMatch.Find(Run, [], named: null).ShouldBeOfType<LogMatchResult.Mismatched>().Differences.ShouldBe([new LogDifference.NotMythicPlus()]);
    }

    [Fact]
    public void Without_a_named_fight_the_closest_Mythic_plus_fight_is_described()
    {
        var result = LogMatch.Find(Run, [Fight(1, level: 20, time: 1), Fight(2, time: 5)], named: null);

        result.ShouldBeOfType<LogMatchResult.Mismatched>().Differences.ShouldBe([new LogDifference.ClearTime(TimeSpan.FromMilliseconds(5), Run.ClearTime)]);
    }

    [Theory]
    [InlineData("The Rookery")]
    [InlineData("the rookery")]
    [InlineData("Rookery")]
    [InlineData("The  Rookery!")]
    public void The_dungeon_name_is_compared_up_to_case_punctuation_and_a_leading_The(string zone)
    {
        var run = Run with { Dungeon = "The Rookery" };

        LogMatch.Differences(run, Fight(1, zone: zone)).ShouldBeEmpty();
    }

    [Fact]
    public void Accents_do_not_make_a_different_dungeon()
    {
        LogMatch.Differences(Run with { Dungeon = "Ara-Kara, City of Echoes" }, Fight(1, zone: "Ara-Kara, City of Echoes")).ShouldBeEmpty();
        LogMatch.Differences(Run with { Dungeon = "Eco-Dome Al'dani" }, Fight(1, zone: "Eco-Dome Al’dani")).ShouldBeEmpty();
        LogMatch.Differences(Run with { Dungeon = "Pierre" }, Fight(1, zone: "Piérre")).ShouldBeEmpty();
    }
}
