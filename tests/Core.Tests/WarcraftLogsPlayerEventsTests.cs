using Runwind.Core.Logs;
using Runwind.Core.Replay;
using Runwind.Core.Time;
using Runwind.Core.WarcraftLogs;
using Runwind.Testing;
using Shouldly;
using Buffing = Runwind.Testing.WarcraftLogsReportJson.Buffing;
using Casting = Runwind.Testing.WarcraftLogsReportJson.PlayerCasting;
using Debuffing = Runwind.Testing.WarcraftLogsReportJson.Debuffing;
using Dispelling = Runwind.Testing.WarcraftLogsReportJson.Dispelling;
using EnemyCasting = Runwind.Testing.WarcraftLogsReportJson.EnemyCasting;

namespace Runwind.Core.Tests;

// How the player cast, interrupt, dispel and debuff streams become what players did and had on them.
public class WarcraftLogsPlayerEventsTests
{
    private const int Tank = 1;
    private const int Healer = 2;
    private const int Totem = 30;
    private const int Add = 41;
    private const int Wave = 100;
    private const int Shock = 101;
    private const int Cleanse = 102;
    private const int Poison = 200;
    private const int Mend = 300;

    private static CombatEvents Parse(WarcraftLogsReportJson report)
    {
        var whole = report with
        {
            Players = [(Tank, "Tank1"), (Healer, "Healer1")],
            Adds = [(Add, "Earthwhisper Tender")],
            Pets = [(Totem, "Poison Cleansing Totem")],
            PetOwners = new Dictionary<int, int> { [Totem] = Healer },
            Abilities = [(Wave, "Healing Wave"), (Shock, "Wind Shear"), (Cleanse, "Poison Cleansing"), (Poison, "Toxic Spores"), (Mend, "Healing Breeze")],
            Fights = [new(1)],
        };
        var fight = whole.Fights[0];
        LogFile File(string prefix, IEnumerable<System.Text.Json.Nodes.JsonNode> events) =>
            new($"{prefix}1", WarcraftLogsReportJson.Bytes(WarcraftLogsReportJson.EventsAnswer(null, events)));
        LogFile[] files =
        [
            new(WarcraftLogsLogParser.FightFileName, WarcraftLogsReportJson.Bytes(whole.FightHeaderAnswer(fight.Id))),
            new(WarcraftLogsLogParser.AbilitiesFileName, WarcraftLogsReportJson.Bytes(whole.AbilitiesAnswer())),
            File(WarcraftLogsLogParser.PlayerCastsFilePrefix, whole.PlayerCastEvents(fight)),
            File(WarcraftLogsLogParser.InterruptsFilePrefix, whole.InterruptEvents(fight)),
            File(WarcraftLogsLogParser.DispelsFilePrefix, whole.DispelEvents(fight)),
            File(WarcraftLogsLogParser.DebuffsFilePrefix, whole.DebuffEvents(fight)),
            File(WarcraftLogsLogParser.BuffsFilePrefix, whole.BuffEvents(fight)),
        ];

        return new WarcraftLogsLogParser().Parse(files).ShouldBeOfType<LogParseResult.Parsed>().Events;
    }

    [Fact]
    public void A_cast_with_a_cast_time_is_one_press_from_when_it_began()
    {
        var events = Parse(new() { PlayerCasts = [new Casting(10_000, Healer, Wave) { CastMs = 1800, TargetId = Tank }] });

        var cast = events.PlayerCasts.ShouldHaveSingleItem();
        (cast.Time, cast.PlayerId, cast.Ability, cast.Target, cast.CastTime)
            .ShouldBe((new LogTime(10_000), Healer, "Healing Wave", "Tank1", TimeSpan.FromMilliseconds(1800)));
    }

    [Fact]
    public void A_cast_never_finished_a_second_record_of_a_press_and_a_totem_s_cast_are_no_presses()
    {
        var events = Parse(new()
        {
            PlayerCasts =
            [
                new Casting(10_000, Healer, Wave) { CastMs = 1800, Unfinished = true },
                new Casting(20_000, Healer, Shock) { Fake = true },
                new Casting(30_000, Totem, Cleanse),
            ],
        });

        events.PlayerCasts.ShouldBeEmpty();
    }

    [Fact]
    public void Resources_say_how_full_the_mana_was_or_that_another_resource_was_used()
    {
        var events = Parse(new()
        {
            PlayerCasts = [new Casting(10_000, Healer, Wave) { Mana = 62 }, new Casting(11_000, Tank, Shock) { Resource = 1 }],
        });

        events.Resources.Select(reading => (reading.PlayerId, reading.Mana)).ShouldBe([(Healer, 0.62), (Tank, null)]);
    }

    [Fact]
    public void An_interrupt_says_who_stopped_what_and_whose_it_was()
    {
        var events = Parse(new()
        {
            EnemyCasts = [new EnemyCasting(10_000, Add, Mend) { CastMs = 2500, InterruptedAfterMs = 900, InterruptedBy = Healer, InterruptedWith = Shock }],
        });

        var done = events.InterruptsAndDispels.ShouldHaveSingleItem();
        (done.Time, done.PlayerId, done.Kind, done.Ability, done.Removed, done.From)
            .ShouldBe((new LogTime(10_900), Healer, InterruptOrDispelKind.Interrupt, "Wind Shear", "Healing Breeze", "Earthwhisper Tender"));
        done.Pet.ShouldBeEmpty();
    }

    [Fact]
    public void A_totem_s_dispel_is_its_owner_s_and_names_the_totem()
    {
        var events = Parse(new() { Dispels = [new Dispelling(5000, Totem, Cleanse, Tank, Poison)] });

        var done = events.InterruptsAndDispels.ShouldHaveSingleItem();
        (done.PlayerId, done.Kind, done.Ability, done.Removed, done.From, done.FromId, done.RemovedId)
            .ShouldBe((Healer, InterruptOrDispelKind.Dispel, "Poison Cleansing", "Toxic Spores", "Tank1", Tank, Poison));
        done.Pet.ShouldBe("Poison Cleansing Totem");
    }

    [Fact]
    public void A_debuff_runs_from_when_it_went_on_to_when_it_came_off_with_the_most_stacks_it_reached()
    {
        var events = Parse(new()
        {
            Debuffs =
            [
                new Debuffing(10_000, Healer, Add, Poison, 6000) { Stacks = 3 },
                new Debuffing(30_000, Healer, Add, Poison, null),

                // The party's own, like Sated, is not listed.
                new Debuffing(40_000, Healer, Tank, Poison, 1000),
            ],
        });

        events.Debuffs.Select(debuff => (debuff.Start, debuff.End, debuff.Source, debuff.Ability, debuff.Stacks)).ShouldBe(
        [
            (new LogTime(10_000), new LogTime(16_000), "Earthwhisper Tender", "Toxic Spores", 3),
            (new LogTime(30_000), events.End, "Earthwhisper Tender", "Toxic Spores", 1),
        ]);
    }

    [Fact]
    public void Every_time_a_debuff_goes_on_a_player_is_read_the_party_s_own_too()
    {
        var events = Parse(new()
        {
            Debuffs =
            [
                new Debuffing(40_000, Healer, Healer, Poison, 1000),
                new Debuffing(30_000, Tank, Add, Poison, null),
            ],
        });

        events.DebuffApplications.ShouldBe(
        [
            new DebuffApplication(new LogTime(30_000), Tank, Poison),
            new DebuffApplication(new LogTime(40_000), Healer, Poison),
        ]);
    }

    [Fact]
    public void A_buff_a_player_put_on_a_player_runs_from_when_it_went_on_to_when_it_came_off()
    {
        var events = Parse(new()
        {
            Buffs =
            [
                new Buffing(10_000, Tank, Healer, Wave, 6000),
                new Buffing(30_000, Healer, Healer, Wave, null),
            ],
        });

        events.Buffs.Select(buff => (buff.Start, buff.End, buff.PlayerId, buff.SourceId, buff.Ability)).ShouldBe(
        [
            (new LogTime(10_000), new LogTime(16_000), Tank, Healer, "Healing Wave"),
            (new LogTime(30_000), events.End, Healer, Healer, "Healing Wave"),
        ]);
    }

    [Fact]
    public void A_buff_a_pet_or_totem_put_on_a_player_is_its_player_s()
    {
        var events = Parse(new() { Buffs = [new Buffing(10_000, Tank, Totem, Wave, 6000)] });

        events.Buffs.ShouldHaveSingleItem().SourceId.ShouldBe(Healer);
    }

    [Fact]
    public void A_buff_an_enemy_or_nobody_put_on_a_player_says_nothing_of_the_party_s_cooldowns_and_is_left_out()
    {
        var events = Parse(new() { Buffs = [new Buffing(10_000, Tank, Add, Wave, 6000), new Buffing(20_000, Tank, 0, Wave, 6000)] });

        events.Buffs.ShouldBeEmpty();
    }

    [Fact]
    public void A_buff_put_on_something_that_is_no_player_is_left_out()
    {
        var events = Parse(new() { Buffs = [new Buffing(10_000, Totem, Healer, Wave, 6000), new Buffing(10_000, Add, Healer, Wave, 6000)] });

        events.Buffs.ShouldBeEmpty();
    }

    [Fact]
    public void A_buff_that_goes_on_again_before_it_comes_off_is_one_buff()
    {
        var events = Parse(new() { Buffs = [new Buffing(10_000, Tank, Healer, Wave, 6000), new Buffing(12_000, Tank, Healer, Wave, 6000)] });

        // Two buffs of the same ability from the same player on the same player are one while it is on.
        events.Buffs.Select(buff => (buff.Start, buff.End)).ShouldBe([(new LogTime(10_000), new LogTime(16_000))]);
    }
}
