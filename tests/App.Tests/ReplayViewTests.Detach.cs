using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Runwind.App.Snapshots;
using Runwind.Core.Time;
using Runwind.ViewModels.Replay;
using Shouldly;

namespace Runwind.App.Tests;

// The video in its own window, in real (headless) windows: Detach and Dock, the keys of both windows, and the height the
// timeline takes.
public partial class ReplayViewTests
{
    private static void Press(Window window, Key key, PhysicalKey physical, string? text = null) =>
        window.KeyPress(key, RawInputModifiers.None, physical, text);

    private static void ClickIn(Window window, Control control)
    {
        var middle = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseMove(middle);
        SnapshotInput.Settle();
        window.MouseDown(middle, MouseButton.Left);
        window.MouseUp(middle, MouseButton.Left);
        SnapshotInput.Settle();
    }

    private static Task<T> DetachedAsync<T>(Func<SnapshotScene, ReplayViewModel, VideoWindow, Task<T>> body) =>
        InReplayAsync(
            async (scene, replay, _) =>
            {
                ClickIn(scene.Window, Named<Button>(scene.Window, "Detach"));
                var video = scene.Window.VideoWindow.ShouldNotBeNull();
                SnapshotInput.Settle();
                return await body(scene, replay, video);
            },
            footage: true);

    [Fact]
    public async Task The_Detach_icon_puts_the_video_in_its_own_window_and_the_timeline_takes_its_height()
    {
        var (before, after, chip, bar, band, hasWindow) = await InReplayAsync(
            (scene, replay, plot) =>
            {
                var before = plot.Bounds.Height;
                ClickIn(scene.Window, Named<Button>(scene.Window, "Detach"));
                SnapshotInput.Settle();
                return Task.FromResult((
                    before,
                    plot.Bounds.Height,
                    Named<Border>(scene.Window, "DetachedChip").IsEffectivelyVisible,
                    Named<Border>(scene.Window, "FootageBar").IsEffectivelyVisible,
                    Named<Border>(scene.Window, "VideoBand").IsEffectivelyVisible,
                    scene.Window.VideoWindow is not null));
            },
            footage: true);

        hasWindow.ShouldBeTrue();
        chip.ShouldBeTrue();
        bar.ShouldBeFalse();
        band.ShouldBeFalse();
        after.ShouldBeGreaterThan(before + 250);
    }

    [Fact]
    public async Task The_video_window_s_keys_run_nothing_while_a_Run_s_removal_is_asked_about()
    {
        // Raised on the window: the headless platform keeps the focus on the question, where a desktop would move
        // it with the window the user is in.
        static void PressRight(VideoWindow video)
        {
            video.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Right, Source = video });
            SnapshotInput.Settle();
        }

        var (before, asked, held, after) = await DetachedAsync((scene, replay, video) =>
        {
            var before = replay.Position;
            replay.RemoveCommand.Execute(null);
            SnapshotInput.Settle();
            var asked = scene.Shell.RemoveConfirmation is not null;
            PressRight(video);
            var held = replay.Position;

            scene.Shell.RemoveConfirmation!.CancelCommand.Execute(null);
            SnapshotInput.Settle();
            PressRight(video);
            return Task.FromResult((before, asked, held, replay.Position));
        });

        asked.ShouldBeTrue();
        held.ShouldBe(before);
        after.ShouldNotBe(before);
    }

    [Fact]
    public async Task The_video_window_holds_the_picker_the_clock_and_Dock()
    {
        var (picker, clock, dock, title) = await DetachedAsync((scene, replay, video) =>
            Task.FromResult((
                Named<Button>(video, "FootagePicker").IsEffectivelyVisible,
                Named<TextBlock>(video, "Clock").Text,
                Named<Button>(video, "DockWindow").IsEffectivelyVisible,
                video.Title)));

        picker.ShouldBeTrue();
        clock.ShouldBe("0:00.0");
        dock.ShouldBeTrue();
        title.ShouldBe("Den of Nalorakk +24");
    }

    [Fact]
    public async Task Dock_in_the_video_window_brings_the_video_back_and_closes_the_window()
    {
        var (hasWindow, band, chip, detached, position) = await DetachedAsync((scene, replay, video) =>
        {
            ClickIn(video, Named<Button>(video, "DockWindow"));
            return Task.FromResult((
                scene.Window.VideoWindow is not null,
                Named<Border>(scene.Window, "VideoBand").IsEffectivelyVisible,
                Named<Border>(scene.Window, "DetachedChip").IsEffectivelyVisible,
                replay.IsDetached,
                replay.Position));
        });

        hasWindow.ShouldBeFalse();
        band.ShouldBeTrue();
        chip.ShouldBeFalse();
        detached.ShouldBeFalse();
        position.ShouldBe(LogTime.KeyStart);
    }

    [Fact]
    public async Task The_chip_in_the_run_header_docks_the_video_back()
    {
        var (hasWindow, band) = await DetachedAsync((scene, replay, video) =>
        {
            ClickIn(scene.Window, Named<Button>(scene.Window, "Dock"));
            return Task.FromResult((scene.Window.VideoWindow is not null, Named<Border>(scene.Window, "VideoBand").IsEffectivelyVisible));
        });

        hasWindow.ShouldBeFalse();
        band.ShouldBeTrue();
    }

    [Fact]
    public async Task Closing_the_video_window_docks_the_video()
    {
        var (hasWindow, detached, band) = await DetachedAsync((scene, replay, video) =>
        {
            video.Close();
            SnapshotInput.Settle();
            return Task.FromResult((scene.Window.VideoWindow is not null, replay.IsDetached, Named<Border>(scene.Window, "VideoBand").IsEffectivelyVisible));
        });

        hasWindow.ShouldBeFalse();
        detached.ShouldBeFalse();
        band.ShouldBeTrue();
    }

    [Fact]
    public async Task Every_Replay_key_works_with_either_window_focused()
    {
        var (fromVideo, fromMain, zoomed) = await DetachedAsync((scene, replay, video) =>
        {
            Press(video, Key.Space, PhysicalKey.Space, " ");
            var fromVideo = replay.IsPlaying;
            Press(scene.Window, Key.Space, PhysicalKey.Space, " ");
            var fromMain = replay.IsPlaying;
            var span = replay.ViewSpan;
            Press(video, Key.OemMinus, PhysicalKey.Minus, "-");
            return Task.FromResult((fromVideo, fromMain, replay.ViewSpan > span));
        });

        fromVideo.ShouldBeTrue();
        fromMain.ShouldBeFalse();
        zoomed.ShouldBeTrue();
    }

    [Fact]
    public async Task Esc_in_the_video_window_cancels_a_Resync()
    {
        var (resyncingBefore, resyncingAfter, status) = await DetachedAsync((scene, replay, video) =>
        {
            replay.ResyncCommand.Execute(null);
            SnapshotInput.Settle();
            var before = replay.IsResyncing;
            Press(video, Key.Escape, PhysicalKey.Escape);
            return Task.FromResult((before, replay.IsResyncing, replay.SyncStatus!.Title));
        });

        resyncingBefore.ShouldBeTrue();
        resyncingAfter.ShouldBeFalse();
        status.ShouldBe("Sync estimated");
    }

    [Fact]
    public async Task The_video_windows_picker_chooses_other_Footage_and_the_keys_go_on_working()
    {
        var (chosen, stillOpen, playing, detached) = await DetachedAsync((scene, replay, video) =>
        {
            var picker = Named<Button>(video, "FootagePicker");
            ClickIn(video, picker);
            var other = video.GetVisualDescendants().Concat(picker.Flyout!.Target?.GetVisualDescendants() ?? [])
                .OfType<Button>().FirstOrDefault(button => button.CommandParameter is FootageItem { Pov: "Dps1" });
            other.ShouldNotBeNull("the picker's menu has no line for the other Footage");
            ClickIn(video, other);
            Press(video, Key.Space, PhysicalKey.Space, " ");
            return Task.FromResult((replay.Footage.Selected!.Pov, picker.Flyout!.IsOpen, replay.IsPlaying, replay.IsDetached));
        });

        chosen.ShouldBe("Dps1");
        stillOpen.ShouldBeFalse();
        playing.ShouldBeTrue();
        detached.ShouldBeTrue();
    }

    [Fact]
    public async Task The_video_window_says_Reconnecting_while_a_dead_stream_is_resolved_again()
    {
        var (before, during) = await DetachedAsync(async (scene, replay, video) =>
        {
            await replay.FootageTask;
            var veil = Named<Control>(video, "Reconnecting");
            var before = veil.IsEffectivelyVisible;
            scene.Resolver.Gate = new TaskCompletionSource().Task;
            scene.Player.FailFootage("The stream dropped.");
            SnapshotInput.Settle();
            return (before, veil.IsEffectivelyVisible);
        });

        before.ShouldBeFalse();
        during.ShouldBeTrue();
    }

    [Fact]
    public async Task The_back_arrow_takes_the_video_window_with_it()
    {
        var (hasWindow, onLibrary) = await DetachedAsync((scene, replay, video) =>
        {
            replay.BackCommand.Execute(null);
            SnapshotInput.Settle();
            return Task.FromResult((scene.Window.VideoWindow is not null, ReferenceEquals(scene.Shell.CurrentScreen, scene.Shell.Library)));
        });

        hasWindow.ShouldBeFalse();
        onLibrary.ShouldBeTrue();
    }
}
