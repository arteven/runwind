using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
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

    // The press is just inside the end of the glyph's middle bar, which the pressed button's shrinking takes from under the
    // still pointer.
    [Fact]
    public async Task A_press_on_the_edge_of_the_Casts_filter_s_glyph_opens_the_filter()
    {
        var lines = await InReplayAsync(async (scene, replay, _) =>
        {
            PointAtHeader(scene, replay, TimelineRow.Casts, 1);
            var edge = Buttons(scene, "CastFilter").Single().TranslatePoint(new Point(4.02, 8.5), scene.Window)!.Value;
            scene.Window.MouseMove(edge);
            SnapshotInput.Settle();
            scene.Window.MouseDown(edge, MouseButton.Left);

            // The shrinking takes a moment, and the pointer is looked up again once it is drawn.
            await Task.Delay(200);
            SnapshotInput.Settle();
            SnapshotInput.Settle();
            scene.Window.MouseUp(edge, MouseButton.Left);
            SnapshotInput.Settle();
            return MenuLines(scene, "CastFilterMenu").Length;
        });

        lines.ShouldBe(10);
    }

    [Fact]
    public async Task An_open_Casts_filter_keeps_its_row_hovered_and_the_row_tooltip_closed_wherever_the_pointer_goes()
    {
        var (before, inPopover, hides, tipOpen, after) = await InReplayAsync((scene, replay, _) =>
        {
            PointAtHeader(scene, replay, TimelineRow.Casts, 1);
            var filter = Buttons(scene, "CastFilter").Single();
            var before = filter.Bounds;

            // Raised without moving the pointer onto the button: the row's tooltip is still open as the popover opens.
            filter.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            SnapshotInput.Settle();
            var tipOpen = ToolTip.GetIsOpen(Headers(scene));
            var line = MenuLines(scene, "CastFilterMenu")[0];
            scene.Window.MouseMove(line.TranslatePoint(new Point(line.Bounds.Width / 2, line.Bounds.Height / 2), scene.Window)!.Value);
            SnapshotInput.Settle();
            var inPopover = Buttons(scene, "CastFilter").Select(button => button.Bounds).ToArray();
            var hides = Buttons(scene, "HideRow").Length;

            // A click outside closes the popover: the row is no longer held.
            var outside = new Point(700, 600);
            scene.Window.MouseMove(outside);
            scene.Window.MouseDown(outside, MouseButton.Left);
            scene.Window.MouseUp(outside, MouseButton.Left);
            SnapshotInput.Settle();
            var after = (MenuLines(scene, "CastFilterMenu").Length, Buttons(scene, "CastFilter").Length, Buttons(scene, "HideRow").Length);
            return Task.FromResult((before, inPopover, hides, tipOpen, after));
        });

        inPopover.ShouldBe([before]);
        hides.ShouldBe(1);
        tipOpen.ShouldBeFalse();
        after.ShouldBe((0, 0, 0));
    }

    [Fact]
    public async Task The_Casts_tooltip_has_no_line_for_hidden_categories_when_none_are()
    {
        var (byDefault, noneOff) = await InReplayAsync((scene, replay, _) =>
        {
            PointAtHeader(scene, replay, TimelineRow.Casts, 1);
            var byDefault = TipLines(Headers(scene));

            var menu = replay.CastMenuOf(1);
            foreach (var choice in menu.Choices.Where(choice => !choice.IsOn).ToList())
            {
                choice.ToggleCommand.Execute(null);
            }

            SnapshotInput.Settle();
            scene.Window.MouseMove(new Point(700, 600));
            PointAtHeader(scene, replay, TimelineRow.Casts, 1);
            return Task.FromResult((byDefault, TipLines(Headers(scene))));
        });

        byDefault.ShouldBe(["Casts not drawn in another row of this lane", "Hidden: Offensive, Uncategorised · other"]);
        noneOff.ShouldBe(["Casts not drawn in another row of this lane"]);
    }

    private static string?[] TipLines(Control control) =>
        [.. ((StackPanel)ToolTip.GetTip(control)!).Children.OfType<TextBlock>().Select(line => line.Text)];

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
