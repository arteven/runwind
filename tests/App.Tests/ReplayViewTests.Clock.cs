using Avalonia;
using Avalonia.Controls;
using Runwind.App.Controls.Video;
using Runwind.App.Snapshots;
using Runwind.Core.Time;
using Shouldly;

namespace Runwind.App.Tests;

// The clocks take the room of the widest time they can show, so nothing beside them moves as the time does.
public partial class ReplayViewTests
{
    // Times after Key start whose digits differ in width and in number.
    private static readonly int[] ClockSeconds = [-9, 0, 3, 11, 551, 600, 1111, 1600];

    private static double LeftOf(Window window, Control control) => control.TranslatePoint(default, window)!.Value.X;

    [Fact]
    public async Task The_play_bar_holds_still_while_the_clock_changes()
    {
        var lefts = await InReplayAsync((scene, replay, _) => Task.FromResult(ClockSeconds.Select(seconds =>
        {
            replay.SeekTo(LogTime.KeyStart + TimeSpan.FromSeconds(seconds));
            SnapshotInput.Settle();
            return LeftOf(scene.Window, Named<Control>(scene.Window, "OverviewPanel"));
        }).ToArray()));

        lefts.Distinct().ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Both_players_of_a_Resync_hold_still_while_their_clocks_change()
    {
        var lefts = await InReplayAsync(
            async (scene, replay, _) =>
            {
                await replay.FootageTask;
                replay.ResyncCommand.Execute(null);
                SnapshotInput.Settle();
                return ClockSeconds.Where(seconds => seconds >= 0).Select(seconds =>
                {
                    replay.Unlinked!.SeekTo(new FootageTime(seconds * 1000L));
                    replay.SeekTo(LogTime.KeyStart + TimeSpan.FromSeconds(seconds));
                    SnapshotInput.Settle();
                    return (
                        Scrubber: LeftOf(scene.Window, Named<VideoScrubber>(scene.Window, "Scrubber")),
                        Overview: LeftOf(scene.Window, Named<Control>(scene.Window, "OverviewPanel")));
                }).ToArray();
            },
            footage: true);

        lefts.Distinct().ShouldHaveSingleItem();
    }

    [Fact]
    public async Task The_video_window_s_clock_keeps_its_width()
    {
        var widths = await DetachedAsync((scene, replay, video) => Task.FromResult(ClockSeconds.Select(seconds =>
        {
            replay.SeekTo(LogTime.KeyStart + TimeSpan.FromSeconds(seconds));
            SnapshotInput.Settle();
            return Named<TextBlock>(video, "Clock").Bounds.Width;
        }).ToArray()));

        widths.Distinct().ShouldHaveSingleItem();
    }
}
