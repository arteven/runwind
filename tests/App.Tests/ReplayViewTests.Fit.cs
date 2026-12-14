using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Runwind.App.Controls.Timeline;
using Runwind.App.Snapshots;
using Runwind.Core.Time;
using Runwind.ViewModels.Replay;
using Shouldly;

namespace Runwind.App.Tests;

// The timeline's rows grow into a window's spare height, in real (headless) windows. Its words keep their size.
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
    [InlineData(2560, 1440, 2)]
    public async Task Rows_grow_in_a_big_window_and_words_keep_their_size(double width, double height, double expected)
    {
        var (markScale, drawnScale, plotWidth) = await InReplayAsync((scene, replay, plot) =>
        {
            Resize(scene, width, height);
            return Task.FromResult((replay.Layout.MarkScale, ScaleOf(scene, plot), plot.Bounds.Width));
        });

        markScale.ShouldBe(expected, 0.01);
        drawnScale.ShouldBe(1, 0.01);
        plotWidth.ShouldBe(width - TimelineLayout.LabelWidth, 1);
    }

    [Fact]
    public async Task The_row_headers_buttons_stay_on_their_enlarged_rows()
    {
        var (button, row) = await InReplayAsync((scene, replay, plot) =>
        {
            Resize(scene, 2560, 1440);
            var expand = Named<Button>(scene.Window, "EnemyExpand");
            var centre = expand.TranslatePoint(new Point(0, expand.Bounds.Height / 2), scene.Window)!.Value.Y;
            var enemy = InPlot(scene, plot, 0, replay.Layout.TopOf(TimelineRow.Enemy) + (replay.Layout.Of(TimelineRow.Enemy).Height / 2)).Y;
            return Task.FromResult((centre, enemy));
        });

        button.ShouldBe(row, 1);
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
