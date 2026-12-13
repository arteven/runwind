using Runwind.Core.Replay;
using Runwind.Core.Time;
using Runwind.Testing;
using Runwind.ViewModels.Replay;
using Shouldly;

namespace Runwind.ViewModels.Tests;

// The healer's lane expanded into its rows: what each row holds, how presses are drawn once and collapsed, and what
// the marks and row headers say. What the party presses in Run A is SampleLogs'.
public partial class ReplayTests
{
    private static readonly TimelineRow[] HealerRows =
    [
        TimelineRow.HealingCooldowns, TimelineRow.Defensives, TimelineRow.Externals, TimelineRow.DispelsAndInterrupts,
        TimelineRow.Debuffs, TimelineRow.Casts, TimelineRow.Mana,
    ];

    private static readonly TimeSpan MarkSlack = TimeSpan.FromMilliseconds(100);

    private static LogTime EndOf(ReplayViewModel replay) => replay.Model.ShouldNotBeNull().End;

    private static IReadOnlyList<PlayerPress> Presses(ReplayViewModel replay, TimelineRow row, int lane = HealerLane) =>
        replay.Party.Presses(lane, row, LogTime.Zero, EndOf(replay));

    // The rows under one lane's header.
    private static TimelineRowLayout[] RowsOf(ReplayViewModel replay, int lane) =>
        [.. replay.Layout.Rows.Where(row => row.Lane == lane && HealerRows.Contains(row.Row))];

    [Fact]
    public async Task The_healer_s_lane_opens_expanded_into_its_rows_and_no_other_lane_does()
    {
        var replay = await ReplayOfRunAAsync();

        replay.Layout.Rows.SkipWhile(row => row.Row != TimelineRow.Lane).Select(row => (row.Row, row.Lane)).ShouldBe(
        [
            (TimelineRow.Lane, TankLane),
            (TimelineRow.Lane, HealerLane),
            .. HealerRows.Select(row => (row, HealerLane)),
            (TimelineRow.Lane, 2),
            (TimelineRow.Lane, 3),
            (TimelineRow.Lane, 4),
        ]);
        RowsOf(replay, HealerLane).Select(row => row.Label).ShouldBe(
            ["Healing & raid CDs", "Defensives", "Externals ↙ ↗", "Dispels & interrupts", "Debuffs", "Casts", "Mana"]);
        replay.Layout.Rows.Where(row => row.Row == TimelineRow.Lane).Select(row => (row.CanExpand, row.IsExpanded))
            .ShouldBe([(false, false), (true, true), (false, false), (false, false), (false, false)]);
    }

    [Fact]
    public async Task The_category_rows_read_Needs_game_data_and_hold_nothing_and_the_others_show_the_Log()
    {
        var replay = await ReplayOfRunAAsync();

        RowsOf(replay, HealerLane).Select(row => row.Note).ShouldBe(
            ["Needs game data", "Needs game data", "Needs game data", "", "", "", ""]);
        Presses(replay, TimelineRow.HealingCooldowns).ShouldBeEmpty();
        Presses(replay, TimelineRow.Defensives).ShouldBeEmpty();
        Presses(replay, TimelineRow.Externals).ShouldBeEmpty();
        Presses(replay, TimelineRow.DispelsAndInterrupts).ShouldNotBeEmpty();
        Presses(replay, TimelineRow.Casts).ShouldNotBeEmpty();
    }

    [Fact]
    public async Task The_lane_header_collapses_the_lane_and_expands_it_again()
    {
        var replay = await ReplayOfRunAAsync();
        var expanded = replay.Layout.Height;

        replay.ToggleLaneCommand.Execute(HealerLane);

        RowsOf(replay, HealerLane).ShouldBeEmpty();
        replay.Layout.Of(TimelineRow.Lane, HealerLane).IsExpanded.ShouldBeFalse();
        replay.Layout.Height.ShouldBeLessThan(expanded);

        replay.ToggleLaneCommand.Execute(HealerLane);

        RowsOf(replay, HealerLane).Length.ShouldBe(HealerRows.Length);
        replay.Layout.Height.ShouldBe(expanded);
    }

    [Fact]
    public async Task A_lane_with_no_rows_to_show_does_not_expand()
    {
        var replay = await ReplayOfRunAAsync();

        replay.ToggleLaneCommand.Execute(TankLane);

        RowsOf(replay, TankLane).ShouldBeEmpty();
        RowsOf(replay, HealerLane).Length.ShouldBe(HealerRows.Length);
    }

    [Fact]
    public async Task A_collapsed_lane_stays_collapsed_when_the_Run_is_built_again()
    {
        var replay = await ReplayOfRunAAsync();
        replay.ToggleLaneCommand.Execute(HealerLane);

        await ChooseNearDeathAtAsync(replay, 5);

        RowsOf(replay, HealerLane).ShouldBeEmpty();
    }

    // Drawing rules

    [Fact]
    public async Task Every_press_is_on_one_row_of_the_lane()
    {
        var replay = await ReplayOfRunAAsync();

        var drawn = HealerRows.SelectMany(row => Presses(replay, row)).ToList();

        drawn.Count.ShouldBe(replay.Party.Lanes[HealerLane].Presses.Length);
        drawn.Distinct().Count().ShouldBe(drawn.Count);
    }

    [Fact]
    public async Task Interrupts_and_dispels_are_on_their_own_row_and_not_among_the_casts()
    {
        var replay = await ReplayOfRunAAsync();

        var casts = Presses(replay, TimelineRow.Casts).Select(press => press.Ability).Distinct().Order().ToList();
        var counters = Presses(replay, TimelineRow.DispelsAndInterrupts).Select(press => press.Ability).Distinct().Order().ToList();

        casts.ShouldBe(["Chain Heal", "Chain Lightning", "Flame Shock", "Healing Stream Totem", "Healing Wave", "Riptide", "Spirit Link Totem"]);
        counters.ShouldBe(["Poison Cleansing Totem", "Purify Spirit", "Wind Shear"]);
    }

    [Fact]
    public async Task A_totem_is_one_mark_however_often_it_pulses()
    {
        var replay = await ReplayOfRunAAsync();

        // Dropped at 10:59, it cleanses at once and twice more, the last 5 s later.
        var totem = HealerRows.SelectMany(row => Presses(replay, row))
            .Where(press => press.Ability.StartsWith("Poison Cleansing", StringComparison.Ordinal))
            .ShouldHaveSingleItem();

        (totem.Time, totem.Ability, totem.Casts, totem.Dispelled.Length).ShouldBe((Seconds(659), "Poison Cleansing Totem", 1, 3));
    }

    [Fact]
    public async Task Presses_of_one_ability_within_a_second_and_a_half_are_one_mark()
    {
        var replay = await ReplayOfRunAAsync();

        // Riptide at 40 s and again 0.8 s later.
        var riptide = Presses(replay, TimelineRow.Casts).Where(press => press.Ability == "Riptide" && press.Time < Seconds(45)).ShouldHaveSingleItem();

        riptide.Time.ShouldBe(Seconds(40));
        riptide.Casts.ShouldBe(2);
        replay.HitTest(TimelineRow.Casts, Plot(replay), Seconds(40), HealerLane).ShouldNotBeNull().Detail.ShouldBe("0:31.0 · 2 presses\nHealer1 → Tank1");
    }

    // Mana

    [Fact]
    public async Task Only_a_player_who_uses_mana_has_it_and_a_tank_who_shifted_once_or_a_DPS_on_energy_does_not()
    {
        var replay = await ReplayOfRunAAsync();

        var lanes = replay.Model.ShouldNotBeNull().Party.ToDictionary(lane => lane.Member.Name);

        lanes["Healer1"].Mana.ShouldNotBeEmpty();
        lanes["Tank1"].Presses.ShouldNotBeEmpty();
        lanes["Tank1"].Mana.ShouldBeEmpty();
        lanes["Dps1"].Presses.ShouldNotBeEmpty();
        lanes["Dps1"].Mana.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_mana_row_tells_the_mana_at_the_time_pointed_at()
    {
        var replay = await ReplayOfRunAAsync();

        var tip = replay.HitTest(TimelineRow.Mana, Plot(replay), Seconds(42.5), HealerLane).ShouldNotBeNull();

        tip.ShouldBe(new MarkTooltip("Mana 98%", "0:33.5"));
        replay.HitTest(TimelineRow.Mana, Plot(replay), Seconds(10), HealerLane).ShouldBeNull();
    }

    // Debuffs

    [Fact]
    public async Task The_Debuffs_row_holds_only_debuffs_from_abilities_the_Log_promotes()
    {
        var replay = await ReplayOfRunAAsync();

        var shown = replay.Party.Debuffs(HealerLane, LogTime.Zero, EndOf(replay));

        shown.ShouldNotBeEmpty();
        shown.Select(debuff => debuff.Debuff.Ability).Distinct().ShouldBe(["Savage Rend"]);
    }

    [Fact]
    public async Task A_debuff_s_tooltip_says_from_whom_how_long_and_why_it_is_dangerous()
    {
        var replay = await ReplayOfRunAAsync();
        var debuff = replay.Party.Debuffs(HealerLane, LogTime.Zero, EndOf(replay))[0].Debuff;

        var tip = replay.HitTest(TimelineRow.Debuffs, Plot(replay), debuff.Start + TimeSpan.FromSeconds(3), HealerLane).ShouldNotBeNull();

        tip.Title.ShouldBe("Savage Rend");
        tip.Detail.ShouldBe($"{ReplayTime.Clock(debuff.Start)} · 5.0 s\nTerritorial Matriarch → Healer1\nDangerous: caused a Near-death in this Run");
    }

    // Interrupts and dispels

    [Fact]
    public async Task An_interrupt_s_tooltip_says_what_was_interrupted_on_which_enemy()
    {
        var replay = await ReplayOfRunAAsync();
        var interrupt = Presses(replay, TimelineRow.DispelsAndInterrupts).First(press => press.Interrupted.Length > 0);

        var tip = replay.HitTest(TimelineRow.DispelsAndInterrupts, Plot(replay), interrupt.Time, HealerLane).ShouldNotBeNull();

        tip.Title.ShouldBe("Wind Shear");
        tip.Detail.ShouldBe($"{ReplayTime.Clock(interrupt.Time)}\nHealer1 → Earthwhisper Tender\nInterrupted Healing Breeze on Earthwhisper Tender");
    }

    [Fact]
    public async Task An_interrupt_that_stopped_nothing_stays_on_the_row_and_says_so()
    {
        var replay = await ReplayOfRunAAsync();

        var tip = replay.HitTest(TimelineRow.DispelsAndInterrupts, Plot(replay), Seconds(425), HealerLane).ShouldNotBeNull();

        tip.Detail.ShouldBe("6:56.0\nHealer1 → Earthwhisper Tender\nInterrupted nothing");
    }

    [Fact]
    public async Task A_dispel_s_tooltip_says_what_was_removed_from_whom()
    {
        var replay = await ReplayOfRunAAsync();

        var own = replay.HitTest(TimelineRow.DispelsAndInterrupts, Plot(replay), Seconds(440), HealerLane).ShouldNotBeNull();
        var totem = replay.HitTest(TimelineRow.DispelsAndInterrupts, Plot(replay), Seconds(659), HealerLane).ShouldNotBeNull();

        own.ShouldBe(new MarkTooltip("Purify Spirit", "7:11.0\nHealer1 → Tank1\nRemoved Hex of Frailty from Tank1"));
        totem.ShouldBe(new MarkTooltip("Poison Cleansing Totem", "10:50.0\nRemoved Toxic Spores from Healer1"));
    }

    // Row headers

    [Fact]
    public async Task Every_row_header_says_what_the_row_holds_and_what_filters_it()
    {
        var replay = await ReplayOfRunAAsync();

        replay.Layout.Rows.Where(row => row.Row != TimelineRow.Axis).ShouldAllBe(row => row.Tip != null && row.Tip.Title.Length > 0 && row.Tip.Detail.Length > 0);
        TipOf(replay, TimelineRow.Casts).ShouldBe(new MarkTooltip("Casts not drawn in another row of this lane", "Presses of one ability within 1.5 s are one mark"));
        TipOf(replay, TimelineRow.Debuffs).Title.ShouldContain("Dangerous abilities");
        TipOf(replay, TimelineRow.DispelsAndInterrupts).Detail.ShouldContain("removed something");
        TipOf(replay, TimelineRow.HealingCooldowns).Detail.ShouldContain("game data");
        replay.Layout.Of(TimelineRow.Lane, HealerLane).Tip.ShouldNotBeNull().Detail.ShouldContain("10%");
    }

    [Fact]
    public async Task A_row_header_of_a_player_the_Log_does_not_name_says_that_too_and_the_rows_read_Unknown()
    {
        _harness.KnowLogOf(RunA, playerNames: false);

        var replay = await ReplayOfRunAAsync();

        replay.Layout.Of(TimelineRow.Lane, HealerLane).Tip.ShouldNotBeNull().Title.ShouldBe("Log saved without player names");
        RowsOf(replay, HealerLane).Select(row => row.Label).ShouldBe(
            ["Healing & raid CDs", "Defensives", "Externals ↙ ↗", "Dispels & interrupts", "Debuffs", "Casts"]);
        RowsOf(replay, HealerLane).Select(row => row.Note).ShouldBe(
            ["Needs game data", "Needs game data", "Needs game data", "Unknown", "Unknown", "Unknown"]);
    }

    private static MarkTooltip TipOf(ReplayViewModel replay, TimelineRow row) => replay.Layout.Of(row, HealerLane).Tip.ShouldNotBeNull();
}
