using Runwind.Core.Replay;
using Runwind.Testing;
using Runwind.ViewModels.Replay;
using Shouldly;
using Casting = Runwind.Testing.WarcraftLogsReportJson.EnemyCasting;
using Debuffing = Runwind.Testing.WarcraftLogsReportJson.Debuffing;
using Hit = Runwind.Testing.WarcraftLogsReportJson.DamageTaken;

namespace Runwind.ViewModels.Tests;

// What the sources that flag Dangerous abilities add to the Replay: the boss mods, the Encounter Journal and the boss
// timeline. The casts are on trash (Pull 1 and on) unless a test says otherwise, where only a Dangerous ability shows.
public partial class ReplayTests
{
    private const int DiveCast = 1238440;
    private const int DiveDamage = 1238439;
    private const int Tender = 44;

    // Run A with Razor Dive: cast on trash under one id, its bleed on the healer under another, as the game does it.
    private Task<ReplayViewModel> ReplayOfRazorDiveAsync() => ReplayOfRunAWithAsync(report => report with
    {
        Abilities = [.. report.Abilities, (DiveCast, "Razor Dive"), (DiveDamage, "Razor Dive")],
        EnemyCasts = [new Casting(50_000, Tender, DiveCast), new Casting(360_000, Tender, DiveCast)],
        Debuffs = [new Debuffing(51_000, 2, Tender, DiveDamage, 4000)],
        Damage = [],
        Deaths = [],
    });

    // "Update game data" with the boss mods and the game's tables in reach, and the open Replay built again with them.
    private async Task DownloadDangersAsync(
        ReplayViewModel replay,
        IReadOnlyDictionary<string, string>? modules = null,
        IReadOnlyDictionary<string, string>? tables = null)
    {
        if (modules is not null)
        {
            _harness.BossModsSource.Offline = null;
            _harness.BossModsSource.Files = modules;
        }

        if (tables is not null)
        {
            _harness.GameDataSource.Offline = null;
            _harness.GameDataSource.Files = tables;
        }

        await _harness.GameData.UpdateAsync(Cancel);
        await replay.LoadTask;
    }

    private static IReadOnlyDictionary<string, string> DiveWarning() =>
        SampleBossMods.Files(SampleBossMods.Trash(SampleBossMods.DenOfNalorakk, DiveDamage));

    private static IEnumerable<(int Id, DangerReason[] Why)> Shown(ReplayViewModel replay) =>
        replay.Enemies.Casts.Select(cast => (cast.AbilityId, cast.Dangers.ToArray()));

    [Fact]
    public async Task A_boss_mod_s_damage_id_flags_the_trash_casts_of_the_same_name()
    {
        var replay = await ReplayOfRazorDiveAsync();
        replay.Enemies.Casts.ShouldBeEmpty();

        await DownloadDangersAsync(replay, DiveWarning());

        replay.Enemies.Casts.Select(cast => cast.AbilityId).ShouldBe([DiveCast, DiveCast]);
        replay.Enemies.Casts.ShouldAllBe(cast => cast.Dangers.SequenceEqual(new[] { DangerReason.BossMod }));
    }

    [Fact]
    public async Task A_module_of_another_zone_and_another_encounter_flags_nothing()
    {
        var replay = await ReplayOfRazorDiveAsync();

        await DownloadDangersAsync(replay, SampleBossMods.Files(SampleBossMods.Trash(1762, DiveDamage), SampleBossMods.Boss(1762, 2139, DiveCast)));

        replay.Enemies.Casts.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_boss_module_is_matched_by_its_encounter_and_its_options_show_the_boss_s_adds()
    {
        var replay = await ReplayOfRunAWithAsync(report => report with { EnemyCasts = [new Casting(560_000, Tender, 9301)], Abilities = [.. report.Abilities, (9301, "Frost Bolt")] });

        // Run A's first boss Pull is encounter 2001; the module's zone is another.
        await DownloadDangersAsync(replay, SampleBossMods.Files(SampleBossMods.Boss(1, 2001, 9301)));

        replay.Enemies.Casts.ShouldHaveSingleItem().Dangers.ShouldBe([DangerReason.BossMod]);
    }

    [Theory]
    [InlineData(16, DangerReason.JournalDeadly)]
    [InlineData(32, DangerReason.JournalImportant)]
    [InlineData(4, DangerReason.JournalHealer)]
    public async Task A_spell_the_Encounter_Journal_flags_in_an_encounter_of_the_Run_is_dangerous(int iconFlags, DangerReason reason)
    {
        var replay = await ReplayOfRazorDiveAsync();

        await DownloadDangersAsync(replay, tables: SampleGameData.Db2(journal: [(2001, DiveDamage, iconFlags)]));

        Shown(replay).Select(cast => cast.Why).ShouldBe([[reason], [reason]]);
    }

    [Theory]
    [InlineData(2001, 1)] // Tank
    [InlineData(2001, 64)] // Interruptible
    [InlineData(9999, 16)] // an encounter the Run has no Pull of
    public async Task A_journal_flag_that_is_no_warning_or_of_another_encounter_flags_nothing(int encounter, int iconFlags)
    {
        var replay = await ReplayOfRazorDiveAsync();

        await DownloadDangersAsync(replay, tables: SampleGameData.Db2(journal: [(encounter, DiveDamage, iconFlags)]));

        replay.Enemies.Casts.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_High_row_of_the_boss_timeline_makes_its_spell_dangerous()
    {
        var replay = await ReplayOfRazorDiveAsync();

        await DownloadDangersAsync(replay, tables: SampleGameData.Db2(timeline: [(DiveCast, 2, 2001)]));

        Shown(replay).Select(cast => cast.Why).ShouldBe([[DangerReason.BossTimeline], [DangerReason.BossTimeline]]);
    }

    [Theory]
    [InlineData(1, 2001)] // Medium
    [InlineData(0, 2001)] // Low
    [InlineData(2, 0)] // High, but tied to no encounter
    public async Task A_row_of_the_boss_timeline_below_High_or_tied_to_no_encounter_flags_nothing(int severity, int encounter)
    {
        var replay = await ReplayOfRazorDiveAsync();

        await DownloadDangersAsync(replay, tables: SampleGameData.Db2(timeline: [(DiveCast, severity, encounter)]));

        replay.Enemies.Casts.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_Dangerous_ability_s_tooltip_lists_every_reason_that_applies()
    {
        var replay = await ReplayOfRunAWithAsync(report => report with
        {
            Abilities = [.. report.Abilities, (DiveCast, "Razor Dive"), (DiveDamage, "Razor Dive")],
            EnemyCasts = [new Casting(50_000, Tender, DiveCast)],
            Damage = [new Hit(61_000, 2, Tender, DiveDamage, HitPoints: 0)],
            Deaths = [new(61_000, 2, Tender, DiveDamage)],
        });

        await DownloadDangersAsync(
            replay,
            DiveWarning(),
            SampleGameData.Db2(journal: [(2001, DiveDamage, 16 | 32 | 4)], timeline: [(DiveCast, 2, 2001)]));
        var tip = replay.HitTest(TimelineRow.Enemy, Plot(replay), Seconds(50)).ShouldNotBeNull();

        tip.Detail.ShouldContain(
            "Dangerous: killing blow in this Run\n"
            + "Dangerous: listed by BigWigs / LittleWigs\n"
            + "Dangerous: Deadly in the Encounter Journal\n"
            + "Dangerous: Important in the Encounter Journal\n"
            + "Dangerous: flagged for healers in the Encounter Journal\n"
            + "Dangerous: High severity on the boss timeline");
    }

    // Debuffs

    [Fact]
    public async Task The_Debuffs_row_adds_the_debuffs_of_Dangerous_abilities()
    {
        var replay = await ReplayOfRazorDiveAsync();
        DebuffNames(replay).ShouldNotContain("Razor Dive");

        await DownloadDangersAsync(replay, DiveWarning());

        DebuffNames(replay).ShouldContain("Razor Dive");
    }

    [Fact]
    public async Task A_debuff_left_by_a_cast_that_is_flagged_by_its_own_id_is_on_the_Debuffs_row_too()
    {
        var replay = await ReplayOfRazorDiveAsync();

        await DownloadDangersAsync(replay, SampleBossMods.Files(SampleBossMods.Boss(SampleBossMods.DenOfNalorakk, 2001, DiveCast)));

        DebuffNames(replay).ShouldContain("Razor Dive");
        replay.Party.Debuffs(HealerLane).Single(debuff => debuff.Debuff.Ability == "Razor Dive").Dangers.ShouldBe([DangerReason.BossMod]);
    }

    private static string[] DebuffNames(ReplayViewModel replay) => [.. replay.Party.Debuffs(HealerLane).Select(debuff => debuff.Debuff.Ability).Distinct()];

    // Sources

    [Fact]
    public async Task The_Enemy_row_says_Dangerous_only_once_a_source_flags_abilities()
    {
        var replay = await ReplayOfRazorDiveAsync();
        EnemyHeader(replay).Sublabel.ShouldBe("Needs game data");

        await DownloadDangersAsync(replay, DiveWarning());

        EnemyHeader(replay).Sublabel.ShouldBe("Dangerous only");
    }

    [Fact]
    public async Task Each_source_flags_on_its_own_when_the_other_is_out_of_reach()
    {
        var replay = await ReplayOfRazorDiveAsync();

        await DownloadDangersAsync(replay, tables: SampleGameData.Db2(timeline: [(DiveCast, 2, 2001)]));

        _harness.GameData.Statuses.Single(status => status.Source == Runwind.Core.GameData.GameDataSourceId.BossMods).Problem.ShouldNotBeNull();
        replay.Enemies.Casts.Length.ShouldBe(2);
    }

    [Fact]
    public async Task A_boss_mod_download_that_fails_its_check_keeps_the_last_good_copy_while_the_other_sources_update()
    {
        var replay = await ReplayOfRazorDiveAsync();
        await DownloadDangersAsync(replay, DiveWarning());

        _harness.BossModsSource.Version = "v431 / v12.1.32";
        await DownloadDangersAsync(
            replay,
            new Dictionary<string, string> { ["LittleWigs/LittleWigs/Core.lua"] = "local nothing = true" },
            SampleGameData.Db2(timeline: [(DiveCast, 2, 2001)]));

        var statuses = _harness.GameDataView.Sources.ToDictionary(source => source.Name);
        statuses["BigWigs + LittleWigs"].Line.ShouldBe("Update failed: using the Dec 6 copy");
        statuses["BigWigs + LittleWigs"].TooltipDetail.ShouldNotBeNull().ShouldStartWith("The new copy failed its check: no modules.");
        statuses["BigWigs + LittleWigs"].SettingsVersion.ShouldBe("v430.1 / v12.1.31");
        statuses["DB2 (wago.tools)"].Line.ShouldBeNull();
        replay.Enemies.Casts.Where(cast => cast.Ability == "Razor Dive").Count().ShouldBe(2);
        replay.Enemies.Casts.ShouldContain(cast => cast.Dangers.Contains(DangerReason.BossTimeline));
    }

    [Fact]
    public async Task The_Debuffs_row_header_says_what_makes_an_ability_Dangerous_with_and_without_the_flags()
    {
        var replay = await ReplayOfRazorDiveAsync();
        DebuffsTip(replay).Detail.ShouldStartWith("Dangerous: it killed or nearly killed someone in this Run");

        await DownloadDangersAsync(replay, DiveWarning());

        DebuffsTip(replay).Detail.ShouldStartWith("Dangerous: flagged by boss mods or the game, or it killed or nearly killed someone in this Run");
    }

    private static MarkTooltip DebuffsTip(ReplayViewModel replay) => replay.Layout.Of(TimelineRow.Debuffs, HealerLane).Tip.ShouldNotBeNull();
}
