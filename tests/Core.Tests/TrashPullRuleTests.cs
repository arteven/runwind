using Runwind.Core.CombatLog;
using Runwind.Core.Replay;
using Runwind.Core.Time;
using Shouldly;

namespace Runwind.Core.Tests;

// The trash Pull rule, "new unit or half dead", over scripted units. Times are seconds from the start of the key.
public class TrashPullRuleTests
{
    private static LogTime S(int seconds) => new(seconds * 1000L);

    private static TrashUnit Unit(int id, int touched, int? lastTouched = null, int? died = null, long damage = 0, bool summoned = false, string? name = null, string? summoner = null) =>
        new(id, 1000 + id, name ?? $"Unit {id}", S(touched), S(lastTouched ?? died ?? touched))
        {
            Died = died is { } at ? S(at) : null,
            PartyDamage = damage,
            SummonedBy = summoner ?? (summoned ? "Shaman" : null),
        };

    private static CombatPull[] Pulls(IEnumerable<TrashUnit> units, params int[] bossStarts) =>
        [.. TrashPullRule.Find(units, bossStarts.Select(S))];

    private static (int Start, int End)[] Spans(IEnumerable<CombatPull> pulls) =>
        [.. pulls.Select(pull => ((int)(pull.Start.Milliseconds / 1000), (int)(pull.End.Milliseconds / 1000)))];

    [Fact]
    public void No_units_give_no_Pulls() =>
        Pulls([]).ShouldBeEmpty();

    [Fact]
    public void A_unit_first_touched_within_15_seconds_of_the_last_new_unit_joins_the_Pull()
    {
        // Each new unit is measured from the one before it, not from the Pull's start: 0, 15, 30 are one Pull.
        var pulls = Pulls([Unit(1, 0, died: 60), Unit(2, 15, died: 60), Unit(3, 30, died: 60)]);

        Spans(pulls).ShouldBe([(0, 60)]);
        pulls.ShouldAllBe(pull => !pull.IsBoss);
    }

    [Fact]
    public void A_unit_first_touched_more_than_15_seconds_after_the_last_new_unit_starts_a_new_Pull()
    {
        var pulls = Pulls([Unit(1, 0, died: 20), Unit(2, 15, died: 20), Unit(3, 31, died: 50)]);

        Spans(pulls).ShouldBe([(0, 20), (31, 50)]);
    }

    [Fact]
    public void A_new_unit_starts_a_new_Pull_once_half_of_the_Pulls_units_have_died()
    {
        // One of three dead is not half; two of three is.
        Spans(Pulls([Unit(1, 0, died: 8), Unit(2, 2, died: 30), Unit(3, 4, died: 30), Unit(4, 10, died: 40)])).ShouldBe([(0, 40)]);
        Spans(Pulls([Unit(1, 0, died: 8), Unit(2, 2, died: 9), Unit(3, 4, died: 30), Unit(4, 10, died: 40)])).ShouldBe([(0, 10), (10, 40)]);
    }

    [Fact]
    public void A_unit_that_dies_after_the_new_unit_is_touched_does_not_count()
    {
        Spans(Pulls([Unit(1, 0, died: 12), Unit(2, 10, died: 30)])).ShouldBe([(0, 30)]);
    }

    [Fact]
    public void A_Pull_ends_at_its_last_units_death_or_last_contact()
    {
        Spans(Pulls([Unit(1, 0, died: 10), Unit(2, 3, lastTouched: 25)])).ShouldBe([(0, 25)]);
        Spans(Pulls([Unit(1, 0, died: 40), Unit(2, 3, lastTouched: 25)])).ShouldBe([(0, 40)]);
    }

    [Fact]
    public void A_Pull_still_running_when_the_next_begins_ends_there()
    {
        Spans(Pulls([Unit(1, 0, lastTouched: 100), Unit(2, 20, died: 50)])).ShouldBe([(0, 20), (20, 50)]);
    }

    [Fact]
    public void A_Pull_shorter_than_5_seconds_joins_the_one_before_and_ends_where_it_does()
    {
        var pulls = Pulls([Unit(1, 0, died: 10), Unit(2, 30, died: 33), Unit(3, 60, died: 80)]);

        Spans(pulls).ShouldBe([(0, 33), (60, 80)]);
        pulls[0].Actors.Select(actor => actor.Id).ShouldBe([1, 2]);
    }

    [Fact]
    public void A_short_Pull_after_a_boss_start_does_not_join_the_one_before_the_boss()
    {
        var pulls = Pulls([Unit(1, 0, died: 30), Unit(2, 60, died: 62)], bossStarts: 55);

        Spans(pulls).ShouldBe([(0, 30), (60, 62)]);
        pulls[0].Actors.Select(actor => actor.Id).ShouldBe([1]);
    }

    [Fact]
    public void A_Pull_of_exactly_5_seconds_stays()
    {
        Spans(Pulls([Unit(1, 0, died: 10), Unit(2, 30, died: 35)])).ShouldBe([(0, 10), (30, 35)]);
    }

    [Fact]
    public void The_first_Pull_has_no_Pull_before_it_to_join_even_when_it_is_short()
    {
        Spans(Pulls([Unit(1, 10, died: 13), Unit(2, 40, died: 60)])).ShouldBe([(10, 13), (40, 60)]);
    }

    [Fact]
    public void A_unit_touched_once_with_no_death_has_no_length_and_makes_no_Pull_of_its_own()
    {
        Spans(Pulls([Unit(1, 10)])).ShouldBeEmpty();
    }

    [Fact]
    public void Trash_still_running_when_a_boss_starts_ends_there_and_a_new_unit_after_it_is_a_new_Pull()
    {
        var pulls = Pulls([Unit(1, 0, lastTouched: 100), Unit(2, 105, died: 120)], bossStarts: 60);

        Spans(pulls).ShouldBe([(0, 60), (105, 120)]);
    }

    [Fact]
    public void A_boss_start_splits_the_Pulls_even_within_15_seconds()
    {
        var pulls = Pulls([Unit(1, 0, died: 30), Unit(2, 50, died: 80), Unit(3, 60, died: 80)], bossStarts: 55);

        Spans(pulls).ShouldBe([(0, 30), (50, 55), (60, 80)]);
    }

    [Fact]
    public void A_Pull_is_named_after_the_unit_that_took_the_most_party_damage()
    {
        var pulls = Pulls([Unit(1, 0, died: 30, damage: 100, name: "Raptor"), Unit(2, 1, died: 30, damage: 900, name: "Warden"), Unit(3, 2, died: 30, damage: 400, name: "Adept")]);

        pulls.ShouldHaveSingleItem().Name.ShouldBe("Warden");
    }

    [Fact]
    public void A_Pull_is_not_named_after_a_summoned_unit_while_another_unit_took_damage()
    {
        var pulls = Pulls([Unit(1, 0, died: 30, damage: 100, name: "Raptor"), Unit(2, 1, died: 30, damage: 900, summoned: true, name: "Magma Totem")]);

        pulls.ShouldHaveSingleItem().Name.ShouldBe("Raptor");
    }

    [Fact]
    public void A_Pull_is_named_after_the_summoner_of_the_summoned_unit_that_took_the_most_damage_when_only_summoned_units_took_damage()
    {
        var pulls = Pulls([Unit(1, 0, died: 30, name: "Raptor"), Unit(2, 1, died: 30, damage: 900, name: "Magma Totem", summoner: "Enthralled Shaman"), Unit(3, 2, died: 30, damage: 50, name: "Spark", summoner: "Warden")]);

        pulls.ShouldHaveSingleItem().Name.ShouldBe("Enthralled Shaman");
    }

    [Fact]
    public void A_Pull_nobody_damaged_is_named_after_its_first_unit_that_was_not_summoned()
    {
        var pulls = Pulls([Unit(1, 0, died: 30, summoned: true, name: "Magma Totem"), Unit(2, 1, died: 30, name: "Raptor"), Unit(3, 2, died: 30, name: "Warden")]);

        pulls.ShouldHaveSingleItem().Name.ShouldBe("Raptor");
    }

    [Fact]
    public void A_Pulls_actors_are_its_kinds_of_creature_once_each()
    {
        var copies = new TrashUnit(7, 1007, "Raptor", S(0), S(30));
        var pulls = Pulls([copies, copies with { FirstTouched = S(1) }, Unit(3, 2, died: 30)]);

        pulls.ShouldHaveSingleItem().Actors.ShouldBe([new EnemyActor(3, 1003), new EnemyActor(7, 1007)]);
    }
}
