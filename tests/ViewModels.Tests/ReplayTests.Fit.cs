using Runwind.ViewModels.Replay;
using Shouldly;

namespace Runwind.ViewModels.Tests;

// The rows and marks of the timeline grow into the height a window has to spare. Its words don't.
public partial class ReplayTests
{
    [Theory]
    [InlineData(1280, 1440, 1)] // the boards' width
    [InlineData(2560, 1440, 2)] // never more than twice
    [InlineData(1920, 1440, 1.5)] // nor more than the window is wider than the boards
    [InlineData(2560, 320, 1)] // no height to spare
    public async Task Rows_with_marks_are_taller_where_the_window_has_room(double width, double height, double scale)
    {
        var replay = await ReplayOfRunAAsync();

        replay.FitTimeline(width, height);

        replay.Layout.MarkScale.ShouldBe(scale, 0.01);
        replay.Layout.Of(TimelineRow.Lane).Height.ShouldBe(Math.Floor(TimelineLayout.LaneHeight * scale));
        replay.Layout.Of(TimelineRow.Casts, HealerLane).Height.ShouldBe(Math.Floor(TimelineLayout.TrackedRowHeight * scale));

        // The axis and the Pull strip hold only words.
        replay.Layout.Of(TimelineRow.Axis).Height.ShouldBe(22);
        replay.Layout.Of(TimelineRow.Pulls).Height.ShouldBe(22);
    }

    [Fact]
    public async Task Rows_grow_only_as_far_as_they_all_still_fit()
    {
        var replay = await ReplayOfRunAAsync();

        replay.FitTimeline(2560, 500);

        replay.Layout.MarkScale.ShouldBeInRange(1.5, 1.7);
        replay.Layout.Height.ShouldBeInRange(500 - replay.Layout.Rows.Length, 500);
    }

    [Fact]
    public async Task Marks_grow_with_their_rows()
    {
        var replay = await ReplayWithCastsAsync((20, 9001));
        replay.SeekTo(Seconds(20));

        replay.FitTimeline(2560, 1440);

        PixelsWide(replay, MarksOn(replay, TimelineRow.Enemy).Items.ShouldHaveSingleItem()).ShouldBe(2 * MarkSizes.Icon, 0.1);
    }

    [Fact]
    public async Task The_size_keeps_room_for_the_Pull_with_the_most_ability_rows()
    {
        var replay = await ReplayOfRunAAsync();
        replay.ToggleEnemyRowCommand.Execute(null);
        replay.FitTimeline(2560, 500);
        var scale = replay.Layout.MarkScale;

        // A boss Pull has three abilities, more than the two of the Pull in view.
        AbilityRows(replay).Length.ShouldBe(2);

        replay.SeekTo(Seconds(1350));

        AbilityRows(replay).Length.ShouldBe(3);
        replay.Layout.MarkScale.ShouldBe(scale);
        replay.Layout.Height.ShouldBeLessThanOrEqualTo(500);
    }
}
