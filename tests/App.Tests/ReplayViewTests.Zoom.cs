using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Runwind.App.Controls.Timeline;
using Runwind.App.Snapshots;
using Runwind.Core.Settings;
using Runwind.Core.Time;
using Runwind.ViewModels.Replay;
using Shouldly;

namespace Runwind.App.Tests;

// The keys, the wheel and the Run overview's pointer reach the ViewModel.
public partial class ReplayViewTests
{
    private static RunOverviewStrip Overview(SnapshotScene scene) =>
        scene.Window.GetVisualDescendants().OfType<RunOverviewStrip>().Single();

    // The point on the Run overview over a time of the Run.
    private static Point OnOverview(SnapshotScene scene, ReplayViewModel replay, LogTime time)
    {
        var strip = Overview(scene);
        var x = strip.Bounds.Width * time.Milliseconds / replay.Model!.End.Milliseconds;
        return strip.TranslatePoint(new Point(x, strip.Bounds.Height / 2), scene.Window)!.Value;
    }

    private static void Drag(SnapshotScene scene, Point from, Point to)
    {
        scene.Window.MouseMove(from);
        scene.Window.MouseDown(from, MouseButton.Left);
        scene.Window.MouseMove(to);
        scene.Window.MouseUp(to, MouseButton.Left);
    }

    [Fact]
    public async Task The_wheel_over_the_plot_zooms_at_the_cursor_and_with_Shift_pans()
    {
        var (zoomed, under, after, panned) = await InReplayAsync((scene, replay, plot) =>
        {
            replay.Pan(TimeSpan.FromMinutes(5));
            var point = InPlot(scene, plot, plot.Bounds.Width / 4, 80);
            var before = replay.ViewStart + (replay.ViewSpan / 4);
            scene.Window.MouseWheel(point, new Vector(0, 1), RawInputModifiers.None);
            var span = replay.ViewSpan;
            var later = replay.ViewStart + (replay.ViewSpan / 4);
            var start = replay.ViewStart;
            scene.Window.MouseWheel(point, new Vector(0, -1), RawInputModifiers.Shift);
            return Task.FromResult((span, before, later, replay.ViewStart - start));
        });

        zoomed.ShouldBeLessThan(TimeSpan.FromMinutes(3));
        (after - under).Duration().ShouldBeLessThan(TimeSpan.FromMilliseconds(500));
        panned.ShouldBeGreaterThan(TimeSpan.Zero);
    }

    [Theory]
    [InlineData(Key.OemPlus, RawInputModifiers.None, PhysicalKey.Equal)]
    [InlineData(Key.OemPlus, RawInputModifiers.Shift, PhysicalKey.Equal)]
    [InlineData(Key.Add, RawInputModifiers.None, PhysicalKey.NumPadAdd)]
    public async Task Plus_zooms_in_and_minus_out_and_0_shows_the_whole_Run(Key plus, RawInputModifiers modifiers, PhysicalKey physical)
    {
        var (zoomedIn, zoomedOut, whole) = await InReplayAsync((scene, replay, _) =>
        {
            scene.Window.KeyPress(plus, modifiers, physical, null);
            var first = replay.ViewSpan;
            scene.Window.KeyPress(Key.OemMinus, RawInputModifiers.None, PhysicalKey.Minus, null);
            var second = replay.ViewSpan;
            scene.Window.KeyPress(Key.D0, RawInputModifiers.None, PhysicalKey.Digit0, null);
            return Task.FromResult((first, second, replay.View.Contains(LogTime.Zero) && replay.View.Contains(replay.Model!.End)));
        });

        zoomedIn.ShouldBe(TimeSpan.FromMinutes(2));
        zoomedOut.ShouldBe(TimeSpan.FromMinutes(3));
        whole.ShouldBeTrue();
    }

    [Fact]
    public async Task Dragging_the_overview_s_window_pans_and_dragging_its_edge_zooms()
    {
        var (panned, span, zoomed, position) = await InReplayAsync((scene, replay, _) =>
        {
            var view = replay.View;
            var middle = view.Start + (view.Span / 2);
            var minute = TimeSpan.FromMinutes(5);
            Drag(scene, OnOverview(scene, replay, middle), OnOverview(scene, replay, middle + minute));
            var moved = replay.ViewStart - view.Start;
            var kept = replay.ViewSpan;

            Drag(scene, OnOverview(scene, replay, replay.View.End), OnOverview(scene, replay, replay.View.End + minute));
            return Task.FromResult((moved, kept, replay.ViewSpan, replay.Position));
        });

        panned.ShouldBeInRange(TimeSpan.FromSeconds(297), TimeSpan.FromSeconds(303));
        span.ShouldBe(TimeSpan.FromMinutes(3));
        zoomed.ShouldBeInRange(TimeSpan.FromSeconds(477), TimeSpan.FromSeconds(483));
        position.ShouldBe(LogTime.KeyStart);
    }

    [Fact]
    public async Task Letting_go_of_the_overview_s_edge_brings_a_following_Scroll_back_to_the_playhead()
    {
        var across = await InReplayAsync((scene, replay, _) =>
        {
            replay.SetFollowCommand.Execute(FollowMode.Scroll);
            replay.SeekTo(new LogTime(600_000));
            Drag(scene, OnOverview(scene, replay, replay.View.End), OnOverview(scene, replay, replay.View.End + TimeSpan.FromMinutes(5)));
            return Task.FromResult((replay.Position - replay.ViewStart) / replay.ViewSpan);
        });

        across.ShouldBe(0.3, 0.001);
    }

    [Fact]
    public async Task A_click_on_the_overview_outside_the_window_seeks_there_and_the_keys_go_on_working()
    {
        var (position, inView, playing) = await InReplayAsync((scene, replay, _) =>
        {
            var point = OnOverview(scene, replay, new LogTime(1_200_000));
            Drag(scene, point, point);
            var landed = replay.Position;
            var shown = replay.View.Contains(landed);
            scene.Window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
            return Task.FromResult((landed, shown, replay.IsPlaying));
        });

        position.Milliseconds.ShouldBeInRange(1_197_000, 1_203_000);
        inView.ShouldBeTrue();
        playing.ShouldBeTrue();
    }

    // A pixel of a 5 s view is only a few milliseconds: moves added up one by one would drift from the pointer.
    [Fact]
    public async Task A_slow_drag_at_the_narrowest_zoom_keeps_the_grabbed_time_under_the_pointer()
    {
        var (moved, expected) = await InReplayAsync((scene, replay, plot) =>
        {
            replay.Pan(TimeSpan.FromMinutes(5));
            while (replay.ViewSpan > TimelineZoom.Narrowest)
            {
                replay.ZoomInCommand.Execute(null);
            }

            var start = replay.ViewStart;
            var from = InPlot(scene, plot, 600, 80);
            scene.Window.MouseDown(from, MouseButton.Left);
            for (var step = 1; step <= 500; step++)
            {
                scene.Window.MouseMove(new Point(from.X - step, from.Y));
            }

            scene.Window.MouseUp(new Point(from.X - 500, from.Y), MouseButton.Left);
            return Task.FromResult((replay.ViewStart - start, TimelineZoom.Narrowest * (500 / plot.Bounds.Width)));
        });

        (moved - expected).Duration().ShouldBeLessThan(TimeSpan.FromMilliseconds(3));
    }
}
