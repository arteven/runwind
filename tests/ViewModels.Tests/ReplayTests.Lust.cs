using Runwind.Core.Replay;
using Runwind.Core.Time;
using Runwind.Testing;
using Runwind.ViewModels.Replay;
using Shouldly;

namespace Runwind.ViewModels.Tests;

// The Lust windows of the Replay, which only game data finds: the model's, the tags and their tooltips. Run A's
// are SampleLogs': the party is Sated at 40 s, 711.5 s (the board's "Lust 11:42") and 1350 s.
public partial class ReplayTests
{
    private static LogTime[] LustStarts => [.. SampleLogs.RunALusts.Select(Seconds)];

    [Fact]
    public async Task Run_A_has_three_Lust_windows_each_40_seconds_from_the_cast()
    {
        var replay = await ReplayWithGameDataAsync();

        replay.Lust.All.ShouldBe(LustStarts.Select(start => new LustWindow(start, start + TimeSpan.FromSeconds(40))));
        replay.Model.ShouldNotBeNull().LustWindows.ShouldBe(replay.Lust.All);
        replay.Lust.All.Select(LustTimeline.TagOf).ShouldBe(["Lust 0:31", "Lust 11:42", "Lust 22:21"]);
    }

    [Fact]
    public async Task Without_game_data_there_is_no_Lust_window_until_the_download_is_in()
    {
        var replay = await ReplayOfRunAAsync();

        replay.Lust.All.ShouldBeEmpty();
        replay.HitTest(TimelineRow.Lane, Plot(replay), Seconds(41), HealerLane).ShouldBeNull();
        replay.ErrorMessage.ShouldBeNull();

        await DownloadGameDataAsync(replay);

        replay.Lust.All.Length.ShouldBe(3);
    }

    [Fact]
    public async Task Only_the_windows_in_view_are_drawn()
    {
        var replay = await ReplayWithGameDataAsync();

        replay.Lust.Visible(Seconds(0), Seconds(40)).ShouldBeEmpty();
        replay.Lust.Visible(Seconds(79), Seconds(90)).Select(window => window.Start).ShouldBe([Seconds(40)]);
        replay.Lust.Visible(Seconds(80), Seconds(711.5)).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(TimelineRow.Lane, 0)]
    [InlineData(TimelineRow.Lane, 4)]
    [InlineData(TimelineRow.Defensives, HealerLane)]
    [InlineData(TimelineRow.Enemy, 0)]
    public async Task Between_the_marks_of_any_row_the_tooltip_says_when_the_window_was_and_names_nobody(TimelineRow row, int lane)
    {
        var replay = await ReplayWithGameDataAsync();
        replay.SeekTo(Seconds(711.5));

        // Zoomed to 5 s, a moment of the window with no mark of its own on these rows.
        while (replay.ZoomInCommand.CanExecute(null) && replay.ViewSpan > TimeSpan.FromSeconds(5))
        {
            replay.ZoomInCommand.Execute(null);
        }

        var tip = replay.HitTest(row, Plot(replay), Seconds(720), lane).ShouldNotBeNull();

        tip.ShouldBe(new MarkTooltip("Lust 11:42–12:22", "Party-wide · 40 s"));
    }

    [Fact]
    public async Task A_mark_inside_a_window_keeps_its_own_tooltip()
    {
        var replay = await ReplayWithGameDataAsync();

        // Riptide, pressed 40 s in, as the window begins.
        PressTip(replay, TimelineRow.Casts, 40).Title.ShouldStartWith("Riptide");
    }

    [Fact]
    public async Task Outside_a_window_the_rows_say_nothing_of_it()
    {
        var replay = await ReplayWithGameDataAsync();

        replay.HitTest(TimelineRow.Lane, Plot(replay), Seconds(100), HealerLane).ShouldBeNull();
        replay.HitTest(TimelineRow.Axis, Plot(replay), Seconds(50)).ShouldBeNull();
    }

    [Fact]
    public async Task The_tag_on_the_Pull_strip_is_the_window_s_and_the_strip_beside_it_is_still_the_Pull_s()
    {
        var replay = await ReplayWithGameDataAsync();
        var plot = Plot(replay);
        var tag = LustTimeline.TagLeft(replay.Lust.All[0], plot);

        replay.HitTest(TimelineRow.Pulls, plot, plot.TimeAt(tag + 2)).ShouldNotBeNull().Title.ShouldBe("Lust 0:31–1:11");
        replay.HitTest(TimelineRow.Pulls, plot, plot.TimeAt(tag + MarkSizes.LustTag + 2)).ShouldNotBeNull().Title.ShouldStartWith("Pull 1");
    }

    [Fact]
    public async Task The_tag_stays_in_view_while_its_window_does()
    {
        var replay = await ReplayWithGameDataAsync();
        var window = replay.Lust.All[1];
        var span = TimeSpan.FromSeconds(100);

        // Starting inside the view, at its window.
        var early = new TimelineViewport(Seconds(700), span, 1000);
        LustTimeline.TagLeft(window, early).ShouldBe(early.XOf(window.Start) + 4, 0.001);

        // Begun before the view: at the view's edge.
        LustTimeline.TagLeft(window, new TimelineViewport(Seconds(720), span, 1000)).ShouldBe(4, 0.001);

        // Nearly over: leaving with its window.
        var late = new TimelineViewport(Seconds(750), span, 1000);
        LustTimeline.TagLeft(window, late).ShouldBe(late.XOf(window.End) - MarkSizes.LustTag, 0.001);
    }

    // A window at 100 s in a view of 1 px a second: its tag runs from 104 to 166.
    private static readonly LustTimeline OneLust = new([new LustWindow(Seconds(100), Seconds(140))]);

    private static TimelineViewport APixelASecond(double from = 0) => new(Seconds(from), TimeSpan.FromSeconds(1000), 1000);

    [Fact]
    public void A_Pull_name_the_tag_would_cover_starts_after_it()
    {
        OneLust.NameRoom(102, 400, 40, APixelASecond()).ShouldBe((170, 400));
    }

    [Theory]
    [InlineData(20, 40)]
    [InlineData(200, 40)]
    public void A_Pull_name_the_tag_does_not_reach_stays_where_it_is(double left, double nameWidth)
    {
        OneLust.NameRoom(left, 400, nameWidth, APixelASecond()).ShouldBe((left, 400));
    }

    [Fact]
    public void A_Pull_name_keeps_the_longer_stretch_before_a_tag_near_its_Pull_s_end()
    {
        OneLust.NameRoom(40, 180, 100, APixelASecond()).ShouldBe((40, 100));
    }
}
