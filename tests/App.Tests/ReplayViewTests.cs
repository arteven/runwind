using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Runwind.App.Controls.Timeline;
using Runwind.App.Snapshots;
using Runwind.Core.Time;
using Runwind.ViewModels.Replay;
using Shouldly;

namespace Runwind.App.Tests;

// The Replay screen in a real (headless) window: keys and the pointer reach the ViewModel.
public class ReplayViewTests
{
    // Runs the test body with Run A's Replay open in a shown window.
    private static Task<T> InReplayAsync<T>(Func<SnapshotScene, ReplayViewModel, TimelinePlot, Task<T>> body) => TestApp.OnUiThread(async () =>
    {
        using var scene = SnapshotScene.Create();
        scene.SaveValidClient();
        await scene.Shell.StartAsync(CancellationToken.None);
        var replay = await scene.OpenDesignReplayAsync();
        scene.Window.Width = SnapshotRenderer.Width;
        scene.Window.Height = SnapshotRenderer.Height;
        scene.Window.Show();
        SnapshotInput.Settle();
        var plot = scene.Window.GetVisualDescendants().OfType<TimelinePlot>().Single();
        return await body(scene, replay, plot);
    });

    private static Point InPlot(SnapshotScene scene, TimelinePlot plot, double x, double y) =>
        plot.TranslatePoint(new Point(x, y), scene.Window)!.Value;

    [Fact]
    public async Task A_click_on_the_plot_seeks_to_that_time()
    {
        var position = await InReplayAsync((scene, replay, plot) =>
        {
            // The view opens at Key start across 3 minutes: a click a third of the way in is one minute later.
            var point = InPlot(scene, plot, plot.Bounds.Width / 3, 80);
            scene.Window.MouseDown(point, MouseButton.Left);
            scene.Window.MouseUp(point, MouseButton.Left);
            return Task.FromResult(replay.Position);
        });

        position.Milliseconds.ShouldBeInRange(LogTime.KeyStart.Milliseconds + 59_600, LogTime.KeyStart.Milliseconds + 60_400);
    }

    [Fact]
    public async Task Dragging_the_plot_pans_the_view_and_does_not_seek()
    {
        var (start, position) = await InReplayAsync((scene, replay, plot) =>
        {
            // Drag right by a third of the plot's width: the view moves a minute earlier, but stops at the start of the Log.
            replay.Pan(TimeSpan.FromMinutes(5));
            var from = InPlot(scene, plot, plot.Bounds.Width / 2, 80);
            var to = InPlot(scene, plot, (plot.Bounds.Width / 2) + (plot.Bounds.Width / 3), 80);
            scene.Window.MouseDown(from, MouseButton.Left);
            scene.Window.MouseMove(new Point(from.X + 20, from.Y));
            scene.Window.MouseMove(to);
            scene.Window.MouseUp(to, MouseButton.Left);
            return Task.FromResult((replay.ViewStart, replay.Position));
        });

        start.Milliseconds.ShouldBeInRange(LogTime.KeyStart.Milliseconds + 239_600, LogTime.KeyStart.Milliseconds + 240_400);
        position.ShouldBe(LogTime.KeyStart);
    }

    [Fact]
    public async Task A_press_that_moves_under_four_pixels_is_still_a_click()
    {
        var position = await InReplayAsync((scene, replay, plot) =>
        {
            var down = InPlot(scene, plot, 300, 80);
            scene.Window.MouseDown(down, MouseButton.Left);
            scene.Window.MouseMove(new Point(down.X + 3, down.Y));
            scene.Window.MouseUp(new Point(down.X + 3, down.Y), MouseButton.Left);
            return Task.FromResult(replay.Position);
        });

        position.ShouldNotBe(LogTime.KeyStart);
    }

    [Fact]
    public async Task Space_plays_and_pauses_and_the_arrows_seek_five_seconds()
    {
        var (afterPlay, afterPause, afterRight, afterLeft) = await InReplayAsync((scene, replay, _) =>
        {
            scene.Window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
            var playing = replay.IsPlaying;
            scene.Window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
            var paused = !replay.IsPlaying;
            var before = replay.Position;
            scene.Window.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);
            var right = replay.Position - before;
            scene.Window.KeyPress(Key.Left, RawInputModifiers.None, PhysicalKey.ArrowLeft, null);
            var left = replay.Position - before;
            return Task.FromResult((playing, paused, right, left));
        });

        afterPlay.ShouldBeTrue();
        afterPause.ShouldBeTrue();
        afterRight.ShouldBe(TimeSpan.FromSeconds(5));
        afterLeft.ShouldBe(TimeSpan.Zero);
    }

    [Fact]
    public async Task The_back_arrow_returns_to_the_Library()
    {
        var onLibrary = await InReplayAsync((scene, replay, _) =>
        {
            replay.BackCommand.Execute(null);
            SnapshotInput.Settle();
            return Task.FromResult(ReferenceEquals(scene.Shell.CurrentScreen, scene.Shell.Library));
        });

        onLibrary.ShouldBeTrue();
    }
}
