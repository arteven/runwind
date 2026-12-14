using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Runwind.App.Snapshots;
using Runwind.Core.Settings;
using Runwind.ViewModels.Replay;
using Shouldly;

namespace Runwind.App.Tests;

// The zoomed-out looks on screen: M, the View settings menu, Settings → Timeline and a merged bar under the pointer.
public partial class ReplayViewTests
{
    [Fact]
    public async Task M_takes_the_next_zoomed_out_look_and_the_note_says_which()
    {
        var (look, note) = await InReplayAsync((scene, replay, _) =>
        {
            Press(scene, Key.M, PhysicalKey.M);
            return Task.FromResult((replay.ZoomedOut, replay.Note.Text));
        });

        look.ShouldBe(ZoomedOutLook.Bin);
        note.ShouldBe("Zoomed out: Bin");
    }

    [Fact]
    public async Task Choosing_a_zoomed_out_look_in_the_menu_leaves_it_open_to_show_the_choice()
    {
        var (look, open) = await InReplayAsync((scene, replay, _) =>
        {
            var menu = OpenViewMenu(scene);
            Click(scene, MenuButton(menu, "Thin"));
            var flyout = (Flyout)Named<Button>(scene, "ViewSettings").Flyout!;
            return Task.FromResult((replay.ZoomedOutChoices.Single(choice => choice.IsSelected).Look, flyout.IsOpen));
        });

        look.ShouldBe(ZoomedOutLook.Thin);
        open.ShouldBeTrue();
    }

    [Fact]
    public async Task Settings_offers_Zoomed_out_and_Icons_up_to()
    {
        var (look, upTo) = await InReplayAsync((scene, replay, _) =>
        {
            replay.OpenTimelineSettingsCommand.Execute(null);
            SnapshotInput.Settle();
            Named<ComboBox>(scene, "ZoomedOut").SelectedIndex = 2;
            Named<ComboBox>(scene, "IconsUpTo").SelectedIndex = 0;
            return Task.FromResult((replay.ZoomedOut, replay.IconsUpTo.Window));
        });

        look.ShouldBe(ZoomedOutLook.Thin);
        upTo.ShouldBe(TimeSpan.FromSeconds(30));
    }

    [Fact]
    public async Task Pointing_at_a_merged_bar_shows_how_many_casts_it_holds()
    {
        var (shown, casts) = await InReplayAsync((scene, replay, plot) =>
        {
            replay.WholeRunCommand.Execute(null);
            SnapshotInput.Settle();
            var viewport = new TimelineViewport(replay.ViewStart, replay.ViewSpan, plot.Bounds.Width);
            var row = replay.Layout.Of(TimelineRow.Enemy);
            var bar = replay.MarksOn(row, viewport).Items.OfType<RowItem.Group>().MaxBy(group => group.Casts)!;
            var point = InPlot(scene, plot, (viewport.XOf(bar.Start) + viewport.XOf(bar.End)) / 2, replay.Layout.TopOf(TimelineRow.Enemy) + (row.Height / 2));
            scene.Window.MouseMove(point);
            SnapshotInput.Settle();
            return Task.FromResult((ToolTip.GetTip(plot) is not null, bar.Casts));
        });

        shown.ShouldBeTrue();
        casts.ShouldBeGreaterThan(1);
    }
}
