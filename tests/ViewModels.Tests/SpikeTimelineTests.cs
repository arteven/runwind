using System.Collections.Immutable;
using Runwind.Core.Replay;
using Runwind.Core.Time;
using Runwind.ViewModels.Replay;
using Shouldly;

namespace Runwind.ViewModels.Tests;

// The Spike queries of the timeline, on Spikes made by hand.
public class SpikeTimelineTests
{
    private static LogTime Seconds(double seconds) => LogTime.FromSeconds(seconds);

    private static Spike Spike(double start, double end, params string[] abilities) => new(Seconds(start), Seconds(end), [.. abilities]);

    [Fact]
    public void A_Spike_in_the_first_seconds_lands_at_the_start_of_the_timeline()
    {
        SpikeTimeline.LandingOf(Spike(1, 6)).ShouldBe(LogTime.Zero);
        SpikeTimeline.LandingOf(Spike(10, 16)).ShouldBe(Seconds(7));
    }

    [Fact]
    public void Two_Spikes_whose_landing_points_are_within_half_a_second_are_one_step()
    {
        var timeline = new SpikeTimeline([Spike(1, 6), Spike(3.2, 8)]);

        // Both land on 0 s and 0.2 s, so from 1 s neither is ahead.
        timeline.Next(Seconds(0)).ShouldBeNull();
    }

    [Fact]
    public void The_Spikes_in_a_window_are_those_that_overlap_it()
    {
        var timeline = new SpikeTimeline([Spike(10, 20), Spike(30, 40), Spike(50, 60)]);

        timeline.Visible(Seconds(15), Seconds(35)).Select(spike => spike.Start).ShouldBe([Seconds(10), Seconds(30)]);
        timeline.Visible(Seconds(61), Seconds(70)).ShouldBeEmpty();
    }

    [Fact]
    public void A_chip_is_at_least_as_long_as_asked()
    {
        var timeline = new SpikeTimeline([Spike(10, 12)]);

        timeline.SpikeAt(Seconds(11), TimeSpan.FromSeconds(1))!.Start.ShouldBe(Seconds(10));
        timeline.SpikeAt(Seconds(14), TimeSpan.FromSeconds(5))!.Start.ShouldBe(Seconds(10)); // past the Spike, on its chip
        timeline.SpikeAt(Seconds(9.9), TimeSpan.FromSeconds(1)).ShouldBeNull();
        timeline.SpikeAt(Seconds(13), TimeSpan.FromSeconds(1)).ShouldBeNull();
    }

    [Theory]
    [InlineData(101, 100)]
    [InlineData(106.9, 100)] // on the first chip, before the second starts
    [InlineData(107, 107)]
    [InlineData(108, 107)] // both chips cover it, and the later is drawn on top
    [InlineData(113, 107)]
    public void Where_two_chips_overlap_the_later_one_drawn_on_top_is_hit(double time, double spikeStart)
    {
        var timeline = new SpikeTimeline([Spike(100, 102), Spike(107, 110)]);

        // Chips 12 s long: the first reaches to 112 s, over the start of the second.
        timeline.SpikeAt(Seconds(time), TimeSpan.FromSeconds(12))!.Start.ShouldBe(Seconds(spikeStart));
    }

    [Fact]
    public void The_tooltip_of_a_Spike_with_no_named_abilities_is_its_time_and_the_keys()
    {
        var tip = SpikeTimeline.TooltipOf(Spike(70, 76), hidden: []);

        tip.Title.ShouldBe("Spike 1:01–1:07");
        tip.Detail.ShouldBe("Previous / next: PgUp PgDn");
    }

    [Fact]
    public void There_is_nothing_to_step_to_without_Spikes()
    {
        SpikeTimeline.Empty.Next(LogTime.Zero).ShouldBeNull();
        SpikeTimeline.Empty.Previous(Seconds(100)).ShouldBeNull();
        SpikeTimeline.Empty.SpikeAt(Seconds(1), TimeSpan.FromSeconds(1)).ShouldBeNull();
    }
}
