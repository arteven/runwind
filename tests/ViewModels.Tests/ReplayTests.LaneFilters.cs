using Runwind.Core.Runs;
using Runwind.Core.Settings;
using Runwind.Testing;
using Runwind.ViewModels.Replay;
using Shouldly;

namespace Runwind.ViewModels.Tests;

// What the lanes leave off, by role: the row chooser, hiding one row, and the Casts row's categories. Healer1 casts
// Riptide, Healing Wave, Chain Lightning, Healing Stream Totem, Chain Heal and Flame Shock in every Pull: Riptide,
// Healing Wave and Chain Heal on a party member, Chain Lightning and Flame Shock on the boss, the totem on nobody.
public partial class ReplayTests
{
    private const int Matriarch = 40;
    private const int TankActor = 1;
    private const int HealerActor = 2;
    private const int Dps1Actor = 3;
    private const int ChainLightning = 188443;
    private const int Bloodlust = 2825;
    private const int CapacitorTotem = 192058;

    private static readonly string[] OnPartyCasts = ["Chain Heal", "Healing Wave", "Riptide"];
    private static readonly string[] OtherCasts = ["Chain Lightning", "Flame Shock"];

    private static string[] PressedOn(ReplayViewModel replay, TimelineRow row, int lane = HealerLane) =>
        [.. Presses(replay, row, lane).Select(press => press.Ability).Distinct().Order(StringComparer.Ordinal)];

    private static LaneMenuChoice Choice(LaneMenu menu, string label) => menu.Choices.Single(choice => choice.Label == label);

    private async Task ChooseAsync(ReplayViewModel replay, LaneMenu menu, string label)
    {
        Choice(menu, label).ToggleCommand.Execute(null);
        await replay.SaveTask;
    }

    private async Task HideRowAsync(ReplayViewModel replay, TimelineRow row, int lane = HealerLane)
    {
        replay.HideRowCommand.Execute(replay.Layout.Of(row, lane));
        await replay.SaveTask;
    }

    private static async Task ResetMenuAsync(ReplayViewModel replay, LaneMenu menu)
    {
        menu.ResetCommand.Execute(null);
        await replay.SaveTask;
    }

    private static bool HasRow(ReplayViewModel replay, TimelineRow row, int lane = HealerLane) =>
        replay.Layout.Rows.Any(layout => layout.Row == row && layout.Lane == lane);

    // The app reads the view settings as it starts.
    private async Task<ReplayViewModel> ReopenWithSavedViewSettingsAsync()
    {
        var library = _harness.Restart();
        await _harness.ViewSettings.LoadAsync(Cancel);
        await library.LoadAsync(Cancel);
        var reopened = _harness.Replays.Create(library.Runs.Single().Run);
        reopened.StartLoading();
        await reopened.LoadTask;
        return reopened;
    }

    // The Casts row's categories

    [Fact]
    public async Task By_default_the_Casts_row_leaves_out_offensive_casts_and_uncategorised_ones_never_on_the_party()
    {
        var replay = await ReplayWithOmniCdAsync();

        PressedOn(replay, TimelineRow.Casts).ShouldBe(OnPartyCasts);
        replay.Layout.Of(TimelineRow.Casts, HealerLane).Help.ShouldBe(
            new MarkTooltip("Casts not drawn in another row of this lane", "Hidden: Offensive, Uncategorised · other"));
    }

    [Fact]
    public async Task With_every_category_on_the_Casts_header_names_none()
    {
        var replay = await ReplayWithOmniCdAsync();
        var menu = replay.CastMenuOf(HealerLane);

        await ChooseAsync(replay, menu, "Offensive");
        await ChooseAsync(replay, menu, "Uncategorised · other");

        PressedOn(replay, TimelineRow.Casts).ShouldBe([.. OtherCasts.Concat(OnPartyCasts).Order(StringComparer.Ordinal)]);
        replay.Layout.Of(TimelineRow.Casts, HealerLane).Help.ShouldBe(new MarkTooltip("Casts not drawn in another row of this lane", ""));
    }

    [Fact]
    public async Task A_spell_cast_on_a_party_member_once_in_the_Run_is_on_party_at_every_cast()
    {
        // One Chain Lightning on the tank, by another player: every one of Healer1's counts as on party.
        var replay = await ReplayOfRunAWithAsync(run => run with
        {
            PlayerCasts = [.. run.PlayerCasts, new(50_000, Dps1Actor, ChainLightning) { TargetId = TankActor }],
        });

        var casts = Presses(replay, TimelineRow.Casts);

        PressedOn(replay, TimelineRow.Casts).ShouldBe([.. OnPartyCasts.Append("Chain Lightning").Order(StringComparer.Ordinal)]);
        casts.Count(press => press.Ability == "Chain Lightning").ShouldBe(replay.Party.Lanes[HealerLane].Presses.Count(press => press.Ability == "Chain Lightning"));
        casts.ShouldAllBe(press => press.OnParty);
    }

    [Fact]
    public async Task Each_cast_on_the_Casts_row_is_the_colour_of_its_category()
    {
        var replay = await ReplayOfRunAWithAsync(run => run with
        {
            Abilities = [.. run.Abilities, (Bloodlust, "Bloodlust"), (CapacitorTotem, "Capacitor Totem")],
            PlayerCasts = [.. run.PlayerCasts, new(50_000, HealerActor, Bloodlust), new(55_000, HealerActor, CapacitorTotem)],
        });
        await DownloadOmniCdAsync(replay);
        var menu = replay.CastMenuOf(HealerLane);
        await ChooseAsync(replay, menu, "Offensive");
        await ChooseAsync(replay, menu, "Uncategorised · other");

        var kinds = SinglesOn(WholeRun(replay), TimelineRow.Casts, HealerLane)
            .GroupBy(mark => mark.Name)
            .ToDictionary(group => group.Key, group => group.Select(mark => mark.Kind).Distinct().Single());

        kinds["Bloodlust"].ShouldBe(MarkKind.Offensive);
        kinds["Capacitor Totem"].ShouldBe(MarkKind.Utility);
        kinds["Riptide"].ShouldBe(MarkKind.CastOnParty);
        kinds["Chain Lightning"].ShouldBe(MarkKind.Cast);
        Choice(menu, "Offensive").Swatch.ShouldBe(MarkKind.Offensive);
        Choice(menu, "Uncategorised · on party").Swatch.ShouldBe(MarkKind.CastOnParty);
        Choice(menu, "Uncategorised · other").Swatch.ShouldBe(MarkKind.Cast);
    }

    [Fact]
    public async Task The_filter_lists_every_category_under_the_role_with_the_defaults_off()
    {
        var replay = await ReplayWithOmniCdAsync();

        var menu = replay.CastMenuOf(HealerLane);

        menu.Title.ShouldBe("Healer casts");
        menu.Choices.Select(choice => (choice.Label, choice.IsOn, choice.IsEnabled)).ShouldBe(
        [
            ("Healing", true, true), ("Raid", true, true), ("Personal", true, true), ("External", true, true),
            ("Dispel", true, true), ("Interrupt", true, true), ("Utility", true, true), ("Offensive", false, true),
            ("Uncategorised · on party", true, true), ("Uncategorised · other", false, true),
        ]);
        replay.Layout.Of(TimelineRow.Casts, HealerLane).IsCastsFiltered.ShouldBeFalse();
    }

    [Fact]
    public async Task Without_game_data_only_the_two_Uncategorised_lines_are_enabled_and_every_cast_is_one_of_them()
    {
        var replay = await ReplayOfRunAAsync();

        var menu = replay.CastMenuOf(HealerLane);

        menu.Choices.Where(choice => choice.IsEnabled).Select(choice => choice.Label)
            .ShouldBe(["Uncategorised · on party", "Uncategorised · other"]);
        menu.Choices.Where(choice => !choice.IsEnabled).ShouldAllBe(choice => choice.DisabledTip == "Needs game data");
        menu.Choices.Where(choice => choice.IsEnabled).ShouldAllBe(choice => choice.DisabledTip == null);
        PressedOn(replay, TimelineRow.Casts).ShouldBe(OnPartyCasts);

        await ChooseAsync(replay, menu, "Uncategorised · other");

        PressedOn(replay, TimelineRow.Casts).ShouldBe(
            ["Chain Heal", "Chain Lightning", "Flame Shock", "Healing Stream Totem", "Healing Wave", "Riptide", "Spirit Link Totem"]);

        await ChooseAsync(replay, menu, "Uncategorised · on party");

        PressedOn(replay, TimelineRow.Casts).ShouldBe(["Chain Lightning", "Flame Shock", "Healing Stream Totem", "Spirit Link Totem"]);
    }

    [Fact]
    public async Task A_category_chosen_without_game_data_takes_effect_once_the_data_is_in()
    {
        await _harness.ViewSettings.SetCastCategoryAsync(PartyRole.Healer, CastCategory.Healing, shown: false, Cancel);
        await _harness.ViewSettings.SetRowHiddenAsync(PartyRole.Healer, new LaneRow(LaneRowKind.HealingCooldowns), hidden: true, Cancel);
        await _harness.ViewSettings.SetCastCategoryAsync(PartyRole.Healer, CastCategory.UncategorisedOther, shown: true, Cancel);
        var replay = await ReplayOfRunAAsync();

        // Every cast is uncategorised, so the Healing choice has nothing to leave off yet.
        PressedOn(replay, TimelineRow.Casts).ShouldContain("Healing Stream Totem");

        await DownloadOmniCdAsync(replay);

        PressedOn(replay, TimelineRow.Casts).ShouldNotContain("Healing Stream Totem");
        Choice(replay.CastMenuOf(HealerLane), "Healing").IsOn.ShouldBeFalse();
    }

    [Fact]
    public async Task A_category_is_the_role_s_saved_and_still_chosen_after_a_restart()
    {
        var replay = await ReplayOfRunAAsync();
        await ChooseAsync(replay, replay.CastMenuOf(HealerLane), "Uncategorised · other");
        await ToggleTrackedAsync(replay, Dps1Lane);

        replay.Layout.Of(TimelineRow.Casts, HealerLane).IsCastsFiltered.ShouldBeTrue();
        replay.Layout.Of(TimelineRow.Casts, Dps1Lane).IsCastsFiltered.ShouldBeFalse();
        Choice(replay.CastMenuOf(Dps1Lane), "Uncategorised · other").IsOn.ShouldBeFalse();
        replay.CastMenuOf(Dps1Lane).Title.ShouldBe("DPS casts");
        replay.Dispose();

        var reopened = await ReopenWithSavedViewSettingsAsync();

        Choice(reopened.CastMenuOf(HealerLane), "Uncategorised · other").IsOn.ShouldBeTrue();
        PressedOn(reopened, TimelineRow.Casts).ShouldContain("Chain Lightning");
    }

    // Hiding rows

    [Fact]
    public async Task A_hidden_row_s_presses_move_to_Casts_when_their_category_is_on()
    {
        var replay = await ReplayWithOmniCdAsync();

        await HideRowAsync(replay, TimelineRow.HealingCooldowns);

        HasRow(replay, TimelineRow.HealingCooldowns).ShouldBeFalse();
        PressedOn(replay, TimelineRow.Casts).ShouldBe(
            [.. OnPartyCasts.Append("Healing Stream Totem").Append("Spirit Link Totem").Order(StringComparer.Ordinal)]);
    }

    [Fact]
    public async Task A_hidden_row_s_presses_are_nowhere_when_their_category_is_off()
    {
        var replay = await ReplayWithOmniCdAsync();
        await ChooseAsync(replay, replay.CastMenuOf(HealerLane), "Healing");

        await HideRowAsync(replay, TimelineRow.HealingCooldowns);

        PressedOn(replay, TimelineRow.Casts).ShouldNotContain("Healing Stream Totem");

        // Spirit Link is a raid cooldown, and that category is still on.
        PressedOn(replay, TimelineRow.Casts).ShouldContain("Spirit Link Totem");
    }

    [Fact]
    public async Task Interrupts_and_dispels_of_a_hidden_row_move_to_Casts_as_their_own_categories()
    {
        var replay = await ReplayWithOmniCdAsync();

        await HideRowAsync(replay, TimelineRow.DispelsAndInterrupts);

        PressedOn(replay, TimelineRow.Casts).ShouldContain("Wind Shear");
        PressedOn(replay, TimelineRow.Casts).ShouldContain("Purify Spirit");

        await ChooseAsync(replay, replay.CastMenuOf(HealerLane), "Interrupt");

        PressedOn(replay, TimelineRow.Casts).ShouldNotContain("Wind Shear");
        PressedOn(replay, TimelineRow.Casts).ShouldContain("Purify Spirit");
    }

    [Fact]
    public async Task With_the_Casts_row_hidden_too_a_hidden_row_s_presses_are_drawn_nowhere()
    {
        var replay = await ReplayWithOmniCdAsync();
        await HideRowAsync(replay, TimelineRow.Casts);

        await HideRowAsync(replay, TimelineRow.HealingCooldowns);

        HasRow(replay, TimelineRow.Casts).ShouldBeFalse();
        Presses(replay, TimelineRow.Casts).ShouldBeEmpty();
        Presses(replay, TimelineRow.HealingCooldowns).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_row_hidden_for_DPS_is_hidden_on_every_DPS_and_on_nobody_else()
    {
        var replay = await ReplayOfRunAAsync();
        await ToggleTrackedAsync(replay, Dps1Lane);
        await ToggleTrackedAsync(replay, Dps2Lane);

        await HideRowAsync(replay, TimelineRow.Debuffs, Dps1Lane);

        HasRow(replay, TimelineRow.Debuffs, Dps1Lane).ShouldBeFalse();
        HasRow(replay, TimelineRow.Debuffs, Dps2Lane).ShouldBeFalse();
        HasRow(replay, TimelineRow.Debuffs, HealerLane).ShouldBeTrue();
    }

    [Fact]
    public async Task A_row_hidden_for_healers_is_hidden_in_every_Run_and_after_a_restart()
    {
        var replay = await ReplayOfRunAAsync();
        await HideRowAsync(replay, TimelineRow.Debuffs);
        replay.Dispose();

        var reopened = await ReopenWithSavedViewSettingsAsync();

        HasRow(reopened, TimelineRow.Debuffs).ShouldBeFalse();
        Choice(reopened.RowMenuOf(HealerLane), "Debuffs").IsOn.ShouldBeFalse();
    }

    [Fact]
    public async Task The_compact_lane_of_an_untracked_player_is_untouched_by_hidden_rows()
    {
        var replay = await ReplayWithOmniCdAsync();
        var before = SinglesOnLane(WholeRun(replay), TankLane).Count();
        await ToggleTrackedAsync(replay, TankLane);
        await HideRowAsync(replay, TimelineRow.Externals, TankLane);
        await ToggleTrackedAsync(replay, TankLane);

        SinglesOnLane(replay, TankLane).Count().ShouldBe(before);
    }

    // The row chooser

    [Fact]
    public async Task The_row_chooser_lists_the_role_s_rows_each_on()
    {
        var replay = await ReplayOfRunAAsync();

        var menu = replay.RowMenuOf(HealerLane);

        menu.Title.ShouldBe("Healer rows");
        menu.Choices.Select(choice => (choice.Label, choice.IsOn, choice.IsEnabled)).ShouldBe(
        [
            ("Healing & raid CDs", true, true), ("Defensives", true, true), ("Externals", true, true), ("Dispels & interrupts", true, true),
            ("Debuffs", true, true), ("Casts", true, true), ("Mana", true, true),
        ]);
        menu.Choices.ShouldAllBe(choice => choice.Swatch == null);
    }

    [Fact]
    public async Task A_row_unticked_in_the_chooser_goes_and_ticked_again_comes_back()
    {
        var replay = await ReplayOfRunAAsync();
        var menu = replay.RowMenuOf(HealerLane);

        await ChooseAsync(replay, menu, "Mana");

        HasRow(replay, TimelineRow.Mana).ShouldBeFalse();
        Choice(menu, "Mana").IsOn.ShouldBeFalse();

        await ChooseAsync(replay, menu, "Mana");

        HasRow(replay, TimelineRow.Mana).ShouldBeTrue();
        Choice(menu, "Mana").IsOn.ShouldBeTrue();
    }

    [Fact]
    public async Task With_every_row_hidden_the_lane_is_still_tracked_and_the_chooser_still_brings_them_back()
    {
        var replay = await ReplayOfRunAAsync();
        var menu = replay.RowMenuOf(HealerLane);
        foreach (var choice in menu.Choices)
        {
            await ChooseAsync(replay, menu, choice.Label);
        }

        RowsOf(replay, HealerLane).ShouldBeEmpty();
        var header = replay.Layout.Of(TimelineRow.Lane, HealerLane);
        (header.IsExpanded, header.HasRowChooser).ShouldBe((true, true));
        replay.Layout.Of(TimelineRow.Lane, TankLane).HasRowChooser.ShouldBeFalse();

        await ResetMenuAsync(replay, menu);

        RowsOf(replay, HealerLane).Length.ShouldBe(HealerRows.Length);
        menu.Choices.ShouldAllBe(choice => choice.IsOn);
    }

    [Fact]
    public async Task Each_Reset_restores_exactly_what_it_says()
    {
        var replay = await ReplayOfRunAAsync();
        await ToggleTrackedAsync(replay, Dps1Lane);
        await HideRowAsync(replay, TimelineRow.Debuffs);
        await HideRowAsync(replay, TimelineRow.Debuffs, Dps1Lane);
        await ChooseAsync(replay, replay.CastMenuOf(HealerLane), "Uncategorised · other");
        await ChooseAsync(replay, replay.CastMenuOf(Dps1Lane), "Uncategorised · on party");

        await ResetMenuAsync(replay, replay.RowMenuOf(HealerLane));

        HasRow(replay, TimelineRow.Debuffs).ShouldBeTrue();
        HasRow(replay, TimelineRow.Debuffs, Dps1Lane).ShouldBeFalse();
        Choice(replay.CastMenuOf(HealerLane), "Uncategorised · other").IsOn.ShouldBeTrue();

        await HideRowAsync(replay, TimelineRow.Mana);
        var casts = replay.CastMenuOf(HealerLane);
        await ResetMenuAsync(replay, casts);

        Choice(casts, "Uncategorised · other").IsOn.ShouldBeFalse();
        Choice(replay.CastMenuOf(Dps1Lane), "Uncategorised · on party").IsOn.ShouldBeFalse();
        HasRow(replay, TimelineRow.Mana).ShouldBeFalse();
    }

    [Fact]
    public async Task Reset_view_settings_brings_back_the_hidden_rows_and_the_default_categories()
    {
        var replay = await ReplayOfRunAAsync();
        await HideRowAsync(replay, TimelineRow.Debuffs);
        await ChooseAsync(replay, replay.CastMenuOf(HealerLane), "Uncategorised · other");

        await ResetViewSettingsAsync();

        HasRow(replay, TimelineRow.Debuffs).ShouldBeTrue();
        PressedOn(replay, TimelineRow.Casts).ShouldBe(OnPartyCasts);
        _harness.ViewSettingsStore.Saved.HiddenRows.ShouldBeNull();
        _harness.ViewSettingsStore.Saved.CastCategoriesOff.ShouldBeNull();
    }

    // The tank's rows

    [Fact]
    public async Task The_tank_s_chooser_has_a_line_for_each_cooldown_row_and_hiding_one_takes_its_row()
    {
        var replay = await ReplayWithOmniCdAsync();
        await ToggleTrackedAsync(replay, TankLane);

        var menu = replay.RowMenuOf(TankLane);

        menu.Title.ShouldBe("Tank rows");
        menu.Choices.Select(choice => choice.Label).ShouldBe(
            ["Survival Instincts", "Barkskin", "Damage taken", "Externals", "Dispels & interrupts", "Debuffs"]);

        replay.HideRowCommand.Execute(replay.Layout.Of(TimelineRow.Cooldown, TankLane, "Barkskin"));
        await replay.SaveTask;

        replay.Layout.Rows.Where(row => row.Row == TimelineRow.Cooldown).Select(row => row.Ability).ShouldBe(["Survival Instincts"]);
        Choice(replay.RowMenuOf(TankLane), "Barkskin").IsOn.ShouldBeFalse();

        // A tank has no Casts row for the presses to move to.
        HasRow(replay, TimelineRow.Casts, TankLane).ShouldBeFalse();

        await ResetMenuAsync(replay, replay.RowMenuOf(TankLane));

        replay.Layout.Rows.Count(row => row.Row == TimelineRow.Cooldown).ShouldBe(2);
    }

    [Fact]
    public async Task Without_game_data_the_tank_s_chooser_has_the_one_Defensives_line()
    {
        var replay = await ReplayOfRunAAsync();
        await ToggleTrackedAsync(replay, TankLane);

        replay.RowMenuOf(TankLane).Choices.Select(choice => choice.Label)
            .ShouldBe(["Defensives", "Damage taken", "Externals", "Dispels & interrupts", "Debuffs"]);
    }

    // Saving

    [Fact]
    public async Task A_choice_that_cannot_be_saved_still_applies_and_the_lanes_of_the_role_say_so()
    {
        var replay = await ReplayOfRunAAsync();
        _harness.ViewSettingsStore.SaveFailure = new UnauthorizedAccessException("read-only");

        await HideRowAsync(replay, TimelineRow.Debuffs);

        HasRow(replay, TimelineRow.Debuffs).ShouldBeFalse();
        replay.Layout.Of(TimelineRow.Lane, HealerLane).Warning.ShouldNotBeNull().Title.ShouldBe("Couldn't save this");
        replay.Layout.Of(TimelineRow.Lane, TankLane).Warning.ShouldBeNull();

        _harness.ViewSettingsStore.SaveFailure = null;
        await ChooseAsync(replay, replay.CastMenuOf(HealerLane), "Uncategorised · other");

        replay.Layout.Of(TimelineRow.Lane, HealerLane).Warning.ShouldBeNull();
    }

    [Fact]
    public async Task What_each_sub_row_header_hides_is_said_for_its_role()
    {
        var replay = await ReplayOfRunAAsync();

        replay.Layout.Of(TimelineRow.Casts, HealerLane).HideHint.ShouldBe("Hide this row for healers");
        replay.Layout.Of(TimelineRow.Casts, HealerLane).FilterHint.ShouldBe("Filter casts (applies to every healer)");
        replay.Layout.Of(TimelineRow.Lane, HealerLane).ChooserHint.ShouldBe("Choose rows (applies to every healer)");
    }
}
