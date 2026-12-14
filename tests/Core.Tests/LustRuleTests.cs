using System.Collections.Immutable;
using Runwind.Core.GameData;
using Runwind.Core.GameData.Db2;
using Runwind.Core.Replay;
using Runwind.Core.Time;
using Runwind.Testing;
using Shouldly;

namespace Runwind.Core.Tests;

// The Lust rule: the debuffs game data says a Lust leaves, the first of them the cast, 40 s from it. The game data is
// the real excerpt.
public class LustRuleTests
{
    private const int Sated = 57724;
    private const int Exhaustion = 57723;
    private const int Bloodlust = 2825;

    private static readonly GameDataCatalog Catalog = ReadCatalog();

    private static LogTime Seconds(double seconds) => LogTime.FromSeconds(seconds);

    private static ImmutableArray<LustWindow> Find(params (double At, int Player, int Spell)[] applications) => LustRule.Find(
        new CombatEvents(Seconds(1700), [])
        {
            DebuffApplications = [.. applications.Select(applied => new DebuffApplication(Seconds(applied.At), applied.Player, applied.Spell))],
        },
        Catalog);

    [Fact]
    public void The_party_s_debuffs_of_one_Lust_are_one_window_from_the_first_of_them()
    {
        var window = Find((38.566, 1, Sated), (38.567, 2, Sated), (38.578, 3, Exhaustion)).ShouldHaveSingleItem();

        window.ShouldBe(new LustWindow(Seconds(38.566), Seconds(78.566)));
    }

    [Fact]
    public void A_debuff_that_goes_on_after_the_window_is_another_Lust()
    {
        Find((38, 1, Sated), (77.9, 2, Sated), (78, 3, Sated), (711, 1, Sated))
            .Select(window => window.Start).ShouldBe([Seconds(38), Seconds(78), Seconds(711)]);
    }

    [Fact]
    public void A_debuff_that_locks_out_no_Lust_is_no_window()
    {
        Find((38, 1, Bloodlust), (50, 2, 999_999)).ShouldBeEmpty();
    }

    [Fact]
    public void Without_game_data_there_are_none()
    {
        var events = new CombatEvents(Seconds(1700), []) { DebuffApplications = [new DebuffApplication(Seconds(38), 1, Sated)] };

        LustRule.Find(events, catalog: null).ShouldBeEmpty();
    }

    private static GameDataCatalog ReadCatalog()
    {
        var reader = new Db2GameDataReader(Db2Expectations.None);
        var copy = reader.Read(FixtureGameData.Db2()).ShouldBeOfType<GameDataRead.Copy>();
        return new GameDataCatalog([reader.Load(copy.Content)]);
    }
}
