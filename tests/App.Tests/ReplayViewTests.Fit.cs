using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Runwind.App.Controls.Timeline;
using Runwind.App.Snapshots;
using Runwind.Core.Time;
using Shouldly;

namespace Runwind.App.Tests;

// The timeline grows into a window's spare height, in real (headless) windows.
public partial class ReplayViewTests
{
    // How many window pixels one of the timeline's own takes.
    private static double ScaleOf(SnapshotScene scene, TimelinePlot plot) => (InPlot(scene, plot, 0, 100).Y - InPlot(scene, plot, 0, 0).Y) / 100;

    private static void Resize(SnapshotScene scene, double width, double height)
    {
        scene.Window.Width = width;
        scene.Window.Height = height;
        SnapshotInput.Settle();
    }

    [Theory]
    [InlineData(1280, 720, 1)] // the boards' size
    [InlineData(2560, 1440, 2)] // twice as wide, with height to spare: never more than twice
    [InlineData(1920, 1440, 1.5)] // the plot is never narrower than on the boards
    [InlineData(1280, 1440, 1)]
    public async Task The_timeline_is_drawn_larger_in_a_window_with_room_for_it(double width, double height, double expected)
    {
        var (scale, right) = await InReplayAsync((scene, _, plot) =>
        {
            Resize(scene, width, height);
            return Task.FromResult((ScaleOf(scene, plot), InPlot(scene, plot, plot.Bounds.Width, 0).X));
        });

        scale.ShouldBe(expected, 0.01);
        right.ShouldBe(width, 1);
    }

    [Fact]
    public async Task A_click_on_an_enlarged_timeline_seeks_to_the_time_under_the_pointer()
    {
        var position = await InReplayAsync((scene, replay, plot) =>
        {
            Resize(scene, 2560, 1440);
            var point = InPlot(scene, plot, plot.Bounds.Width / 3, 80);
            scene.Window.MouseDown(point, MouseButton.Left);
            scene.Window.MouseUp(point, MouseButton.Left);
            return Task.FromResult(replay.Position);
        });

        position.Milliseconds.ShouldBeInRange(LogTime.KeyStart.Milliseconds + 59_600, LogTime.KeyStart.Milliseconds + 60_400);
    }
}
