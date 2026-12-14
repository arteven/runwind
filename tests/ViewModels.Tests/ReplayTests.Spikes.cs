using Runwind.Core.Replay;
using Runwind.Core.Time;
using Runwind.Testing;
using Runwind.ViewModels.Replay;
using Shouldly;

namespace Runwind.ViewModels.Tests;

// The Spikes of the Replay: the model's, the chips and the band, and stepping between them with PgUp / PgDn.
// Run A's Spikes are SampleLogs': twenty places, 80 s apart from 60 s, seven of them hit twice.
public partial class ReplayTests
{
    private static readonly TimeSpan ChipWidth = TimeSpan.FromSeconds(1);

    private static LogTime[] SpikeStarts => [.. SampleLogs.RunASpikePlaces.Select(Seconds)];

    [Fact]
    public async Task Run_A_has_20_Spikes_and_neither_healer_death_falls_inside_one()
    {
        var replay = await ReplayOfRunAAsync();

        var spikes = replay.Model.ShouldNotBeNull().Spikes;
        spikes.Select(spike => spike.Start).ShouldBe(SpikeStarts);
        replay.Spikes.All.ShouldBe(spikes);
        var deaths = EventsOf(replay).OfType<PartyEvent.Death>().ToList();
        deaths.Count.ShouldBe(2);
        deaths.ShouldAllBe(death => !spikes.Any(spike => death.Time >= spike.Start && death.Time <= spike.End));
    }

    [Fact]
    public async Task Two_Spikes_2_seconds_apart_count_as_one_as_long_as_both()
    {
        var replay = await ReplayOfRunAAsync();

        var spike = replay.Spikes.All.Single(spike => spike.Start == Seconds(140));

        spike.End.ShouldBe(Seconds(152));
    }

    [Fact]
    public async Task Next_steps_through_every_Spike_landing_3_seconds_before_it()
    {
        var replay = await ReplayOfRunAAsync();

        var landings = new List<LogTime>();
        for (var step = 0; step < 20; step++)
        {
            replay.NextSpikeCommand.Execute(null);
            landings.Add(replay.Position);
        }

        landings.ShouldBe([.. SpikeStarts.Select(start => start - TimeSpan.FromSeconds(3))]);
        replay.Note.IsShown.ShouldBeFalse();
    }

    [Fact]
    public async Task Previous_steps_back_from_the_playhead_to_a_Spike()
    {
        var replay = await ReplayOfRunAAsync();
        replay.SeekTo(Seconds(500));

        replay.PreviousSpikeCommand.Execute(null);
        replay.Position.ShouldBe(Seconds(457)); // the Spike at 460 s
        replay.PreviousSpikeCommand.Execute(null);
        replay.Position.ShouldBe(Seconds(377));
    }

    [Theory]
    [InlineData(56.4, 57, 0)] // More than half a second before the landing point: it is still ahead.
    [InlineData(56.6, 137, 0)]
    [InlineData(57.4, 137, 0)]
    [InlineData(57.6, 137, 57)] // More than half a second past it: previous goes back to it.
    public async Task A_Spike_step_skips_a_landing_point_within_half_a_second_of_the_playhead(double from, double next, double previous)
    {
        var replay = await ReplayOfRunAAsync();

        replay.SeekTo(Seconds(from));
        replay.NextSpikeCommand.Execute(null);
        replay.Position.ShouldBe(Seconds(next));

        replay.SeekTo(Seconds(from));
        replay.PreviousSpikeCommand.Execute(null);
        replay.Position.ShouldBe(previous == 0 ? Seconds(from) : Seconds(previous));
    }

    [Fact]
    public async Task A_Spike_step_keeps_the_play_state_the_zoom_and_brings_the_view_to_where_it_lands()
    {
        var replay = await ReplayOfRunAAsync();
        var span = replay.ViewSpan;
        replay.SeekTo(Seconds(900));
        replay.TogglePlayCommand.Execute(null);

        replay.NextSpikeCommand.Execute(null);

        replay.IsPlaying.ShouldBeTrue();
        replay.Position.ShouldBe(Seconds(937));
        replay.ViewSpan.ShouldBe(span);
        replay.Position.ShouldBeInRange(replay.ViewStart, replay.ViewStart + replay.ViewSpan);

        replay.TogglePlayCommand.Execute(null);
        replay.PreviousSpikeCommand.Execute(null);
        replay.IsPlaying.ShouldBeFalse();
        replay.Position.ShouldBe(Seconds(857));
        replay.Position.ShouldBeInRange(replay.ViewStart, replay.ViewStart + replay.ViewSpan);
    }

    [Fact]
    public async Task At_either_end_of_the_Spikes_nothing_moves_and_a_note_fades()
    {
        var replay = await ReplayOfRunAAsync();

        replay.PreviousSpikeCommand.Execute(null);

        replay.Position.ShouldBe(LogTime.KeyStart);
        replay.Note.IsShown.ShouldBeTrue();
        replay.Note.Text.ShouldBe("No earlier Spike");
        _harness.Time.Advance(TimeSpan.FromMilliseconds(1600));
        replay.Note.IsShown.ShouldBeFalse();

        replay.SeekTo(Seconds(1600));
        replay.NextSpikeCommand.Execute(null);
        replay.Position.ShouldBe(Seconds(1600));
        replay.Note.IsShown.ShouldBeTrue();
        replay.Note.Text.ShouldBe("No later Spike");
    }

    [Fact]
    public async Task A_step_leaves_the_selected_death_or_Near_death_alone()
    {
        var replay = await ReplayOfRunAAsync();
        replay.NextEventCommand.Execute(null);
        var selected = replay.Selected.ShouldNotBeNull();

        replay.NextSpikeCommand.Execute(null);

        replay.Selected.ShouldBe(selected);
    }

    [Fact]
    public async Task A_chip_click_lands_3_seconds_before_the_Spike_wherever_on_the_chip_it_falls()
    {
        var replay = await ReplayOfRunAAsync();

        // The Spike at 140 s lasts until 152 s.
        foreach (var at in new[] { 140.0, 146, 151.9 })
        {
            replay.SeekTo(Seconds(100));
            replay.ClickSpikeChip(Seconds(at), ChipWidth).ShouldBeTrue();
            replay.Position.ShouldBe(Seconds(137));
        }
    }

    [Fact]
    public async Task A_chip_click_keeps_the_play_state()
    {
        var replay = await ReplayOfRunAAsync();
        replay.TogglePlayCommand.Execute(null);

        replay.ClickSpikeChip(Seconds(142), ChipWidth).ShouldBeTrue();
        replay.IsPlaying.ShouldBeTrue();
        replay.TogglePlayCommand.Execute(null);

        replay.ClickSpikeChip(Seconds(222), ChipWidth).ShouldBeTrue();
        replay.IsPlaying.ShouldBeFalse();
        replay.Position.ShouldBe(Seconds(217));
    }

    [Fact]
    public async Task A_click_on_the_axis_off_a_chip_is_not_a_chip_click()
    {
        var replay = await ReplayOfRunAAsync();

        replay.ClickSpikeChip(Seconds(100), ChipWidth).ShouldBeFalse();

        replay.Position.ShouldBe(LogTime.KeyStart);
    }

    [Fact]
    public async Task A_chip_a_few_pixels_wide_is_still_hit_over_its_minimum_width()
    {
        var replay = await ReplayOfRunAAsync();

        // The Spike at 60 s lasts 5 s: with a chip that must be at least 8 s wide, it reaches 68 s.
        replay.ClickSpikeChip(Seconds(67), TimeSpan.FromSeconds(8)).ShouldBeTrue();
        replay.Position.ShouldBe(Seconds(57));
        replay.ClickSpikeChip(Seconds(69), TimeSpan.FromSeconds(8)).ShouldBeFalse();
    }

    [Fact]
    public async Task A_chip_s_tooltip_names_the_time_the_top_abilities_and_the_keys()
    {
        var replay = await ReplayOfRunAAsync();

        var tip = replay.HitTest(TimelineRow.Axis, Plot(replay), Seconds(145)).ShouldNotBeNull();

        // 140 s to 152 s, from Key start at 9 s.
        tip.Title.ShouldBe("Spike 2:11–2:23");
        tip.Detail.ShouldBe("Primal Roar\nSavage Rend\nPrevious / next: PgUp PgDn");
        replay.HitTest(TimelineRow.Axis, Plot(replay), Seconds(100)).ShouldBeNull();
    }

    [Fact]
    public async Task A_new_Near_death_threshold_keeps_the_Spikes_in_the_rebuilt_Run()
    {
        var replay = await ReplayOfRunAAsync();

        await ChooseNearDeathAtAsync(replay, 5);

        replay.Spikes.All.Length.ShouldBe(20);
        replay.NextSpikeCommand.Execute(null);
        replay.Position.ShouldBe(Seconds(57));
    }
}
