using Runwind.Core.Logs;
using Runwind.Core.Replay;
using Runwind.Core.WarcraftLogs;
using Runwind.Testing;
using Shouldly;
using Casting = Runwind.Testing.WarcraftLogsReportJson.EnemyCasting;

namespace Runwind.Core.Tests;

// How the enemy cast and interrupt streams become Enemy ability casts: a `begincast` and its `cast` are one.
public class WarcraftLogsEnemyCastTests
{
    private const int Boss = 40;
    private const int Add = 41;
    private const int Smash = 9001;
    private const int Mend = 9002;

    private static IReadOnlyList<EnemyCast> Casts(params Casting[] casting)
    {
        var report = new WarcraftLogsReportJson
        {
            Players = [(1, "Tank1"), (2, "Healer1")],
            Enemies = [(Boss, "Nalorakk")],
            Adds = [(Add, "Earthwhisper Tender")],
            Abilities = [(Smash, "Crushing Smash"), (Mend, "Healing Breeze")],
            EnemyCasts = casting,
            Fights = [new(1)],
        };
        var fight = report.Fights[0];
        LogFile[] files =
        [
            new(WarcraftLogsLogParser.FightFileName, WarcraftLogsReportJson.Bytes(report.FightHeaderAnswer(fight.Id))),
            new(WarcraftLogsLogParser.AbilitiesFileName, WarcraftLogsReportJson.Bytes(report.AbilitiesAnswer())),
            new($"{WarcraftLogsLogParser.EnemyCastsFilePrefix}1", WarcraftLogsReportJson.Bytes(WarcraftLogsReportJson.EventsAnswer(null, report.EnemyCastEvents(fight)))),
            new($"{WarcraftLogsLogParser.InterruptsFilePrefix}1", WarcraftLogsReportJson.Bytes(WarcraftLogsReportJson.EventsAnswer(null, report.InterruptEvents(fight)))),
        ];

        return new WarcraftLogsLogParser().Parse(files).ShouldBeOfType<LogParseResult.Parsed>().Events.EnemyCasts;
    }

    [Fact]
    public void A_begincast_and_its_cast_are_one_cast_that_began_and_finished()
    {
        var cast = Casts(new Casting(10_000, Boss, Smash) { CastMs = 2000, TargetId = 2 }).ShouldHaveSingleItem();

        cast.Time.Milliseconds.ShouldBe(10_000);
        cast.End!.Value.Milliseconds.ShouldBe(12_000);
        cast.InterruptedAt.ShouldBeNull();
        (cast.CasterId, cast.Caster, cast.ByBoss).ShouldBe((Boss, "Nalorakk", true));
        (cast.AbilityId, cast.Ability).ShouldBe((Smash, "Crushing Smash"));
        cast.Target.ShouldBe("Healer1");
    }

    [Fact]
    public void An_instant_cast_has_no_end_and_a_cast_on_nobody_no_target()
    {
        var cast = Casts(new Casting(10_000, Add, Smash)).ShouldHaveSingleItem();

        cast.End.ShouldBeNull();
        cast.Target.ShouldBe("");
        cast.ByBoss.ShouldBeFalse();
    }

    [Fact]
    public void An_interrupted_cast_ends_at_the_interrupt()
    {
        var cast = Casts(new Casting(10_000, Add, Mend) { CastMs = 2500, InterruptedAfterMs = 900 }).ShouldHaveSingleItem();

        cast.InterruptedAt!.Value.Milliseconds.ShouldBe(10_900);
        cast.End!.Value.Milliseconds.ShouldBe(10_900);
    }

    [Fact]
    public void A_cast_that_never_finished_and_nobody_interrupted_is_not_called_interrupted()
    {
        var cast = Casts(new Casting(10_000, Add, Mend) { CastMs = 2500, Unfinished = true }).ShouldHaveSingleItem();

        cast.InterruptedAt.ShouldBeNull();
        cast.End.ShouldBeNull();
    }

    [Fact]
    public void Copies_of_one_enemy_casting_at_once_are_told_apart()
    {
        var casts = Casts(
            new Casting(10_000, Add, Mend) { CastMs = 2500, Instance = 1 },
            new Casting(10_500, Add, Mend) { CastMs = 2500, Instance = 2, InterruptedAfterMs = 700 },
            new Casting(11_000, Add, Mend) { CastMs = 2500, Instance = 3 });

        casts.Select(cast => (cast.Time.Milliseconds, cast.End?.Milliseconds, cast.InterruptedAt?.Milliseconds))
            .ShouldBe([(10_000L, (long?)12_500L, (long?)null), (10_500L, 11_200L, 11_200L), (11_000L, 13_500L, null)]);
    }

    [Fact]
    public void A_cast_started_again_before_it_finished_is_two_casts()
    {
        var casts = Casts(
            new Casting(10_000, Add, Mend) { CastMs = 2500, Unfinished = true },
            new Casting(12_000, Add, Mend) { CastMs = 2500 });

        casts.Select(cast => (cast.Time.Milliseconds, cast.End?.Milliseconds)).ShouldBe([(10_000L, (long?)null), (12_000L, 14_500L)]);
    }

    [Fact]
    public void A_crowd_control_effect_in_the_interrupts_stream_is_no_interrupt()
    {
        var events = WarcraftLogsReportJson.EventsAnswer(null,
        [
            new System.Text.Json.Nodes.JsonObject { ["timestamp"] = 60_000 + 10_500, ["type"] = "applydebuff", ["sourceID"] = 1, ["targetID"] = Add, ["abilityGameID"] = 408 },
        ]);
        var report = new WarcraftLogsReportJson
        {
            Adds = [(Add, "Earthwhisper Tender")],
            Abilities = [(Mend, "Healing Breeze")],
            EnemyCasts = [new(10_000, Add, Mend) { CastMs = 2500, Unfinished = true }],
            Fights = [new(1)],
        };
        LogFile[] files =
        [
            new(WarcraftLogsLogParser.FightFileName, WarcraftLogsReportJson.Bytes(report.FightHeaderAnswer(1))),
            new(WarcraftLogsLogParser.AbilitiesFileName, WarcraftLogsReportJson.Bytes(report.AbilitiesAnswer())),
            new($"{WarcraftLogsLogParser.EnemyCastsFilePrefix}1", WarcraftLogsReportJson.Bytes(WarcraftLogsReportJson.EventsAnswer(null, report.EnemyCastEvents(report.Fights[0])))),
            new($"{WarcraftLogsLogParser.InterruptsFilePrefix}1", WarcraftLogsReportJson.Bytes(events)),
        ];

        var parsed = new WarcraftLogsLogParser().Parse(files).ShouldBeOfType<LogParseResult.Parsed>().Events;

        parsed.EnemyCasts.ShouldHaveSingleItem().InterruptedAt.ShouldBeNull();
    }
}
