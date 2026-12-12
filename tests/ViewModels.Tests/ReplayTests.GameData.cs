using Runwind.Core.Replay;
using Runwind.Core.Time;
using Runwind.Testing;
using Runwind.ViewModels.Replay;
using Shouldly;
using Casting = Runwind.Testing.WarcraftLogsReportJson.EnemyCasting;

namespace Runwind.ViewModels.Tests;

// The Replay with game data: what the tooltips gain, what the Debuffs row adds, and the open Run built again when a
// download finishes. The data is SampleGameData's, about the spells of Run A.
public partial class ReplayTests
{
    // "Update game data" finds the source in reach, and the open Replay is built again with what came.
    private async Task DownloadGameDataAsync(ReplayViewModel replay)
    {
        _harness.GameDataSource.Offline = null;
        _harness.GameDataSource.Files = SampleGameData.Db2();
        await _harness.GameData.UpdateAsync(Cancel);
        await replay.LoadTask;
    }

    private async Task<ReplayViewModel> ReplayWithGameDataAsync()
    {
        var replay = await ReplayOfRunAAsync();
        await DownloadGameDataAsync(replay);
        return replay;
    }

    private static MarkTooltip PressTip(ReplayViewModel replay, TimelineRow row, double seconds) =>
        replay.HitTest(row, Plot(replay), Seconds(seconds), HealerLane).ShouldNotBeNull();

    [Fact]
    public async Task With_no_game_data_no_tooltip_says_what_an_ability_does()
    {
        var replay = await ReplayOfRunAAsync();

        var tip = PressTip(replay, TimelineRow.Casts, 40);

        tip.Description.ShouldBeNull();
        tip.Detail.ShouldBe("0:31.0 · 2 presses\nHealer1 → Tank1");
        replay.Model.ShouldNotBeNull().Spells.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_finished_download_builds_the_open_Run_again_and_keeps_the_playhead_and_the_view()
    {
        var replay = await ReplayOfRunAAsync();
        replay.SeekTo(KeyStartPlus(600));
        replay.ZoomInCommand.Execute(null);
        var (model, position, start, span) = (replay.Model, replay.Position, replay.ViewStart, replay.ViewSpan);

        await DownloadGameDataAsync(replay);

        replay.Model.ShouldNotBeSameAs(model);
        replay.Model.ShouldNotBeNull().Spells.ShouldNotBeEmpty();
        replay.Position.ShouldBe(position);
        replay.ViewStart.ShouldBe(start);
        replay.ViewSpan.ShouldBe(span);
        replay.ErrorMessage.ShouldBeNull();
        replay.RebuildError.ShouldBeNull();
    }

    [Fact]
    public async Task A_rebuild_for_game_data_leaves_the_video_and_its_Sync_alone()
    {
        var replay = await ReplayWithAsync(HealerTwitch);
        replay.SeekTo(KeyStartPlus(300));
        var video = Player.Position;

        await DownloadGameDataAsync(replay);

        Player.Position.ShouldBe(video);
        replay.Position.ShouldBe(KeyStartPlus(300));
        replay.SyncStatus.ShouldNotBeNull().State.ShouldBe(SyncState.Estimated);
        _harness.Resolver.Resolved.Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_press_s_tooltip_gains_what_the_ability_does_its_cooldown_and_its_cast_time()
    {
        var replay = await ReplayWithGameDataAsync();

        var riptide = PressTip(replay, TimelineRow.Casts, 40);

        riptide.Detail.ShouldBe("0:31.0 · 2 presses\nHealer1 → Tank1\nCooldown 6 s · 2 charges");
        riptide.Description.ShouldBe("Restorative waters wash over a friendly target, healing them for X over 18 sec.");
        PressTip(replay, TimelineRow.DispelsAndInterrupts, 425).Detail.ShouldEndWith("\nCooldown 12 s");
    }

    [Fact]
    public async Task A_press_the_Log_timed_says_only_the_Log_s_cast_time()
    {
        var replay = await ReplayWithGameDataAsync();
        var wave = Presses(replay, TimelineRow.Casts).First(press => press.Ability == "Healing Wave");

        var tip = replay.HitTest(TimelineRow.Casts, Plot(replay), wave.Time, HealerLane).ShouldNotBeNull();

        tip.Detail.ShouldBe($"{ReplayTime.Clock(wave.Time)} · 1.8 s cast\nHealer1 → Tank1");
        tip.Description.ShouldBe("An efficient wave of healing energy that restores X of a friendly target's health.");
    }

    [Fact]
    public async Task An_enemy_cast_s_tooltip_gains_what_it_does_and_its_cast_time_and_no_amount_that_could_be_wrong()
    {
        var replay = await ReplayOfRunAWithAsync(report => report with { EnemyCasts = [new Casting(489_000, 40, SampleGameData.Smash) { CastMs = 2000, TargetId = 2 }] });
        await DownloadGameDataAsync(replay);

        var tip = replay.HitTest(TimelineRow.Enemy, Plot(replay), Seconds(490)).ShouldNotBeNull();

        tip.Title.ShouldBe("Crushing Smash");
        tip.Detail.ShouldEndWith("\nCast 2 s");
        tip.Description.ShouldBe("Slams the ground in front of the caster, inflicting X Physical damage and reducing movement speed by 30% for 6 sec.");
    }

    [Fact]
    public async Task A_death_s_tooltip_says_what_the_killing_ability_does()
    {
        var replay = await ReplayWithGameDataAsync();
        var death = replay.Party.Lanes[HealerLane].Events.OfType<PartyEvent.Death>().First();

        var tip = replay.HitTest(TimelineRow.Lane, Plot(replay), death.Time, HealerLane).ShouldNotBeNull();

        tip.Description.ShouldNotBeNull().ShouldStartWith("Slams the ground");
    }

    [Fact]
    public async Task The_Debuffs_row_adds_the_debuffs_that_can_be_dispelled()
    {
        var replay = await ReplayWithGameDataAsync();

        replay.Party.Debuffs(HealerLane, LogTime.Zero, EndOf(replay)).Select(debuff => debuff.Debuff.Ability).Distinct().Order()
            .ShouldBe(["Savage Rend", "Toxic Spores"]);
        var help = TipOf(replay, TimelineRow.Debuffs);
        help.Title.ShouldBe("Dispellable debuffs, and debuffs from Dangerous abilities");
        help.Detail.ShouldNotContain("game data");
    }

    [Fact]
    public async Task A_dispellable_debuff_s_tooltip_says_its_type_and_what_it_does()
    {
        var replay = await ReplayWithGameDataAsync();

        var tip = replay.HitTest(TimelineRow.Debuffs, Plot(replay), Seconds(655), HealerLane).ShouldNotBeNull();

        tip.Title.ShouldBe("Toxic Spores");
        tip.Detail.ShouldBe($"{ReplayTime.Clock(Seconds(652))} · 9.0 s\nEarthwhisper Tender → Healer1\nPoison\nDispelled by Healer1");
        tip.Description.ShouldBe("Inflicting X Nature damage every 2 sec.");
    }

    [Fact]
    public async Task The_tables_alone_leave_the_cooldown_rows_and_the_Enemy_row_waiting_for_their_own_game_data()
    {
        var replay = await ReplayWithGameDataAsync();

        RowsOf(replay, HealerLane).Select(row => row.Note).ShouldBe(["Needs game data", "Needs game data", "Needs game data", "", "", "", ""]);
        replay.Layout.Of(TimelineRow.Enemy).Sublabel.ShouldBe("Needs game data");
    }
}
