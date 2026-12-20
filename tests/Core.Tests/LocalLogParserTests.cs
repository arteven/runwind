using Runwind.Core.CombatLog;
using Runwind.Core.Logs;
using Runwind.Core.Replay;
using Runwind.Core.Time;
using Runwind.Testing;
using Shouldly;

namespace Runwind.Core.Tests;

// The local combat log parser: the game's own text into keys and combat events. One hand-written line per event shape.
// Times are written as seconds from the start line at UTC+1, whose stamp ends in a bare "1" after the milliseconds.
public class LocalLogParserTests
{
    private const string Healer = "Player-1305-0A1B2C3D";
    private const string Tank = "Player-1305-0A1B2C3E";
    private const string Outsider = "Player-1305-0A1B2C3F";
    private const string Raptor = "Creature-0-3776-1762-9559-129517-0000A5E1F7";
    private const string Warden = "Creature-0-3776-1762-9559-129600-0000A5E1F8";
    private const string Nobody = "0000000000000000";

    private static string At(int seconds, int milliseconds = 0) =>
        $"12/17/2026 22:{10 + seconds / 60:00}:{seconds % 60:00}.{milliseconds:000}1";

    private static string Block(string info, long health, long max, int powerType = 0, long power = 0, long powerMax = 0) =>
        $"{info},{Nobody},{health},{max},3000,2000,1000,0,0,0,{powerType},{power},{powerMax},0,100.5,200.5,1490,1.57,80";

    private static string Damaged(long amount, long overkill = -1, long absorbed = 0) =>
        $"{amount},{amount},{overkill},1,0,0,{absorbed},nil,nil,nil";

    private static string StartLine(int level = 13) => $"{At(0)}  CHALLENGE_MODE_START,\"Kings' Rest\",1762,249,{level},[9,10,147]";

    private static string Roster() => string.Join("\r\n",
        $"{At(0)}  COMBATANT_INFO,{Healer},1,1500,300,2000,5000,0,0,0,200,200,200,0,0,300,300,300,0,500,100,100,100,3000,264,[(1,2),(3,4)],(5,6),[0,0,0,0],[(100,200,[],[])],[{Healer},1234]",
        $"{At(0)}  COMBATANT_INFO,{Tank},1,1500,300,2000,5000,0,0,0,200,200,200,0,0,300,300,300,0,500,100,100,100,3000,73,[(1,2)],(5,6),[0,0,0,0],[],[]");

    // The healer's own hit on the raptor, so both the party and "mine" are known before anything else.
    private static string Hello() =>
        $"{At(1)}  SPELL_CAST_SUCCESS,{Healer},\"Aelira-Draenor-EU\",0x511,0x0,{Nobody},nil,0x80000000,0x80000000,774,\"Rejuvenation\",0x8,{Block(Healer, 90000, 100000, 0, 40000, 100000)},{Healer}";

    private static LocalKey Read(params string[] lines) =>
        LocalLogParser.Parse(string.Join("\r\n", lines) + "\r\n").Keys.ShouldHaveSingleItem();

    private static LocalKey ReadKey(params string[] lines) =>
        Read([StartLine(), Roster(), Hello(), .. lines]);

    private static string RaptorHitsHealer(int seconds, long amount, long health, long overkill = -1, long absorbed = 0) =>
        $"{At(seconds)}  SPELL_DAMAGE,{Raptor},\"Reanimated Raptor\",0xa48,0x0,{Healer},\"Aelira-Draenor-EU\",0x511,0x0,260016,\"Maul\",0x1,{Block(Healer, health, 100000)},{Damaged(amount, overkill, absorbed)}";

    // ---- reading lines

    [Fact]
    public void A_bare_digit_after_the_milliseconds_is_the_UTC_offset()
    {
        // .5261 is .526 s at UTC+1: 22:02:13.526 local is 21:02:13.526 UTC.
        var east = CombatLogLine.Parse("12/17/2026 22:02:13.5261  COMBAT_LOG_VERSION,22")!;
        var west = CombatLogLine.Parse("9/23/2026 13:00:53.247-5  CHALLENGE_MODE_END,1762,0,0,0")!;

        east.Time.ShouldBe(new DateTimeOffset(2026, 12, 17, 21, 2, 13, 526, TimeSpan.Zero));
        east.Time.Offset.ShouldBe(TimeSpan.FromHours(1));
        west.Time.ShouldBe(new DateTimeOffset(2026, 9, 23, 18, 0, 53, 247, TimeSpan.Zero));
    }

    [Fact]
    public void A_comma_inside_quotes_or_brackets_does_not_split_a_field()
    {
        var line = CombatLogLine.Parse($"{At(5)}  SPELL_DAMAGE,{Warden},\"Overseer Kar'gath, the Cruel\",0xa48,[1,2],(3,4),x")!;

        line.Fields.ShouldBe([Warden, "Overseer Kar'gath, the Cruel", "0xa48", "[1,2]", "(3,4)", "x"]);
    }

    [Fact]
    public void A_half_line_at_the_end_is_left_for_next_time_and_CRLF_is_dropped()
    {
        var whole = $"{StartLine()}\r\n{Roster()}\r\n";
        var text = whole + $"{At(3)}  SPELL_DAMAGE,{Raptor},\"Raptor\",0xa48";

        var parsed = LocalLogParser.Parse(text);

        parsed.ConsumedBytes.ShouldBe(System.Text.Encoding.UTF8.GetByteCount(whole));
        parsed.SkippedLines.ShouldBe(0);
        parsed.Keys.ShouldHaveSingleItem().Combatants.Length.ShouldBe(2);
    }

    [Fact]
    public void A_line_that_is_not_a_combat_log_line_is_counted_and_skipped()
    {
        var parsed = LocalLogParser.Parse($"{StartLine()}\n\nnot a line\n{Roster()}\n");

        parsed.SkippedLines.ShouldBe(1);
        parsed.Keys.ShouldHaveSingleItem();
    }

    [Fact]
    public void The_version_header_is_read()
    {
        var parsed = LocalLogParser.Parse($"{At(0)}  COMBAT_LOG_VERSION,22,ADVANCED_LOG_ENABLED,1,BUILD_VERSION,12.1.7,PROJECT_ID,1\n{StartLine()}\n");

        parsed.Header.ShouldBe(new LocalLogHeader(22, true, "12.1.7"));
    }

    // ---- key lines

    [Fact]
    public void The_start_and_end_lines_give_the_key_and_how_it_ended()
    {
        var key = Read(
            StartLine(),
            Roster(),
            $"{At(1800)}  CHALLENGE_MODE_END,1762,1,13,2151736,316.747437,2983.405762");

        key.Dungeon.ShouldBe("Kings' Rest");
        (key.InstanceId, key.ChallengeMapId, key.Level).ShouldBe((1762, 249, 13));
        key.Affixes.ShouldBe([9, 10, 147]);
        key.Start.ShouldBe(new DateTimeOffset(2026, 12, 17, 21, 10, 0, 0, TimeSpan.Zero));
        key.End.ShouldBe(new LocalKeyEnd(key.Start.AddSeconds(1800), true, TimeSpan.FromMilliseconds(2151736)));
        key.Events.End.ShouldBe(new LogTime(1_800_000));
        key.Events.Zone.ShouldBe(1762);
    }

    [Fact]
    public void A_zeroed_end_line_right_before_a_start_line_is_the_end_of_no_key()
    {
        var parsed = LocalLogParser.Parse(string.Join("\n",
            $"{At(0)}  CHALLENGE_MODE_END,1762,0,0,0,0.000000,0.000000",
            StartLine(),
            Roster(),
            $"{At(1800)}  CHALLENGE_MODE_END,1762,1,13,2151736,316.7,2983.4",
            $"{At(1900)}  CHALLENGE_MODE_END,1762,0,0,0,0.000000,0.000000",
            $"{At(1900)}  CHALLENGE_MODE_START,\"The Underrot\",1841,251,12,[9]",
            $"{At(1900)}  CHALLENGE_MODE_END,1841,0,0,0,0.000000,0.000000") + "\n");

        parsed.Keys.Select(key => key.Dungeon).ShouldBe(["Kings' Rest", "The Underrot"]);
        parsed.Keys[0].End.ShouldNotBeNull();
        parsed.Keys[0].ResetAt.ShouldBeNull();
        parsed.Keys[1].End.ShouldBeNull();
        parsed.Keys[1].ResetAt.ShouldNotBeNull();
    }

    [Fact]
    public void A_key_with_no_end_runs_to_the_last_line()
    {
        var key = ReadKey(RaptorHitsHealer(120, 5000, 80000));

        key.End.ShouldBeNull();
        key.Events.End.ShouldBe(new LogTime(120_000));
        key.LastLine.ShouldBe(key.Start.AddSeconds(120));
    }

    [Fact]
    public void A_start_for_the_same_key_with_no_end_between_continues_it()
    {
        var parsed = LocalLogParser.Parse(string.Join("\n",
            StartLine(),
            Roster(),
            RaptorHitsHealer(10, 5000, 80000),
            $"{At(60)}  ZONE_CHANGE,0,\"Dazar'alor\",0",
            StartLine(),
            RaptorHitsHealer(70, 5000, 70000)) + "\n");

        var key = parsed.Keys.ShouldHaveSingleItem();
        key.Events.Hits.Length.ShouldBe(2);
        key.ZoneChanges.ShouldBe([new LocalZoneChange(key.Start.AddSeconds(60), 0, "Dazar'alor")]);
    }

    [Fact]
    public void A_start_for_another_level_is_another_key()
    {
        var parsed = LocalLogParser.Parse(string.Join("\n", StartLine(13), Roster(), StartLine(14)) + "\n");

        parsed.Keys.Select(key => key.Level).ShouldBe([13, 14]);
    }

    [Fact]
    public void The_spec_is_the_last_number_before_the_first_bracket_of_a_combatant_line()
    {
        var key = ReadKey();

        key.Combatants.Select(combatant => combatant.SpecId).ShouldBe([264, 73]);
        key.Combatants.Select(combatant => combatant.Realm).ShouldBe(["Draenor", ""]);
    }

    [Fact]
    public void The_unit_flagged_as_mine_is_the_one_whose_game_wrote_the_log()
    {
        var key = ReadKey(RaptorHitsHealer(5, 5000, 80000));

        key.Me.ShouldNotBeNull().Guid.ShouldBe(Healer);
        key.Me.Name.ShouldBe("Aelira-Draenor-EU".Split('-')[0]);
        key.Combatants.Single(combatant => combatant.Guid == Tank).IsMine.ShouldBeFalse();
    }

    // ---- hits

    [Fact]
    public void Health_on_a_damage_line_is_what_the_player_has_after_the_hit()
    {
        var key = ReadKey(RaptorHitsHealer(5, 5000, 45000));

        var hit = key.Events.Hits.ShouldHaveSingleItem();
        (hit.Time, hit.Source, hit.Ability, hit.AbilityId).ShouldBe((new LogTime(5000), "Reanimated Raptor", "Maul", 260016));
        (hit.HitPoints, hit.MaxHitPoints).ShouldBe((45000, 100000));
        key.Events.Players.Single(player => player.Name == "Aelira").MaxHitPoints.ShouldBe(100000);
    }

    [Fact]
    public void A_swing_is_counted_once_from_the_line_that_lands()
    {
        var key = ReadKey(
            $"{At(5)}  SWING_DAMAGE,{Raptor},\"Reanimated Raptor\",0xa48,0x0,{Healer},\"Aelira-Draenor-EU\",0x511,0x0,{Block(Raptor, 90000, 90000)},{Damaged(1200)}",
            $"{At(5)}  SWING_DAMAGE_LANDED,{Raptor},\"Reanimated Raptor\",0xa48,0x0,{Healer},\"Aelira-Draenor-EU\",0x511,0x0,{Block(Healer, 88800, 100000)},{Damaged(1200)}");

        var hit = key.Events.Hits.ShouldHaveSingleItem();
        hit.HitPoints.ShouldBe(88800);
        var damage = key.Events.Damage.ShouldHaveSingleItem();
        (damage.Amount, damage.IsAutoAttack).ShouldBe((1200, true));
    }

    [Fact]
    public void Absorbed_damage_is_added_to_the_amount_of_enemy_damage()
    {
        var key = ReadKey(RaptorHitsHealer(5, 3000, 45000, absorbed: 2000));

        key.Events.Damage.ShouldHaveSingleItem().Amount.ShouldBe(5000);
    }

    [Fact]
    public void A_hit_a_shield_takes_whole_is_damage_taken_without_a_health_reading()
    {
        var key = ReadKey(
            $"{At(5)}  SPELL_MISSED,{Raptor},\"Reanimated Raptor\",0xa48,0x0,{Healer},\"Aelira-Draenor-EU\",0x511,0x0,260016,\"Maul\",0x1,ABSORB,false,4200,nil",
            $"{At(6)}  SWING_MISSED,{Raptor},\"Reanimated Raptor\",0xa48,0x0,{Healer},\"Aelira-Draenor-EU\",0x511,0x0,ABSORB,false,900,nil",
            $"{At(7)}  SPELL_MISSED,{Raptor},\"Reanimated Raptor\",0xa48,0x0,{Healer},\"Aelira-Draenor-EU\",0x511,0x0,260016,\"Maul\",0x1,DODGE,false");

        key.Events.Hits.ShouldBeEmpty();
        key.Events.Damage.Select(damage => (damage.Time, damage.Ability, damage.Amount)).ShouldBe(
        [
            (new LogTime(5000), "Maul", 4200L),
            (new LogTime(6000), "Melee", 900L),
        ]);
    }

    [Fact]
    public void A_damage_over_time_tick_a_shield_takes_whole_is_neither_damage_taken_nor_contact()
    {
        var key = ReadKey(
            $"{At(5)}  SPELL_PERIODIC_MISSED,{Raptor},\"Reanimated Raptor\",0xa48,0x0,{Healer},\"Aelira-Draenor-EU\",0x511,0x0,260016,\"Maul\",0x1,ABSORB,false,4200,nil",
            Dies(40, Raptor, "Reanimated Raptor"));

        key.Events.Damage.ShouldBeEmpty();
        key.Events.Pulls.ShouldBeEmpty();
    }

    [Fact]
    public void Environmental_damage_has_nineteen_advanced_fields_before_its_type()
    {
        var key = ReadKey(
            $"{At(5)}  ENVIRONMENTAL_DAMAGE,{Nobody},nil,0x80000000,0x80000000,{Healer},\"Aelira-Draenor-EU\",0x511,0x0,{Block(Healer, 60000, 100000)},Falling,{Damaged(40000, absorbed: 1000)}");

        var hit = key.Events.Hits.ShouldHaveSingleItem();
        (hit.Ability, hit.Source, hit.SourceId, hit.HitPoints).ShouldBe(("Falling", string.Empty, 0, 60000));
        var damage = key.Events.Damage.ShouldHaveSingleItem();
        (damage.Amount, damage.SourceId).ShouldBe((41000, 0));
    }

    [Fact]
    public void Damage_from_the_party_or_another_friendly_unit_is_not_enemy_damage_but_a_player_outside_the_party_is_not_a_hit_on_anyone()
    {
        var key = ReadKey(
            $"{At(5)}  DAMAGE_SPLIT,{Tank},\"Brann-Draenor-EU\",0x512,0x0,{Healer},\"Aelira-Draenor-EU\",0x511,0x0,98021,\"Spirit Link\",0x20,{Block(Healer, 70000, 100000)},{Damaged(3000)}",
            $"{At(6)}  SPELL_DAMAGE,{Raptor},\"Reanimated Raptor\",0xa48,0x0,{Outsider},\"Stranger-Draenor-EU\",0x548,0x0,260016,\"Maul\",0x1,{Block(Outsider, 50000, 100000)},{Damaged(5000)}");

        key.Events.Hits.ShouldHaveSingleItem().Source.ShouldBe("Brann");
        key.Events.Damage.ShouldBeEmpty();
    }

    [Fact]
    public void Mechanic_damage_with_no_source_unit_counts_as_enemy_damage_and_a_hit_from_a_hostile_unit_counts_too()
    {
        var key = ReadKey(
            $"{At(5)}  SPELL_PERIODIC_DAMAGE,{Nobody},nil,0x80000000,0x80000000,{Healer},\"Aelira-Draenor-EU\",0x511,0x0,1246845,\"Unstable Singularity\",0x20,{Block(Healer, 60000, 100000)},{Damaged(25000)}",
            RaptorHitsHealer(6, 3000, 57000));

        key.Events.Damage.Select(damage => (damage.Ability, damage.Amount, damage.SourceId)).ShouldBe([("Unstable Singularity", 25000L, 0), ("Maul", 3000L, key.Events.Damage[1].SourceId)]);
    }

    [Fact]
    public void Damage_a_party_member_does_to_themselves_is_not_enemy_damage()
    {
        var key = ReadKey(
            $"{At(5)}  SPELL_DAMAGE,{Healer},\"Aelira-Draenor-EU\",0x511,0x0,{Healer},\"Aelira-Draenor-EU\",0x511,0x0,452930,\"Fel Armor\",0x20,{Block(Healer, 95000, 100000)},{Damaged(5000)}",
            $"{At(6)}  SPELL_PERIODIC_DAMAGE,{Tank},\"Brann-Draenor-EU\",0x512,0x0,{Healer},\"Aelira-Draenor-EU\",0x511,0x0,6940,\"Blessing of Sacrifice\",0x2,{Block(Healer, 90000, 100000)},{Damaged(5000)}");

        key.Events.Hits.Length.ShouldBe(2);
        key.Events.Damage.ShouldBeEmpty();
    }

    // ---- deaths

    [Fact]
    public void The_lethal_hit_within_two_seconds_is_the_killer_and_Feign_Death_is_not_a_death()
    {
        var key = ReadKey(
            RaptorHitsHealer(10, 6000, 3000),
            RaptorHitsHealer(11, 9000, 0, overkill: 6000),
            $"{At(11, 100)}  UNIT_DIED,{Nobody},nil,0x80000000,0x80000000,{Healer},\"Aelira-Draenor-EU\",0x511,0x0,0",
            $"{At(30)}  UNIT_DIED,{Nobody},nil,0x80000000,0x80000000,{Tank},\"Brann-Draenor-EU\",0x512,0x0,1");

        var death = key.Events.Deaths.ShouldHaveSingleItem();
        (death.Time, death.Source, death.Ability, death.AbilityId).ShouldBe((new LogTime(11_100), "Reanimated Raptor", "Maul", 260016));
    }

    [Fact]
    public void A_death_with_no_lethal_hit_in_the_last_two_seconds_has_no_killer()
    {
        var key = ReadKey(
            RaptorHitsHealer(10, 9000, 0, overkill: 6000),
            $"{At(13)}  UNIT_DIED,{Nobody},nil,0x80000000,0x80000000,{Healer},\"Aelira-Draenor-EU\",0x511,0x0,0");

        var death = key.Events.Deaths.ShouldHaveSingleItem();
        (death.Source, death.Ability, death.SourceId).ShouldBe((string.Empty, string.Empty, 0));
    }

    [Fact]
    public void A_death_of_a_creature_is_not_a_player_death()
    {
        var key = ReadKey($"{At(30)}  UNIT_DIED,{Nobody},nil,0x80000000,0x80000000,{Raptor},\"Reanimated Raptor\",0xa48,0x0,0");

        key.Events.Deaths.ShouldBeEmpty();
    }

    // ---- casts and auras

    [Fact]
    public void A_cast_with_a_bar_begins_at_its_start_and_an_interrupt_names_the_spell_it_stopped()
    {
        var key = ReadKey(
            $"{At(10)}  SPELL_CAST_START,{Warden},\"Overseer Kar'gath, the Cruel\",0xa48,0x0,{Nobody},nil,0x80000000,0x80000000,265968,\"Healing Surge\",0x8,{Block(Warden, 1, 1)}",
            $"{At(11)}  SPELL_INTERRUPT,{Tank},\"Brann-Draenor-EU\",0x512,0x0,{Warden},\"Overseer Kar'gath, the Cruel\",0xa48,0x0,6552,\"Pummel\",0x1,265968,\"Healing Surge\",0x8",
            $"{At(12)}  SPELL_CAST_START,{Warden},\"Overseer Kar'gath, the Cruel\",0xa48,0x0,{Nobody},nil,0x80000000,0x80000000,265968,\"Healing Surge\",0x8,{Block(Warden, 1, 1)}",
            $"{At(14)}  SPELL_CAST_SUCCESS,{Warden},\"Overseer Kar'gath, the Cruel\",0xa48,0x0,{Healer},\"Aelira-Draenor-EU\",0x511,0x0,265968,\"Healing Surge\",0x8,{Block(Warden, 1, 1)}");

        var stopped = key.Events.EnemyCasts[0];
        (stopped.Time, stopped.InterruptedAt, stopped.End, stopped.Caster).ShouldBe((new LogTime(10_000), new LogTime(11_000), new LogTime(11_000), "Overseer Kar'gath, the Cruel"));
        var finished = key.Events.EnemyCasts[1];
        (finished.Time, finished.End, finished.InterruptedAt, finished.Target).ShouldBe((new LogTime(12_000), new LogTime(14_000), (LogTime?)null, "Aelira"));

        var removal = key.Events.InterruptsAndDispels.ShouldHaveSingleItem();
        (removal.Kind, removal.Ability, removal.Removed, removal.RemovedId, removal.From).ShouldBe((InterruptOrDispelKind.Interrupt, "Pummel", "Healing Surge", 265968, "Overseer Kar'gath, the Cruel"));
        removal.PlayerId.ShouldBe(key.Events.Players.Single(player => player.Name == "Brann").Id);
    }

    [Fact]
    public void A_dispel_is_credited_to_the_player_who_cast_it_and_to_their_pet_when_it_was_theirs()
    {
        var pet = "Pet-0-3776-1762-9559-416-0000A5E1F9";
        var key = ReadKey(
            $"{At(5)}  SPELL_DISPEL,{Healer},\"Aelira-Draenor-EU\",0x511,0x0,{Tank},\"Brann-Draenor-EU\",0x512,0x0,88423,\"Nature's Cure\",0x8,265346,\"Pallid Command\",0x20,DEBUFF",
            $"{At(6)}  SPELL_SUMMON,{Healer},\"Aelira-Draenor-EU\",0x511,0x0,{pet},\"Spirit Beast\",0x2111,0x0,883,\"Call Pet 1\",0x1",
            $"{At(7)}  SPELL_INTERRUPT,{pet},\"Spirit Beast\",0x1111,0x0,{Warden},\"Overseer Kar'gath, the Cruel\",0xa48,0x0,47482,\"Leap\",0x1,265968,\"Healing Surge\",0x8");

        var dispel = key.Events.InterruptsAndDispels[0];
        (dispel.Kind, dispel.RemovedId, dispel.From, dispel.Pet).ShouldBe((InterruptOrDispelKind.Dispel, 265346, "Brann", string.Empty));
        var interrupt = key.Events.InterruptsAndDispels[1];
        (interrupt.PlayerId, interrupt.Pet).ShouldBe((dispel.PlayerId, "Spirit Beast"));
    }

    [Fact]
    public void Mana_comes_from_the_power_block_on_the_casters_own_cast()
    {
        var key = ReadKey(
            $"{At(5)}  SPELL_CAST_SUCCESS,{Healer},\"Aelira-Draenor-EU\",0x511,0x0,{Tank},\"Brann-Draenor-EU\",0x512,0x0,774,\"Rejuvenation\",0x8,{Block(Healer, 90000, 100000, 0, 25000, 100000)}",
            $"{At(6)}  SPELL_CAST_SUCCESS,{Healer},\"Aelira-Draenor-EU\",0x511,0x0,{Nobody},nil,0x80000000,0x80000000,768,\"Cat Form\",0x1,{Block(Healer, 90000, 100000, 3, 80, 100)}");

        key.Events.Resources.Select(reading => (reading.Time, reading.Mana)).ShouldBe(
        [
            (new LogTime(1000), 0.4),
            (new LogTime(5000), 0.25),
            (new LogTime(6000), (double?)null),
        ]);
        key.Events.PlayerCasts.Select(cast => (cast.Ability, cast.Target)).ShouldBe([("Rejuvenation", string.Empty), ("Rejuvenation", "Brann"), ("Cat Form", string.Empty)]);
    }

    [Fact]
    public void Auras_still_open_at_the_end_are_closed_there_and_a_removal_with_no_apply_is_dropped()
    {
        var key = Read(
            StartLine(),
            Roster(),
            Hello(),
            $"{At(5)}  SPELL_AURA_REMOVED,{Warden},\"Overseer Kar'gath, the Cruel\",0xa48,0x0,{Healer},\"Aelira-Draenor-EU\",0x511,0x0,265346,\"Pallid Command\",0x20,DEBUFF",
            $"{At(10)}  SPELL_AURA_APPLIED,{Warden},\"Overseer Kar'gath, the Cruel\",0xa48,0x0,{Healer},\"Aelira-Draenor-EU\",0x511,0x0,265346,\"Pallid Command\",0x20,DEBUFF",
            $"{At(11)}  SPELL_AURA_APPLIED_DOSE,{Warden},\"Overseer Kar'gath, the Cruel\",0xa48,0x0,{Healer},\"Aelira-Draenor-EU\",0x511,0x0,265346,\"Pallid Command\",0x20,DEBUFF,3",
            $"{At(12)}  SPELL_AURA_APPLIED,{Tank},\"Brann-Draenor-EU\",0x512,0x0,{Healer},\"Aelira-Draenor-EU\",0x511,0x0,6673,\"Battle Shout\",0x1,BUFF",
            $"{At(13)}  SPELL_AURA_REMOVED,{Tank},\"Brann-Draenor-EU\",0x512,0x0,{Healer},\"Aelira-Draenor-EU\",0x511,0x0,6673,\"Battle Shout\",0x1,BUFF",
            $"{At(14)}  SPELL_AURA_APPLIED,{Warden},\"Overseer Kar'gath, the Cruel\",0xa48,0x0,{Healer},\"Aelira-Draenor-EU\",0x511,0x0,265347,\"Dread\",0x20,DEBUFF",
            $"{At(60)}  CHALLENGE_MODE_END,1762,1,13,51000,0,0");

        var debuffs = key.Events.Debuffs;
        debuffs.Length.ShouldBe(2);
        (debuffs[0].Ability, debuffs[0].Start, debuffs[0].End, debuffs[0].Stacks).ShouldBe(("Pallid Command", new LogTime(10_000), new LogTime(60_000), 3));
        (debuffs[1].Ability, debuffs[1].Start, debuffs[1].End).ShouldBe(("Dread", new LogTime(14_000), new LogTime(60_000)));
        key.Events.DebuffApplications.Select(application => (application.Time, application.AbilityId)).ShouldBe([(new LogTime(10_000), 265346), (new LogTime(14_000), 265347)]);

        var buff = key.Events.Buffs.ShouldHaveSingleItem();
        (buff.Start, buff.End, buff.AbilityId).ShouldBe((new LogTime(12_000), new LogTime(13_000), 6673));
        buff.SourceId.ShouldBe(key.Events.Players.Single(player => player.Name == "Brann").Id);
    }

    // ---- boss Pulls

    [Fact]
    public void Each_attempt_at_a_boss_is_its_own_Pull()
    {
        var key = ReadKey(
            $"{At(100)}  ENCOUNTER_START,2124,\"Overseer Kar'gath\",8,5,1762",
            RaptorHitsHealer(101, 5000, 80000).Replace(Raptor, Warden),
            $"{At(160)}  ENCOUNTER_END,2124,\"Overseer Kar'gath\",8,5,0,60000",
            $"{At(200)}  ENCOUNTER_START,2124,\"Overseer Kar'gath\",8,5,1762",
            $"{At(290)}  ENCOUNTER_END,2124,\"Overseer Kar'gath\",8,5,1,90000");

        key.Events.Pulls.Select(pull => (pull.Name, pull.IsBoss, pull.EncounterId, pull.Start, pull.End)).ShouldBe(
        [
            ("Overseer Kar'gath", true, 2124, new LogTime(100_000), new LogTime(160_000)),
            ("Overseer Kar'gath", true, 2124, new LogTime(200_000), new LogTime(290_000)),
        ]);
        key.Events.Pulls[0].Actors.Select(actor => actor.GameId).ShouldBe([129600]);
        key.Events.Encounters().ShouldBe([2124]);
    }

    // ---- trash Pulls

    private static string Dies(int seconds, string guid, string name, string flags = "0xa48") =>
        $"{At(seconds)}  UNIT_DIED,{Nobody},nil,0x80000000,0x80000000,{guid},\"{name}\",{flags},0x0,0";

    private static string HealerHits(int seconds, string target, string name, long amount) =>
        $"{At(seconds)}  SPELL_DAMAGE,{Healer},\"Aelira-Draenor-EU\",0x511,0x0,{target},\"{name}\",0xa48,0x0,8921,\"Moonfire\",0x40,{Block(target, 1000, 90000)},{Damaged(amount)}";

    private static string Mob(int number) => $"Creature-0-3776-1762-9559-129517-{number:0000000000}";

    [Fact]
    public void Trash_is_cut_into_Pulls_by_new_unit_or_half_dead_and_named_after_the_unit_that_took_the_most_party_damage()
    {
        var key = ReadKey(
            HealerHits(10, Mob(1), "Reanimated Raptor", 500),
            HealerHits(12, Mob(2), "Reanimated Raptor", 9000),
            Dies(20, Mob(1), "Reanimated Raptor"),
            Dies(21, Mob(2), "Reanimated Raptor"),
            HealerHits(60, Warden, "Shadowguard Warden", 700),
            Dies(80, Warden, "Shadowguard Warden"));

        key.Events.Pulls.Select(pull => (pull.Name, pull.IsBoss, pull.Start, pull.End)).ShouldBe(
        [
            ("Reanimated Raptor", false, new LogTime(10_000), new LogTime(21_000)),
            ("Shadowguard Warden", false, new LogTime(60_000), new LogTime(80_000)),
        ]);
        key.Events.Pulls[0].Actors.ShouldBe([new EnemyActor(key.Events.Pulls[0].Actors[0].Id, 129517)]);
    }

    [Fact]
    public void A_miss_either_way_a_cast_at_the_party_and_an_aura_on_it_each_keep_a_fought_unit_in_the_Pull()
    {
        var key = ReadKey(
            RaptorHitsHealer(10, 1000, 80000),
            $"{At(25)}  SPELL_CAST_SUCCESS,{Raptor},\"Reanimated Raptor\",0xa48,0x0,{Tank},\"Brann-Draenor-EU\",0x512,0x0,260016,\"Maul\",0x1,{Block(Raptor, 100, 100)}",
            $"{At(40)}  SPELL_AURA_APPLIED,{Raptor},\"Reanimated Raptor\",0xa48,0x0,{Tank},\"Brann-Draenor-EU\",0x512,0x0,260016,\"Maul\",0x1,DEBUFF",
            $"{At(55)}  SPELL_MISSED,{Healer},\"Aelira-Draenor-EU\",0x511,0x0,{Raptor},\"Reanimated Raptor\",0xa48,0x0,8921,\"Moonfire\",0x40,IMMUNE,false");

        key.Events.Pulls.Select(pull => (pull.Start, pull.End)).ShouldBe([(new LogTime(10_000), new LogTime(55_000))]);
    }

    [Fact]
    public void A_unit_that_only_casts_at_the_party_without_damage_passing_either_way_is_no_Pull()
    {
        var key = ReadKey(
            $"{At(20)}  SPELL_CAST_SUCCESS,{Warden},\"Shadowguard Warden\",0xa48,0x0,{Tank},\"Brann-Draenor-EU\",0x512,0x0,260016,\"Maul\",0x1,{Block(Warden, 100, 100)}",
            $"{At(50)}  SPELL_AURA_APPLIED,{Warden},\"Shadowguard Warden\",0xa48,0x0,{Tank},\"Brann-Draenor-EU\",0x512,0x0,260016,\"Maul\",0x1,DEBUFF");

        key.Events.Pulls.ShouldBeEmpty();
    }

    [Fact]
    public void A_player_outside_the_party_does_not_touch_a_unit()
    {
        var key = ReadKey(
            $"{At(10)}  SPELL_DAMAGE,{Outsider},\"Stranger-Draenor-EU\",0x548,0x0,{Raptor},\"Reanimated Raptor\",0xa48,0x0,8921,\"Moonfire\",0x40,{Block(Raptor, 100, 1000)},{Damaged(900)}",
            Dies(40, Raptor, "Reanimated Raptor"));

        key.Events.Pulls.ShouldBeEmpty();
    }

    [Fact]
    public void Casts_and_auras_the_party_puts_on_an_enemy_and_hostile_units_that_never_touch_the_party_are_not_contact()
    {
        var key = ReadKey(
            $"{At(10)}  SPELL_CAST_SUCCESS,{Healer},\"Aelira-Draenor-EU\",0x511,0x0,{Raptor},\"Reanimated Raptor\",0xa48,0x0,8921,\"Moonfire\",0x40,{Block(Healer, 100, 100)}",
            $"{At(20)}  SPELL_AURA_APPLIED,{Healer},\"Aelira-Draenor-EU\",0x511,0x0,{Raptor},\"Reanimated Raptor\",0xa48,0x0,164812,\"Moonfire\",0x40,DEBUFF",
            $"{At(30)}  SPELL_DAMAGE,{Warden},\"Shadowguard Warden\",0xa48,0x0,{Raptor},\"Reanimated Raptor\",0xa48,0x0,260016,\"Maul\",0x1,{Block(Raptor, 1, 100)},{Damaged(5)}");

        key.Events.Pulls.ShouldBeEmpty();
    }

    [Fact]
    public void A_unit_an_enemy_summoned_does_not_name_a_Pull_while_another_unit_took_damage()
    {
        var totem = "Creature-0-3776-1762-9559-129999-0000000001";
        var key = ReadKey(
            $"{At(10)}  SPELL_SUMMON,{Warden},\"Shadowguard Warden\",0xa48,0x0,{totem},\"Magma Totem\",0xa48,0x0,5000,\"Totem\",0x1",
            HealerHits(11, totem, "Magma Totem", 90000),
            HealerHits(12, Warden, "Shadowguard Warden", 100),
            Dies(30, totem, "Magma Totem"),
            Dies(31, Warden, "Shadowguard Warden"));

        key.Events.Pulls.ShouldHaveSingleItem().Name.ShouldBe("Shadowguard Warden");
    }

    [Fact]
    public void A_Pull_where_only_summoned_units_took_damage_is_named_after_their_summoner()
    {
        var totem = "Creature-0-3776-1762-9559-129999-0000000001";
        var key = ReadKey(
            $"{At(10)}  SPELL_SUMMON,{Warden},\"Shadowguard Warden\",0xa48,0x0,{totem},\"Magma Totem\",0xa48,0x0,5000,\"Totem\",0x1",
            HealerHits(11, totem, "Magma Totem", 90000),
            Dies(30, totem, "Magma Totem"));

        key.Events.Pulls.ShouldHaveSingleItem().Name.ShouldBe("Shadowguard Warden");
    }

    [Fact]
    public void A_unit_first_touched_during_a_boss_encounter_is_not_trash_and_trash_still_running_at_the_boss_start_ends_there()
    {
        var key = ReadKey(
            HealerHits(10, Mob(1), "Reanimated Raptor", 500),
            HealerHits(90, Mob(1), "Reanimated Raptor", 500),
            $"{At(100)}  ENCOUNTER_START,2124,\"Overseer Kar'gath\",8,5,1762",
            HealerHits(101, Warden, "Overseer Kar'gath", 5000),
            HealerHits(105, Mob(1), "Reanimated Raptor", 500),
            $"{At(160)}  ENCOUNTER_END,2124,\"Overseer Kar'gath\",8,5,1,60000");

        key.Events.Pulls.Select(pull => (pull.Name, pull.IsBoss, pull.Start, pull.End)).ShouldBe(
        [
            ("Reanimated Raptor", false, new LogTime(10_000), new LogTime(100_000)),
            ("Overseer Kar'gath", true, new LogTime(100_000), new LogTime(160_000)),
        ]);
    }

    // ---- the real thing

    [Local]
    [Fact]
    public void The_full_real_slices_parse_when_they_are_there()
    {
        var folder = RealSlices.Folder();
        Assert.SkipUnless(folder is not null && Directory.EnumerateFiles(folder, "*.txt").Any(), "No real slices in artifacts/combatlog/.");

        foreach (var file in Directory.EnumerateFiles(folder!, "*.txt"))
        {
            var parsed = LocalLogParser.Parse(File.ReadAllBytes(file));

            parsed.Keys.ShouldNotBeEmpty(file);
            parsed.ConsumedBytes.ShouldBeGreaterThan(0, file);
            foreach (var key in parsed.Keys)
            {
                key.Combatants.ShouldNotBeEmpty(file);
                key.Events.Hits.ShouldNotBeEmpty(file);
                key.Events.Hits.ShouldAllBe(hit => hit.MaxHitPoints > 0, file);
                key.Events.PlayerCasts.ShouldNotBeEmpty(file);
                key.Events.Players.ShouldNotBeEmpty(file);
            }
        }
    }

    [Local]
    [Fact]
    public void The_full_real_keys_have_their_trash_Pulls_and_20_Spikes_each_and_the_abandoned_ones_one_Pull()
    {
        var folder = RealSlices.Folder();
        Assert.SkipUnless(folder is not null && Directory.EnumerateFiles(folder, "*.txt").Any(), "No real slices in artifacts/combatlog/.");

        var keys = Directory.EnumerateFiles(folder!, "*.txt").SelectMany(file => LocalLogParser.Parse(File.ReadAllBytes(file)).Keys).ToList();
        var full = keys.Where(key => key.End is not null).ToList();
        var voidscar = full.First(key => key.Level == 16 && key.Events.Pulls.Any(pull => pull.Name == "Taz'Rah"));
        var voidscarTrash = voidscar.Events.Pulls.Where(pull => !pull.IsBoss).ToList();

        voidscarTrash.Count.ShouldBe(15);
        voidscarTrash.Select(pull => (pull.End - pull.Start).TotalSeconds).Order().ElementAt(7).ShouldBe(59, tolerance: 1);
        voidscar.Events.Pulls.ShouldNotContain(pull => pull.Name == "Magma Totem");
        full.ShouldAllBe(key => SpikeRule.Find(key.Events).Length == 20);
        keys.Where(key => key.End is null && key.Level == 18).ShouldAllBe(key => key.Events.Pulls.Length == 1 && SpikeRule.Find(key.Events).Length >= 1 && SpikeRule.Find(key.Events).Length <= 2);
    }

    private static class RealSlices
    {
        public static string? Folder()
        {
            for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            {
                if (File.Exists(Path.Combine(directory.FullName, "Runwind.slnx")))
                {
                    var folder = Path.Combine(directory.FullName, "artifacts", "combatlog");
                    return Directory.Exists(folder) ? folder : null;
                }
            }

            return null;
        }
    }

    [Fact]
    public void The_local_Log_parser_reads_only_a_local_Log_and_says_when_the_slice_is_missing_or_empty()
    {
        var parser = new LocalLogSliceParser();

        parser.Handles(new LogLocator.Local()).ShouldBeTrue();
        parser.Handles(new LogLocator.WarcraftLogs("abc", 1)).ShouldBeFalse();
        parser.Parse([]).ShouldBeOfType<LogParseResult.Unreadable>();
        parser.Parse([new LogFile(LogRegistry.LocalSliceName, "nothing\n"u8.ToArray())]).ShouldBeOfType<LogParseResult.Unreadable>();
        parser.Parse([new LogFile(LogRegistry.LocalSliceName, FixtureRuns.ReadSlice(FixtureRuns.MurderRow))]).ShouldBeOfType<LogParseResult.Parsed>().Events.Deaths.Length.ShouldBe(16);
    }
}
