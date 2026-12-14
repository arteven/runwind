using Runwind.Core.GameData;
using Runwind.Core.Replay;
using Runwind.Testing;
using Runwind.ViewModels.Replay;
using Shouldly;
using Casting = Runwind.Testing.WarcraftLogsReportJson.EnemyCasting;
using Enemy = Runwind.Testing.SampleMdt.Enemy;
using Spell = Runwind.Testing.SampleMdt.Spell;

namespace Runwind.ViewModels.Tests;

// What Mythic Dungeon Tools (MDT) adds to the Replay: the details of an Enemy ability in its tooltip, and a danger
// flag that counts only beside another. Run A's dungeon is Den of Nalorakk, map id 586.
public partial class ReplayTests
{
    private const int HealingBreeze = 1297696;

    // Run A with one trash cast and one boss cast, neither of which the Log promotes.
    private Task<ReplayViewModel> ReplayOfCataloguedCastsAsync() => ReplayOfRunAWithAsync(report => report with
    {
        Abilities = [.. report.Abilities, (HealingBreeze, "Healing Breeze"), (DiveCast, "Razor Dive"), (DiveDamage, "Razor Dive")],
        EnemyCasts = [new Casting(50_000, Tender, HealingBreeze)],
        Damage = [],
        Deaths = [],
    });

    // "Update game data" with MDT in reach, and the open Replay built again with it.
    private async Task DownloadMdtAsync(ReplayViewModel replay, params string[] dungeons)
    {
        _harness.MdtSource.Offline = null;
        _harness.MdtSource.Files = SampleMdt.Files(dungeons);
        await _harness.GameData.UpdateAsync(Cancel);
        await replay.LoadTask;
    }

    private static string Den(params Enemy[] enemies) => SampleMdt.Dungeon(SampleMdt.DenOfNalorakk, enemies);

    private string TooltipDetailAt(ReplayViewModel replay, double seconds) =>
        replay.HitTest(TimelineRow.Enemy, Plot(replay), Seconds(seconds)).ShouldNotBeNull().Detail;

    private async Task<string> DetailOfTheOnlyCastAsync(ReplayViewModel replay)
    {
        await ShowAllCastsAsync(replay);
        return TooltipDetailAt(replay, 50);
    }

    [Fact]
    public async Task An_Enemy_ability_s_tooltip_shows_MDT_s_interruptible_flags_and_casting_NPCs()
    {
        var replay = await ReplayOfCataloguedCastsAsync();

        await DownloadMdtAsync(replay, Den(
            new Enemy(241814, "Earthwhisper Tender", new Spell(HealingBreeze, "interruptible", "magic", "bleed")),
            new Enemy(245855, "Spirit of Hunger", new Spell(HealingBreeze))));

        (await DetailOfTheOnlyCastAsync(replay)).ShouldContain(
            "MDT: Interruptible · Magic · Bleed\nMDT casters: Earthwhisper Tender, Spirit of Hunger");
    }

    [Fact]
    public async Task Casting_NPCs_past_the_fourth_are_only_counted()
    {
        var replay = await ReplayOfCataloguedCastsAsync();

        await DownloadMdtAsync(replay, Den(
            [.. new[] { "Ash", "Birch", "Cedar", "Date", "Elm", "Fir" }.Select((name, index) => new Enemy(index + 1, name, new Spell(HealingBreeze)))]));

        (await DetailOfTheOnlyCastAsync(replay)).ShouldContain("MDT casters: Ash, Birch, Cedar, Date +2 more");
    }

    [Fact]
    public async Task An_ability_flagged_only_by_MDT_does_not_show_on_trash()
    {
        var replay = await ReplayOfCataloguedCastsAsync();

        await DownloadMdtAsync(replay, Den(new Enemy(241814, "Earthwhisper Tender", new Spell(HealingBreeze, "interruptible"))));

        replay.Enemies.Casts.ShouldBeEmpty();
        EnemyHeader(replay).Sublabel.ShouldBe("Needs game data");
        (await DetailOfTheOnlyCastAsync(replay)).ShouldNotContain("Dangerous:");
    }

    [Fact]
    public async Task Beside_another_source_MDT_is_listed_among_the_reasons()
    {
        var replay = await ReplayOfCataloguedCastsAsync();
        await DownloadDangersAsync(replay, SampleBossMods.Files(SampleBossMods.Trash(SampleBossMods.DenOfNalorakk, HealingBreeze)));

        await DownloadMdtAsync(replay, Den(new Enemy(241814, "Earthwhisper Tender", new Spell(HealingBreeze))));

        replay.Enemies.Casts.ShouldHaveSingleItem().Dangers.ShouldBe([DangerReason.BossMod, DangerReason.Mdt]);
        TooltipDetailAt(replay, 50).ShouldContain(
            "Dangerous: listed by BigWigs / LittleWigs\nDangerous: listed by Mythic Dungeon Tools\nMDT casters: Earthwhisper Tender");
    }

    [Fact]
    public async Task Any_rule_s_flag_that_only_corroborates_is_not_enough_on_its_own()
    {
        _harness.DangerRule.Flags.Add(new DangerFlag(HealingBreeze, DangerReason.BossTimeline) { OnlyCorroborates = true });

        var replay = await ReplayOfCataloguedCastsAsync();

        replay.Enemies.Casts.ShouldBeEmpty();
        (await DetailOfTheOnlyCastAsync(replay)).ShouldNotContain("Dangerous:");
    }

    [Fact]
    public async Task Details_MDT_gives_a_damage_id_show_on_the_casts_of_the_same_name()
    {
        var replay = await ReplayOfRunAWithAsync(report => report with
        {
            Abilities = [.. report.Abilities, (DiveCast, "Razor Dive"), (DiveDamage, "Razor Dive")],
            EnemyCasts = [new Casting(50_000, Tender, DiveCast)],
            Debuffs = [new(51_000, 2, Tender, DiveDamage, 4000)],
            Damage = [],
            Deaths = [],
        });

        await DownloadMdtAsync(replay, Den(new Enemy(241816, "Ridge Swooper", new Spell(DiveDamage, "bleed"))));

        (await DetailOfTheOnlyCastAsync(replay)).ShouldContain("MDT: Bleed\nMDT casters: Ridge Swooper");
    }

    [Fact]
    public async Task A_spell_two_dungeons_list_shows_the_casting_NPCs_of_the_Run_s_dungeon()
    {
        var replay = await ReplayOfCataloguedCastsAsync();

        await DownloadMdtAsync(
            replay,
            Den(new Enemy(241814, "Earthwhisper Tender", new Spell(HealingBreeze))),
            SampleMdt.Dungeon(584, new Enemy(1, "Lightbloom Keeper", new Spell(HealingBreeze, "interruptible"))));

        var detail = await DetailOfTheOnlyCastAsync(replay);
        detail.ShouldContain("MDT casters: Earthwhisper Tender");
        detail.ShouldNotContain("Lightbloom Keeper");
        detail.ShouldNotContain("Interruptible");
    }

    [Fact]
    public async Task A_copy_without_a_current_dungeon_s_map_id_is_rejected_and_the_old_copy_stays()
    {
        var replay = await ReplayOfCataloguedCastsAsync();
        await DownloadMdtAsync(replay, Den(new Enemy(241814, "Earthwhisper Tender", new Spell(HealingBreeze))));

        _harness.MdtSource.Version = "6.4.0";
        await DownloadMdtAsync(replay, SampleMdt.Dungeon(584, new Enemy(1, "Lightbloom Keeper", new Spell(HealingBreeze))));

        var line = _harness.GameDataView.Sources.Single(source => source.Name == "Mythic Dungeon Tools");
        line.Line.ShouldBe("Update failed: using the Dec 6 copy");
        line.TooltipDetail.ShouldNotBeNull().ShouldStartWith("The new copy failed its check: no enemy spells for dungeon map id 586.");
        line.SettingsVersion.ShouldBe("v6.3.35");
        (await DetailOfTheOnlyCastAsync(replay)).ShouldContain("MDT casters: Earthwhisper Tender");
    }

    [Fact]
    public async Task MDT_s_keys_that_Runwind_does_not_know_are_ignored()
    {
        var replay = await ReplayOfCataloguedCastsAsync();

        await DownloadMdtAsync(replay, Den(new Enemy(241814, "Earthwhisper Tender", new Spell(HealingBreeze, "interruptible", "hologram"))));

        (await DetailOfTheOnlyCastAsync(replay)).ShouldContain("MDT: Interruptible\nMDT casters: Earthwhisper Tender");
        _harness.GameData.Statuses.Single(status => status.Source == GameDataSourceId.Mdt).Problem.ShouldBeNull();
    }

    [Fact]
    public async Task A_debuff_flagged_only_by_MDT_is_not_on_the_Debuffs_row()
    {
        var replay = await ReplayOfRazorDiveAsync();

        await DownloadMdtAsync(replay, Den(new Enemy(241816, "Ridge Swooper", new Spell(DiveDamage))));

        DebuffNames(replay).ShouldNotContain("Razor Dive");
    }
}
