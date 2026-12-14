using Runwind.Core.Settings;
using Runwind.Core.Time;
using Runwind.ViewModels.Replay;
using Shouldly;

namespace Runwind.ViewModels.Tests;

// The pure rules of zoom and pan: how far the view goes, what stays put as it zooms, what the wheel
// means and what a press on the Run overview takes hold of.
public class TimelineZoomTests
{
    // A Run of 1000 s, so the widest view is 1020 s.
    private static readonly LogTime End = new(1_000_000);

    private static TimelineWindow Window(long start, long span) => new(new LogTime(start), TimeSpan.FromMilliseconds(span));

    [Theory]
    [InlineData(1, 5_000)]
    [InlineData(5_000, 5_000)]
    [InlineData(180_000, 180_000)]
    [InlineData(1_020_000, 1_020_000)]
    [InlineData(5_000_000, 1_020_000)]
    public void The_span_stops_at_5_seconds_and_at_the_whole_Run_and_2_percent(long wanted, long expected)
    {
        TimelineZoom.ClampSpan(TimeSpan.FromMilliseconds(wanted), End).ShouldBe(TimeSpan.FromMilliseconds(expected));
    }

    [Theory]
    [InlineData(-50_000, 0)]
    [InlineData(300_000, 300_000)]
    [InlineData(999_000, 820_000)]
    public void The_view_stays_inside_the_Run(long wanted, long expected)
    {
        TimelineZoom.Clamp(Window(wanted, 180_000), End).ShouldBe(Window(expected, 180_000));
    }

    [Fact]
    public void A_view_wider_than_the_Run_holds_the_Run_in_its_middle()
    {
        TimelineZoom.Clamp(Window(400_000, 1_020_000), End).ShouldBe(Window(-10_000, 1_020_000));
    }

    [Fact]
    public void Zooming_keeps_the_anchor_where_it_is_on_screen()
    {
        // The anchor is a quarter of the way in, before and after.
        var zoomed = TimelineZoom.Zoom(Window(100_000, 200_000), 0.5, new LogTime(150_000), End);

        zoomed.ShouldBe(Window(125_000, 100_000));
    }

    [Fact]
    public void Zooming_against_an_edge_of_the_Run_gives_up_the_anchor_for_the_edge()
    {
        TimelineZoom.Zoom(Window(0, 100_000), 2, new LogTime(50_000), End).ShouldBe(Window(0, 200_000));
    }

    [Fact]
    public void Dragging_the_start_edge_keeps_the_end_where_it_is()
    {
        TimelineZoom.Drag(OverviewPart.StartEdge, Window(100_000, 200_000), TimeSpan.FromSeconds(50), End)
            .ShouldBe(Window(150_000, 150_000));

        // Past the other edge it stops at the narrowest view.
        TimelineZoom.Drag(OverviewPart.StartEdge, Window(100_000, 200_000), TimeSpan.FromSeconds(500), End)
            .ShouldBe(Window(295_000, 5_000));
    }

    [Fact]
    public void Dragging_the_end_edge_keeps_the_start_where_it_is()
    {
        TimelineZoom.Drag(OverviewPart.EndEdge, Window(100_000, 200_000), TimeSpan.FromSeconds(-50), End)
            .ShouldBe(Window(100_000, 150_000));

        TimelineZoom.Drag(OverviewPart.EndEdge, Window(100_000, 200_000), TimeSpan.FromSeconds(-500), End)
            .ShouldBe(Window(100_000, 5_000));
    }

    [Fact]
    public void An_edge_dragged_past_an_end_of_the_Run_stops_there_and_the_other_edge_stays()
    {
        TimelineZoom.Drag(OverviewPart.EndEdge, Window(100_000, 200_000), TimeSpan.FromSeconds(5000), End)
            .ShouldBe(Window(100_000, 900_000));
        TimelineZoom.Drag(OverviewPart.StartEdge, Window(700_000, 200_000), TimeSpan.FromSeconds(-5000), End)
            .ShouldBe(Window(0, 900_000));

        // The widest view is already past both ends: pulling outwards changes nothing.
        TimelineZoom.Drag(OverviewPart.EndEdge, Window(-10_000, 1_020_000), TimeSpan.FromSeconds(50), End)
            .ShouldBe(Window(-10_000, 1_020_000));
        TimelineZoom.Drag(OverviewPart.StartEdge, Window(-10_000, 1_020_000), TimeSpan.FromSeconds(-50), End)
            .ShouldBe(Window(-10_000, 1_020_000));
    }

    [Fact]
    public void Dragging_the_window_moves_it_and_keeps_its_span()
    {
        TimelineZoom.Drag(OverviewPart.Window, Window(100_000, 200_000), TimeSpan.FromSeconds(50), End)
            .ShouldBe(Window(150_000, 200_000));
        TimelineZoom.Drag(OverviewPart.Window, Window(100_000, 200_000), TimeSpan.FromSeconds(5000), End)
            .ShouldBe(Window(800_000, 200_000));
    }

    // The wheel: up (positive) zooms in or goes earlier.
    [Theory]
    [InlineData(MouseWheelMode.Zooms, 0, 1, false, false, true, 1)]
    [InlineData(MouseWheelMode.Zooms, 0, -1, false, false, true, -1)]
    [InlineData(MouseWheelMode.Zooms, 0, 1, true, false, false, 1)]
    [InlineData(MouseWheelMode.Zooms, 0, 1, false, true, true, 1)]
    [InlineData(MouseWheelMode.Pans, 0, 1, false, false, false, 1)]
    [InlineData(MouseWheelMode.Pans, 0, 1, false, true, true, 1)]
    [InlineData(MouseWheelMode.Pans, 0, 1, true, false, true, 1)]
    // A horizontal wheel pans either way.
    [InlineData(MouseWheelMode.Zooms, 1, 0, false, false, false, 1)]
    [InlineData(MouseWheelMode.Pans, -1, 0, false, false, false, -1)]
    // Some platforms turn Shift+wheel sideways themselves: it is still Shift+wheel.
    [InlineData(MouseWheelMode.Zooms, 1, 0, true, false, false, 1)]
    [InlineData(MouseWheelMode.Pans, 1, 0, true, false, true, 1)]
    public void The_wheel_zooms_or_pans_by_what_the_setting_says(MouseWheelMode mode, double deltaX, double deltaY, bool shift, bool ctrl, bool zooms, double notches)
    {
        TimelineWheel.Read(deltaX, deltaY, shift, ctrl, mode).ShouldBe(new WheelStep(zooms, notches));
    }

    // The overview strip is 1000 px for the 1000 s Run: a pixel a second.
    private static readonly TimelineViewport Strip = new(LogTime.Zero, TimeSpan.FromSeconds(1000), 1000);

    [Theory]
    [InlineData(100, OverviewPart.Outside)]
    [InlineData(197, OverviewPart.StartEdge)]
    [InlineData(202, OverviewPart.StartEdge)]
    [InlineData(300, OverviewPart.Window)]
    [InlineData(398, OverviewPart.EndEdge)]
    [InlineData(403, OverviewPart.EndEdge)]
    [InlineData(410, OverviewPart.Outside)]
    public void A_press_on_the_overview_takes_the_window_an_edge_or_neither(double x, OverviewPart expected)
    {
        OverviewGesture.PartAt(x, Strip, Window(200_000, 200_000)).ShouldBe(expected);
    }

    [Theory]
    [InlineData(294, OverviewPart.StartEdge)]
    [InlineData(301, OverviewPart.Window)]
    [InlineData(308, OverviewPart.EndEdge)]
    public void A_window_a_few_pixels_wide_can_still_be_moved_and_resized(double x, OverviewPart expected)
    {
        // 5 s is 5 px: the window is taken hold of as if it were 12 px wide.
        OverviewGesture.PartAt(x, Strip, Window(298_000, 5_000)).ShouldBe(expected);
    }

    [Fact]
    public void A_window_that_holds_the_whole_Run_has_edges_to_zoom_by_and_nothing_to_pan()
    {
        var whole = Window(-10_000, 1_020_000);

        OverviewGesture.PartAt(1, Strip, whole).ShouldBe(OverviewPart.StartEdge);
        OverviewGesture.PartAt(500, Strip, whole).ShouldBe(OverviewPart.Outside);
        OverviewGesture.PartAt(999, Strip, whole).ShouldBe(OverviewPart.EndEdge);
    }

    [Fact]
    public void A_drag_of_the_window_is_measured_from_where_it_was_pressed()
    {
        var gesture = new OverviewGesture();
        var view = Window(200_000, 200_000);

        gesture.Press(300, Strip, view);

        gesture.Move(320).ShouldBe(new OverviewDrag(OverviewPart.Window, view, TimeSpan.FromSeconds(20)));
        gesture.Move(290).ShouldBe(new OverviewDrag(OverviewPart.Window, view, TimeSpan.FromSeconds(-10)));
        gesture.Release(290).ShouldBeNull();
        gesture.Move(500).ShouldBeNull();
    }

    [Fact]
    public void A_press_outside_the_window_seeks_where_it_is_let_go_and_drags_nothing()
    {
        var gesture = new OverviewGesture();

        gesture.Press(700, Strip, Window(200_000, 200_000));

        gesture.Move(710).ShouldBeNull();
        gesture.Release(710).ShouldBe(new LogTime(710_000));
    }

    [Theory]
    [InlineData(1, 1_000)]
    [InlineData(999, 999_000)]
    public void With_the_whole_Run_in_view_a_click_on_an_edge_seeks_and_a_drag_of_it_zooms(double x, long expected)
    {
        var gesture = new OverviewGesture();
        var whole = Window(-10_000, 1_020_000);

        gesture.Press(x, Strip, whole);
        gesture.Move(x + 2).ShouldBeNull();
        gesture.Release(x).ShouldBe(new LogTime(expected));

        gesture.Press(x, Strip, whole);
        gesture.Move(x + 20).ShouldNotBeNull();
        gesture.Release(x + 20).ShouldBeNull();
    }

    [Fact]
    public void A_click_on_the_window_or_its_edge_does_nothing()
    {
        var gesture = new OverviewGesture();

        gesture.Press(300, Strip, Window(200_000, 200_000));
        gesture.Move(302).ShouldBeNull();
        gesture.Release(302).ShouldBeNull();

        gesture.Press(200, Strip, Window(200_000, 200_000));
        gesture.Release(200).ShouldBeNull();
    }

    // 5 s is 5 px, drawn from 298 to 303, and is taken hold of from about 290 to 310.
    [Theory]
    [InlineData(292, 292_000)]
    [InlineData(297, 297_000)]
    [InlineData(304, 304_000)]
    [InlineData(309, 309_000)]
    public void A_click_beside_a_narrow_window_seeks_though_a_drag_from_there_takes_the_window(double x, long expected)
    {
        var gesture = new OverviewGesture();
        var narrow = Window(298_000, 5_000);

        gesture.Press(x, Strip, narrow);
        gesture.Release(x).ShouldBe(new LogTime(expected));

        gesture.Press(x, Strip, narrow);
        gesture.Move(x + 20).ShouldNotBeNull();
        gesture.Release(x + 20).ShouldBeNull();
    }

    [Theory]
    [InlineData(298)]
    [InlineData(303)]
    public void A_click_on_a_narrow_window_does_nothing(double x)
    {
        var gesture = new OverviewGesture();

        gesture.Press(x, Strip, Window(298_000, 5_000));

        gesture.Release(x).ShouldBeNull();
    }

    // On 100 px the same 5 s is half a pixel at 29.8, and is drawn 3 px wide.
    [Fact]
    public void A_click_on_a_window_drawn_wider_than_its_time_does_nothing()
    {
        var gesture = new OverviewGesture();
        var strip = Strip with { WidthPx = 100 };

        gesture.Press(32, strip, Window(298_000, 5_000));

        gesture.Release(32).ShouldBeNull();
    }

    [Fact]
    public void A_cancelled_press_neither_drags_nor_seeks()
    {
        var gesture = new OverviewGesture();
        gesture.Press(700, Strip, Window(200_000, 200_000));

        gesture.Cancel();

        gesture.Release(700).ShouldBeNull();
    }

    [Fact]
    public void Frame_ticks_appear_once_a_60th_of_a_second_is_3_pixels()
    {
        // 1100 px over 6.2 s is under 3 px a frame; over 6 s it is over.
        TimelineAxis.FrameTicks(new TimelineViewport(new LogTime(9000), TimeSpan.FromSeconds(6.2), 1100)).ShouldBeEmpty();

        var frames = TimelineAxis.FrameTicks(new TimelineViewport(new LogTime(9000), TimeSpan.FromSeconds(1), 1100));

        frames.Count.ShouldBe(61);
        frames[0].ShouldBe(new LogTime(9000));
        frames[1].ShouldBe(new LogTime(9017));
        frames[60].ShouldBe(new LogTime(10_000));
    }

    [Theory]
    [InlineData(5_000, "0:00.0,0:00.5,0:01.0")]
    [InlineData(9_000, "0:00.0,0:01.0,0:02.0")]
    [InlineData(12_000, "0:00,0:01,0:02")]
    [InlineData(30_000, "0:00,0:05,0:10")]
    [InlineData(1_800_000, "0:00,5:00,10:00")]
    public void Axis_steps_go_from_half_a_second_to_five_minutes_with_tenths_under_10_seconds(long span, string firstLabels)
    {
        var ticks = TimelineAxis.Ticks(new TimelineViewport(LogTime.KeyStart, TimeSpan.FromMilliseconds(span), 1100));

        string.Join(',', ticks.Take(3).Select(tick => tick.Label)).ShouldBe(firstLabels);
    }
}
