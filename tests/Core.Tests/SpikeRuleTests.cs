using System.Collections.Immutable;
using Runwind.Core.Replay;
using Runwind.Core.Time;
using Shouldly;

namespace Runwind.Core.Tests;

// The Spike rule: party damage over a sliding 5 s window that reaches the 95th percentile of the Run's own windows, near ones merged.
public class SpikeRuleTests
{
    private const long MaxHealth = 1_000_000;

    private static readonly ImmutableArray<LogPlayer> Party = [.. Enumerable.Range(1, 5).Select(id => new LogPlayer(id, $"Player{id}") { MaxHitPoints = MaxHealth })];

    private static LogTime Seconds(double seconds) => LogTime.FromSeconds(seconds);

    // Every player takes `percent` of their health each second for `lastingSeconds` from `fromSeconds`: 5 players, so 5 × percent a second.
    private static IEnumerable<PlayerDamage> PartyDamage(double fromSeconds, int lastingSeconds, int percent, string ability = "Crushing Smash") =>
        from second in Enumerable.Range(0, lastingSeconds)
        from player in Party
        select new PlayerDamage(Seconds(fromSeconds + second + 0.5), player.Id, ability, MaxHealth * percent / 100);

    private static CombatEvents Events(params IEnumerable<PlayerDamage>[] damage) =>
        new(new LogTime(1_700_000), []) { Players = Party, Damage = [.. damage.SelectMany(group => group)] };

    // Each of these is one second of `percent` of health to every player, so five windows of 5 × percent each, ending that second and the four after.
    private static IEnumerable<PlayerDamage> DamageSeconds(IEnumerable<(double At, int Percent)> seconds) => seconds.SelectMany(second => PartyDamage(second.At, 1, second.Percent));

    [Fact]
    public void A_stretch_of_party_damage_is_one_Spike_from_its_first_second_to_the_end_of_its_last()
    {
        var spikes = SpikeRule.Find(Events(PartyDamage(100, 5, 20)));

        var spike = spikes.ShouldHaveSingleItem();
        spike.Start.ShouldBe(Seconds(100));
        spike.End.ShouldBe(Seconds(105));
    }

    [Fact]
    public void The_threshold_is_the_95th_percentile_of_the_windows_that_have_damage_in_them()
    {
        // 5 s of 100% a second: windows of 100, 200, 300, 400, 500, 400, 300, 200 and 100. The 95th is the highest.
        SpikeRule.ThresholdOf(Events(PartyDamage(100, 5, 20))).ShouldBe(500);
    }

    [Fact]
    public void A_Log_with_no_damage_has_no_threshold()
    {
        SpikeRule.ThresholdOf(new CombatEvents(new LogTime(600_000), [])).ShouldBeNull();
    }

    [Fact]
    public void Only_the_hardest_one_window_in_twenty_is_a_Spike()
    {
        // Nineteen seconds of growing damage, 20 s apart: 95 windows, of which the top five are the hardest second's.
        var events = Events(DamageSeconds(Enumerable.Range(0, 19).Select(index => (100.0 + (20 * index), index + 1))));

        var spike = SpikeRule.Find(events).ShouldHaveSingleItem();

        spike.Start.ShouldBe(Seconds(100 + (20 * 18)));
        spike.End.ShouldBe(Seconds(100 + (20 * 18) + 1));
    }

    [Theory]
    [InlineData(1, 3)] // a calm Run: 5 a second, then 15
    [InlineData(10, 30)] // a brutal Run
    public void A_Run_gets_Spikes_at_its_hardest_moments_however_calm_or_brutal_it_is(int usual, int hardest)
    {
        // Nineteen seconds of damage, 100 s apart: the silence between them does not count in the percentile, or the usual ones would be Spikes too.
        var events = Events(DamageSeconds(Enumerable.Range(0, 19).Select(index => (100.0 + (100 * index), index == 7 ? hardest : usual))));

        SpikeRule.Find(events).ShouldHaveSingleItem().Start.ShouldBe(Seconds(100 + (100 * 7)));
    }

    [Fact]
    public void Windows_as_hard_as_the_threshold_are_Spikes_and_softer_ones_are_not()
    {
        var events = Events(DamageSeconds([(100, 20), (200, 20), (300, 10)]));

        SpikeRule.Find(events).Select(spike => spike.Start).ShouldBe([Seconds(100), Seconds(200)]);
    }

    [Fact]
    public void Damage_spread_over_more_than_the_window_is_a_Spike_where_it_is_thickest()
    {
        // 10 s of 50% a second: every window that holds 5 of those seconds is as hard as any, so the Spike is all of it.
        var spike = SpikeRule.Find(Events(PartyDamage(100, 10, 10))).ShouldHaveSingleItem();

        spike.Start.ShouldBe(Seconds(100));
        spike.End.ShouldBe(Seconds(110));
    }

    [Fact]
    public void A_Spike_is_as_long_as_the_damage_that_made_it_and_longer_damage_makes_a_longer_one()
    {
        var spike = SpikeRule.Find(Events(PartyDamage(100, 8, 20))).ShouldHaveSingleItem();

        spike.Start.ShouldBe(Seconds(100));
        spike.End.ShouldBe(Seconds(108));
    }

    [Theory]
    [InlineData(105, true)] // touching
    [InlineData(108, true)] // 3 s after the first ends
    [InlineData(108.5, false)]
    [InlineData(120, false)]
    public void Spikes_that_touch_or_come_within_3_seconds_of_each_other_are_one(double secondStart, bool merged)
    {
        var spikes = SpikeRule.Find(Events(PartyDamage(100, 5, 20), PartyDamage(secondStart, 5, 20)));

        spikes.Length.ShouldBe(merged ? 1 : 2);
        if (merged)
        {
            spikes[0].Start.ShouldBe(Seconds(100));
            spikes[0].End.ShouldBe(Seconds(secondStart + 5));
        }
    }

    [Fact]
    public void Overlapping_Spikes_are_one()
    {
        var spike = SpikeRule.Find(Events(PartyDamage(100, 5, 20), PartyDamage(103, 5, 20))).ShouldHaveSingleItem();

        spike.Start.ShouldBe(Seconds(100));
        spike.End.ShouldBe(Seconds(108));
    }

    [Fact]
    public void Twenty_seven_detected_Spikes_merge_into_twenty()
    {
        // Twenty places in the Run where the party is hit hard, seven of them twice, 2 s apart.
        var places = Enumerable.Range(0, 20).Select(index => 60.0 + (80 * index)).ToList();
        var twice = new[] { 1, 3, 5, 7, 9, 11, 13 };
        var events = Events(
            places.SelectMany(at => PartyDamage(at, 5, 20)),
            twice.SelectMany(index => PartyDamage(places[index] + 7, 5, 20)));

        SpikeRule.Detect(events).Length.ShouldBe(27);
        SpikeRule.Find(events).Length.ShouldBe(20);
    }

    [Fact]
    public void Detected_Spikes_come_in_time_order_and_merging_keeps_it()
    {
        var events = Events(PartyDamage(300, 5, 20), PartyDamage(100, 5, 20), PartyDamage(200, 5, 20));

        SpikeRule.Find(events).Select(spike => spike.Start).ShouldBe([Seconds(100), Seconds(200), Seconds(300)]);
    }

    [Fact]
    public void Each_player_counts_as_a_part_of_their_own_health()
    {
        // The tank has four times the health. Their 5 s of 3 000 000 a second is more damage than the other player's 5 s of
        // 1 000 000, but a smaller part of the tank's health (75% against 100% a second), so the other is the Spike.
        ImmutableArray<LogPlayer> party = [Party[0] with { MaxHitPoints = 4 * MaxHealth }, Party[1]];
        var tankHits = Enumerable.Range(0, 5).Select(second => new PlayerDamage(Seconds(100.5 + second), 1, "Crushing Smash", 3 * MaxHealth));
        var otherHits = Enumerable.Range(0, 5).Select(second => new PlayerDamage(Seconds(200.5 + second), 2, "Primal Roar", MaxHealth));
        var events = new CombatEvents(new LogTime(1_700_000), []) { Players = party, Damage = [.. tankHits, .. otherHits] };

        SpikeRule.Find(events).ShouldHaveSingleItem().Start.ShouldBe(Seconds(200));
    }

    [Fact]
    public void Damage_to_someone_whose_health_is_not_known_is_left_out()
    {
        var events = Events(PartyDamage(100, 5, 20)) with { Players = [.. Party.Select(player => player with { MaxHitPoints = 0 })] };

        SpikeRule.Find(events).ShouldBeEmpty();
    }

    [Fact]
    public void A_Log_with_no_damage_has_no_Spikes()
    {
        SpikeRule.Find(new CombatEvents(new LogTime(600_000), [])).ShouldBeEmpty();
    }

    [Fact]
    public void A_Spike_names_the_three_abilities_that_did_most_of_it_most_first()
    {
        var events = Events(
            PartyDamage(100, 5, 8, "Primal Roar"),
            PartyDamage(100, 5, 6, "Crushing Smash"),
            PartyDamage(100, 5, 4, "Savage Rend"),
            PartyDamage(100, 5, 2, "Little Nip"));

        SpikeRule.Find(events).ShouldHaveSingleItem().TopAbilities.ShouldBe(["Primal Roar", "Crushing Smash", "Savage Rend"]);
    }

    [Fact]
    public void A_merged_Spike_names_the_abilities_of_all_it_was_made_of()
    {
        var events = Events(PartyDamage(100, 5, 20, "Primal Roar"), PartyDamage(107, 5, 20, "Crushing Smash"));

        SpikeRule.Find(events).ShouldHaveSingleItem().TopAbilities.ShouldBe(["Crushing Smash", "Primal Roar"], ignoreOrder: true);
    }

    [Fact]
    public void Auto_attacks_are_left_out_of_the_names_unless_there_is_nothing_else()
    {
        var swings = PartyDamage(100, 5, 15, "Melee").Select(hit => hit with { IsAutoAttack = true });
        var withSwings = SpikeRule.Find(Events(swings, PartyDamage(100, 5, 5, "Crushing Smash")));
        var onlySwings = SpikeRule.Find(Events(PartyDamage(100, 5, 20, "Melee").Select(hit => hit with { IsAutoAttack = true })));

        withSwings.ShouldHaveSingleItem().TopAbilities.ShouldBe(["Crushing Smash"]);
        onlySwings.ShouldHaveSingleItem().TopAbilities.ShouldBe(["Melee"]);
    }

    [Fact]
    public void Damage_with_no_ability_name_is_not_named()
    {
        SpikeRule.Find(Events(PartyDamage(100, 5, 20, ""))).ShouldHaveSingleItem().TopAbilities.ShouldBeEmpty();
    }
}
