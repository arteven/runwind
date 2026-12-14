using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Runwind.App.Controls.Video;
using Runwind.App.Snapshots;
using Runwind.Core.Time;
using Shouldly;

namespace Runwind.App.Tests;

// The Resync's keys and controls, in a real (headless) window.
public partial class ReplayViewTests
{
    private static T Named<T>(Avalonia.Visual root, string name)
        where T : Control => root.GetVisualDescendants().OfType<T>().Single(control => control.Name == name);

    [Fact]
    public async Task Esc_during_a_Resync_restores_the_previous_Sync()
    {
        var (unlinkedAfterEsc, status) = await InReplayAsync(
            (scene, replay, _) =>
            {
                replay.ResyncCommand.Execute(null);
                var resyncing = replay.IsResyncing;
                scene.Window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
                resyncing.ShouldBeTrue();
                return Task.FromResult((replay.IsResyncing, replay.SyncStatus!.Title));
            },
            footage: true);

        unlinkedAfterEsc.ShouldBeFalse();
        status.ShouldBe("Sync estimated");
    }

    [Fact]
    public async Task Esc_with_no_Resync_does_nothing()
    {
        var (resyncing, position) = await InReplayAsync(
            (scene, replay, _) =>
            {
                scene.Window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
                return Task.FromResult((replay.IsResyncing, replay.Position));
            },
            footage: true);

        resyncing.ShouldBeFalse();
        position.ShouldBe(LogTime.KeyStart);
    }

    [Fact]
    public async Task The_play_bar_splits_in_a_Resync_and_the_Sync_menu_holds_the_marks()
    {
        var (before, during, after, restoreOffered) = await InReplayAsync<(bool, (bool, bool, bool), bool, bool)>(
            (scene, replay, _) =>
            {
                var window = scene.Window;
                var before = Named<Border>(window, "SyncMarks").IsVisible;
                replay.ResyncCommand.Execute(null);
                SnapshotInput.Settle();
                var during = (Named<Border>(window, "SyncMarks").IsVisible, Named<Border>(window, "UnlinkedOutline").IsVisible, Named<Button>(window, "VideoPlay").IsVisible);
                Click(scene, Named<Button>(window, "SyncMore"));
                var offered = Named<StackPanel>(window, "RestoreSync").IsVisible;
                replay.RestorePreviousSyncCommand.Execute(null);
                SnapshotInput.Settle();
                return Task.FromResult((before, during, Named<Border>(window, "SyncMarks").IsVisible, offered));
            },
            footage: true);

        before.ShouldBeFalse();
        during.ShouldBe((true, true, true));
        after.ShouldBeFalse();
        restoreOffered.ShouldBeTrue();
    }

    [Fact]
    public async Task Pressing_the_video_scrubber_moves_the_video_to_that_point()
    {
        var position = await InReplayAsync(
            (scene, replay, _) =>
            {
                replay.ResyncCommand.Execute(null);
                SnapshotInput.Settle();
                var scrubber = Named<VideoScrubber>(scene.Window, "Scrubber");
                var middle = scrubber.TranslatePoint(new Point(scrubber.Bounds.Width / 2, scrubber.Bounds.Height / 2), scene.Window)!.Value;
                scene.Window.MouseDown(middle, MouseButton.Left);
                scene.Window.MouseUp(middle, MouseButton.Left);
                return Task.FromResult(replay.Unlinked!.Position);
            },
            footage: true);

        // The scripted video is an hour long.
        position.Milliseconds.ShouldBeInRange(1_790_000, 1_810_000);
    }

    [Fact]
    public async Task YouTube_Footage_chosen_in_the_picker_opens_split_with_only_the_two_marks()
    {
        var (split, restore, stillSplit) = await InReplayAsync<((bool, bool, bool), bool, bool)>(
            async (scene, replay, _) =>
            {
                replay.SelectFootageCommand.Execute(replay.Footage.Items.Single(item => item.Platform == "YouTube"));
                await replay.FootageTask;
                SnapshotInput.Settle();
                var window = scene.Window;
                var split = (Named<Border>(window, "SyncMarks").IsVisible, Named<Border>(window, "UnlinkedOutline").IsVisible, Named<Border>(window, "SyncUnlinked").IsVisible);
                Click(scene, Named<Button>(window, "SyncMore"));
                // The divider and Restore previous Sync are one block, hidden together.
                var restore = Named<StackPanel>(window, "RestoreSync").IsVisible;
                window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
                return (split, restore, replay.IsResyncing);
            },
            footage: true);

        split.ShouldBe((true, true, true));
        restore.ShouldBeFalse();
        stillSplit.ShouldBeTrue();
    }
}
