using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Runwind.App.Controls.Timeline;
using Runwind.App.Snapshots;
using Runwind.ViewModels.Replay;
using Shouldly;

namespace Runwind.App.Tests;

// The row chooser, the ⊘ and the Casts filter, reached the way the user reaches them: with the pointer on the headers.
public partial class ReplayViewTests
{
    private static TimelineRowHeaders Headers(SnapshotScene scene) => scene.Window.GetVisualDescendants().OfType<TimelineRowHeaders>().Single();

    private static void PointAtHeader(SnapshotScene scene, ReplayViewModel replay, TimelineRow row, int lane)
    {
        var y = replay.Layout.TopOf(row, lane) + (TimelineLayout.TrackedRowHeight / 2);
        scene.Window.MouseMove(Headers(scene).TranslatePoint(new Point(40, y), scene.Window)!.Value);
        SnapshotInput.Settle();
    }

    private static Button[] Buttons(SnapshotScene scene, string name) =>
        [.. Headers(scene).GetVisualDescendants().OfType<Button>().Where(button => button.Name == name && button.IsEffectivelyVisible)];

    private static Button[] MenuLines(SnapshotScene scene, string menu) =>
        [.. scene.Window.GetVisualDescendants().OfType<StackPanel>().Where(panel => panel.Name == menu).SelectMany(panel => panel.GetVisualDescendants().OfType<Button>())
            .Where(button => button.Name == "LaneMenuChoice")];

    [Fact]
    public async Task The_hide_button_is_on_the_row_under_the_pointer_only_and_clicking_it_hides_the_row_for_the_role()
    {
        var (before, onCasts, onDebuffs, after, rows, keys) = await InReplayAsync((scene, replay, _) =>
        {
            var before = Buttons(scene, "HideRow").Length;
            PointAtHeader(scene, replay, TimelineRow.Casts, 1);
            var onCasts = Buttons(scene, "HideRow").Length;
            PointAtHeader(scene, replay, TimelineRow.Debuffs, 1);
            var onDebuffs = Buttons(scene, "HideRow").Length;
            Click(scene, Buttons(scene, "HideRow").Single());
            var rows = replay.Layout.Rows.Where(row => row.Lane == 1 && row.Row == TimelineRow.Debuffs).Count();
            scene.Window.MouseMove(new Point(700, 600));
            SnapshotInput.Settle();
            scene.Window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
            return Task.FromResult((before, onCasts, onDebuffs, Buttons(scene, "HideRow").Length, rows, replay.IsPlaying));
        });

        (before, onCasts, onDebuffs, after).ShouldBe((0, 1, 1, 0));
        rows.ShouldBe(0);
        keys.ShouldBeTrue();
    }

    [Fact]
    public async Task The_Casts_filter_shows_on_hover_and_stays_muted_while_the_categories_are_not_the_defaults()
    {
        var (idle, hovered, filteredIdle, dim) = await InReplayAsync((scene, replay, _) =>
        {
            var idle = Buttons(scene, "CastFilter").Length;
            PointAtHeader(scene, replay, TimelineRow.Casts, 1);
            var hovered = Buttons(scene, "CastFilter").Length;

            replay.CastMenuOf(1).Choices.Single(choice => choice.Label == "Offensive").ToggleCommand.Execute(null);
            scene.Window.MouseMove(new Point(700, 600));
            SnapshotInput.Settle();
            var shown = Buttons(scene, "CastFilter");
            return Task.FromResult((idle, hovered, shown.Length, shown.Single().Classes.Contains("dim")));
        });

        (idle, hovered, filteredIdle, dim).ShouldBe((0, 1, 1, true));
    }

    [Fact]
    public async Task The_row_chooser_opens_on_its_icon_each_line_ticks_and_unticks_with_the_popover_staying_open_and_Reset_puts_them_back()
    {
        var (opened, unticked, stillOpen, rowGone, reset, rowBack) = await InReplayAsync((scene, replay, _) =>
        {
            Click(scene, Buttons(scene, "RowChooser").Single());
            var lines = MenuLines(scene, "RowChooserMenu");
            var opened = lines.Length;
            Click(scene, lines.Single(line => AutomationPropertiesName(line) == "Mana"));
            var unticked = !replay.RowMenuOf(1).Choices.Single(choice => choice.Label == "Mana").IsOn;
            var stillOpen = MenuLines(scene, "RowChooserMenu").Length;
            var rowGone = replay.Layout.Rows.All(row => row.Row != TimelineRow.Mana);
            Click(scene, scene.Window.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "LaneMenuReset"));
            var reset = replay.RowMenuOf(1).Choices.All(choice => choice.IsOn);
            return Task.FromResult((opened, unticked, stillOpen, rowGone, reset, replay.Layout.Rows.Any(row => row.Row == TimelineRow.Mana)));
        });

        opened.ShouldBe(7);
        unticked.ShouldBeTrue();
        stillOpen.ShouldBe(7);
        rowGone.ShouldBeTrue();
        reset.ShouldBeTrue();
        rowBack.ShouldBeTrue();
    }

    [Fact]
    public async Task The_Casts_filter_without_game_data_cannot_tick_the_category_lines_and_the_Uncategorised_ones_work()
    {
        var (enabled, tip, other) = await TestApp.OnUiThread(async () =>
        {
            using var scene = SnapshotScene.Create();
            scene.HoldFirstDownload();
            scene.SaveValidClient();
            await scene.Shell.StartAsync(CancellationToken.None);
            var replay = await scene.OpenDesignReplayAsync();
            scene.Window.Width = SnapshotRenderer.Width;
            scene.Window.Height = SnapshotRenderer.Height;
            scene.Window.Show();
            SnapshotInput.Settle();

            PointAtHeader(scene, replay, TimelineRow.Casts, 1);
            Click(scene, Buttons(scene, "CastFilter").Single());
            var lines = MenuLines(scene, "CastFilterMenu");
            var enabled = lines.Count(line => line.IsEffectivelyEnabled);
            var healing = lines.Single(line => AutomationPropertiesName(line) == "Healing");
            Click(scene, lines.Single(line => AutomationPropertiesName(line) == "Uncategorised · other"));
            return (enabled, ToolTip.GetTip(healing), replay.CastMenuOf(1).Choices.Single(choice => choice.Label == "Uncategorised · other").IsOn);
        });

        enabled.ShouldBe(2);
        tip.ShouldBe("Needs game data");
        other.ShouldBeTrue();
    }

    private static string? AutomationPropertiesName(Control control) => Avalonia.Automation.AutomationProperties.GetName(control);
}
