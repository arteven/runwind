using System.Collections.Immutable;
using Runwind.Core.Replay;
using Runwind.Core.Time;
using Runwind.ViewModels.Replay;
using Shouldly;

namespace Runwind.ViewModels.Tests;

// The timeline's pure parts: how times read, where the ticks go, which Pulls are in a window and
// what a press on the plot means.
public class TimelineTests
{
    private const string Minus = "−";

    [Theory]
    [InlineData(0, Minus + "0:09")]
    [InlineData(9000, "0:00")]
    [InlineData(10_000, "0:01")]
    [InlineData(4_000, Minus + "0:05")]
    [InlineData(611_000, "10:02")]
    [InlineData(3_609_000, "1:00:00")]
    public void The_axis_counts_from_Key_start(long logMilliseconds, string expected)
    {
        ReplayTime.Axis(new LogTime(logMilliseconds)).ShouldBe(expected);
    }

    [Theory]
    [InlineData(611_400, "10:02.4")]
    [InlineData(9000, "0:00.0")]
    [InlineData(5_500, Minus + "0:03.5")]
    [InlineData(611_499, "10:02.4")]
    public void The_clock_shows_tenths_cut_not_rounded(long logMilliseconds, string expected)
    {
        ReplayTime.Clock(new LogTime(logMilliseconds)).ShouldBe(expected);
    }

    [Fact]
    public void The_total_and_a_length_read_as_minutes_and_seconds()
    {
        ReplayTime.Total(TimeSpan.FromSeconds(1676)).ShouldBe("27:56");
        ReplayTime.Length(TimeSpan.FromSeconds(88)).ShouldBe("1:28");
    }

    [Fact]
    public void The_viewport_converts_between_time_and_pixels()
    {
        var viewport = new TimelineViewport(new LogTime(9000), TimeSpan.FromMinutes(3), 1800);

        viewport.PxPerMs.ShouldBe(0.01);
        viewport.XOf(new LogTime(9000)).ShouldBe(0);
        viewport.XOf(new LogTime(19_000)).ShouldBe(100);
        viewport.TimeAt(100).ShouldBe(new LogTime(19_000));
        viewport.End.ShouldBe(new LogTime(189_000));
        viewport.LengthOf(4).ShouldBe(TimeSpan.FromMilliseconds(400));
        viewport.Contains(new LogTime(189_000)).ShouldBeTrue();
        viewport.Contains(new LogTime(189_001)).ShouldBeFalse();
    }

    [Fact]
    public void A_viewport_with_no_width_converts_nothing_and_does_not_divide_by_zero()
    {
        var viewport = new TimelineViewport(new LogTime(9000), TimeSpan.FromMinutes(3), 0);

        viewport.TimeAt(50).ShouldBe(new LogTime(9000));
        TimelineAxis.Ticks(viewport).ShouldBeEmpty();
    }

    [Fact]
    public void Axis_ticks_fall_on_whole_steps_from_Key_start_with_room_for_their_labels()
    {
        var viewport = new TimelineViewport(new LogTime(9000), TimeSpan.FromMinutes(3), 1000);

        var ticks = TimelineAxis.Ticks(viewport);

        ticks.First().ShouldBe(new AxisTick(new LogTime(9000), "0:00"));
        ticks.Zip(ticks.Skip(1)).ShouldAllBe(pair => viewport.XOf(pair.Second.Time) - viewport.XOf(pair.First.Time) >= TimelineAxis.MinTickGapPx);
        ticks.ShouldAllBe(tick => viewport.Contains(tick.Time));
        ticks.Select(tick => tick.Label).ShouldBe(["0:00", "0:30", "1:00", "1:30", "2:00", "2:30", "3:00"]);
    }

    [Fact]
    public void Axis_ticks_start_at_the_first_step_inside_the_view()
    {
        var viewport = new TimelineViewport(new LogTime(0), TimeSpan.FromSeconds(60), 1200);

        TimelineAxis.Ticks(viewport).First().Label.ShouldBe(Minus + "0:05");
    }

    private static readonly ImmutableArray<Pull> Pulls =
    [
        new(1, PullKind.Trash, "A", new LogTime(10_000), new LogTime(20_000), []),
        new(2, PullKind.Boss, "B", new LogTime(30_000), new LogTime(60_000), []),
        new(3, PullKind.Trash, "", new LogTime(70_000), new LogTime(80_000), []),
    ];

    [Fact]
    public void Only_the_Pulls_that_overlap_the_window_are_visible()
    {
        var strip = new PullStrip(Pulls);

        strip.Visible(new LogTime(0), new LogTime(5_000)).ShouldBeEmpty();
        strip.Visible(new LogTime(15_000), new LogTime(35_000)).Select(pull => pull.Number).ShouldBe([1, 2]);
        strip.Visible(new LogTime(60_000), new LogTime(70_000)).ShouldBeEmpty();
        strip.Visible(new LogTime(0), new LogTime(1_000_000)).Count.ShouldBe(3);
        PullStrip.Empty.Visible(new LogTime(0), new LogTime(1_000_000)).ShouldBeEmpty();
    }

    [Fact]
    public void A_time_inside_a_Pull_hits_it_and_one_just_outside_hits_within_the_tolerance()
    {
        var strip = new PullStrip(Pulls);

        strip.PullAt(new LogTime(45_000), TimeSpan.Zero)!.Number.ShouldBe(2);
        strip.PullAt(new LogTime(25_000), TimeSpan.Zero).ShouldBeNull();
        strip.PullAt(new LogTime(27_000), TimeSpan.FromSeconds(4))!.Number.ShouldBe(2);
        strip.PullAt(new LogTime(25_000), TimeSpan.FromSeconds(6))!.Number.ShouldBe(1);
    }

    [Fact]
    public void A_Pull_the_Log_did_not_name_is_called_by_its_number()
    {
        PullStrip.DisplayName(Pulls[2]).ShouldBe("Pull 3");
        PullStrip.TooltipOf(Pulls[2]).Title.ShouldBe("Pull 3");
    }

    [Fact]
    public void The_rows_share_one_layout_for_the_headers_and_the_plot()
    {
        TimelineLayout.TopOf(TimelineRow.Axis).ShouldBe(0);
        TimelineLayout.TopOf(TimelineRow.Pulls).ShouldBe(TimelineLayout.Of(TimelineRow.Axis).Height);
        TimelineLayout.RowAt(TimelineLayout.TopOf(TimelineRow.Pulls) + 1)!.Row.ShouldBe(TimelineRow.Pulls);
        TimelineLayout.RowAt(10_000).ShouldBeNull();
    }

    [Fact]
    public void A_press_that_moves_under_four_pixels_is_a_click()
    {
        var gesture = new TimelineGesture();

        gesture.Press(100);
        gesture.Move(102).ShouldBe(0);
        gesture.Move(103.9).ShouldBe(0);

        gesture.Release().ShouldBeTrue();
    }

    [Fact]
    public void A_press_that_moves_four_pixels_or_more_is_a_drag_that_pans_by_what_it_moved()
    {
        var gesture = new TimelineGesture();

        gesture.Press(100);
        gesture.Move(110).ShouldBe(10);
        gesture.Move(115).ShouldBe(5);
        gesture.Move(100).ShouldBe(-15);

        gesture.IsDragging.ShouldBeTrue();
        gesture.Release().ShouldBeFalse();
    }

    [Fact]
    public void A_drag_that_comes_back_to_where_it_started_is_still_a_drag()
    {
        var gesture = new TimelineGesture();
        gesture.Press(100);
        gesture.Move(120);

        gesture.Move(100);

        gesture.Release().ShouldBeFalse();
    }

    [Fact]
    public void Moving_with_nothing_pressed_pans_nothing_and_a_cancelled_press_is_not_a_click()
    {
        var gesture = new TimelineGesture();
        gesture.Move(500).ShouldBe(0);

        gesture.Press(100);
        gesture.Cancel();

        gesture.Release().ShouldBeFalse();
    }

    [Fact]
    public void A_new_press_starts_clean_after_a_drag()
    {
        var gesture = new TimelineGesture();
        gesture.Press(0);
        gesture.Move(50);
        gesture.Release();

        gesture.Press(300);

        gesture.IsDragging.ShouldBeFalse();
        gesture.Release().ShouldBeTrue();
    }
}
