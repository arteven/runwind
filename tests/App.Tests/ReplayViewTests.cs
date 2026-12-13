using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Runwind.App.Controls;
using Runwind.App.Controls.Timeline;
using Runwind.App.Snapshots;
using Runwind.Core.Replay;
using Runwind.Core.Time;
using Runwind.ViewModels.Replay;
using Shouldly;

namespace Runwind.App.Tests;

// The Replay screen in a real (headless) window: keys and the pointer reach the ViewModel.
public partial class ReplayViewTests
{
    // Runs the test body with Run A's Replay open in a shown window; with its Twitch Footage when asked.
    private static Task<T> InReplayAsync<T>(Func<SnapshotScene, ReplayViewModel, TimelinePlot, Task<T>> body, bool footage = false) => TestApp.OnUiThread(async () =>
    {
        using var scene = SnapshotScene.Create();
        if (footage)
        {
            scene.EnableFootage();
        }

        scene.SaveValidClient();
        await scene.Shell.StartAsync(CancellationToken.None);
        var replay = await scene.OpenDesignReplayAsync();
        scene.Window.Width = SnapshotRenderer.Width;
        scene.Window.Height = SnapshotRenderer.Height;
        scene.Window.Show();
        SnapshotInput.Settle();
        var plot = scene.Window.GetVisualDescendants().OfType<TimelinePlot>().Single();
        return await body(scene, replay, plot);
    });

    private static Point InPlot(SnapshotScene scene, TimelinePlot plot, double x, double y) =>
        plot.TranslatePoint(new Point(x, y), scene.Window)!.Value;

    [Fact]
    public async Task A_click_on_the_plot_seeks_to_that_time()
    {
        var position = await InReplayAsync((scene, replay, plot) =>
        {
            // The view opens at Key start across 3 minutes: a click a third of the way in is one minute later.
            var point = InPlot(scene, plot, plot.Bounds.Width / 3, 80);
            scene.Window.MouseDown(point, MouseButton.Left);
            scene.Window.MouseUp(point, MouseButton.Left);
            return Task.FromResult(replay.Position);
        });

        position.Milliseconds.ShouldBeInRange(LogTime.KeyStart.Milliseconds + 59_600, LogTime.KeyStart.Milliseconds + 60_400);
    }

    [Fact]
    public async Task Dragging_the_plot_pans_the_view_and_does_not_seek()
    {
        var (start, position) = await InReplayAsync((scene, replay, plot) =>
        {
            // Drag right by a third of the plot's width: the view moves a minute earlier, but stops at the start of the Log.
            replay.Pan(TimeSpan.FromMinutes(5));
            var from = InPlot(scene, plot, plot.Bounds.Width / 2, 80);
            var to = InPlot(scene, plot, (plot.Bounds.Width / 2) + (plot.Bounds.Width / 3), 80);
            scene.Window.MouseDown(from, MouseButton.Left);
            scene.Window.MouseMove(new Point(from.X + 20, from.Y));
            scene.Window.MouseMove(to);
            scene.Window.MouseUp(to, MouseButton.Left);
            return Task.FromResult((replay.ViewStart, replay.Position));
        });

        start.Milliseconds.ShouldBeInRange(LogTime.KeyStart.Milliseconds + 239_600, LogTime.KeyStart.Milliseconds + 240_400);
        position.ShouldBe(LogTime.KeyStart);
    }

    [Fact]
    public async Task A_press_that_moves_under_four_pixels_is_still_a_click()
    {
        var position = await InReplayAsync((scene, replay, plot) =>
        {
            var down = InPlot(scene, plot, 300, 80);
            scene.Window.MouseDown(down, MouseButton.Left);
            scene.Window.MouseMove(new Point(down.X + 3, down.Y));
            scene.Window.MouseUp(new Point(down.X + 3, down.Y), MouseButton.Left);
            return Task.FromResult(replay.Position);
        });

        position.ShouldNotBe(LogTime.KeyStart);
    }

    [Fact]
    public async Task Space_plays_and_pauses_and_the_arrows_seek_five_seconds()
    {
        var (afterPlay, afterPause, afterRight, afterLeft) = await InReplayAsync((scene, replay, _) =>
        {
            scene.Window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
            var playing = replay.IsPlaying;
            scene.Window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
            var paused = !replay.IsPlaying;
            var before = replay.Position;
            scene.Window.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);
            var right = replay.Position - before;
            scene.Window.KeyPress(Key.Left, RawInputModifiers.None, PhysicalKey.ArrowLeft, null);
            var left = replay.Position - before;
            return Task.FromResult((playing, paused, right, left));
        });

        afterPlay.ShouldBeTrue();
        afterPause.ShouldBeTrue();
        afterRight.ShouldBe(TimeSpan.FromSeconds(5));
        afterLeft.ShouldBe(TimeSpan.Zero);
    }

    [Fact]
    public async Task Comma_and_period_step_the_video_back_and_forward_one_frame()
    {
        var (forward, back) = await InReplayAsync(
            (scene, replay, _) =>
            {
                var start = scene.Player.Position;
                scene.Window.KeyPress(Key.OemPeriod, RawInputModifiers.None, PhysicalKey.Period, ".");
                var stepped = scene.Player.Position.Milliseconds - start.Milliseconds;
                scene.Window.KeyPress(Key.OemComma, RawInputModifiers.None, PhysicalKey.Comma, ",");
                return Task.FromResult((stepped, scene.Player.Position.Milliseconds - start.Milliseconds));
            },
            footage: true);

        // The scripted video is 60 fps.
        forward.ShouldBeInRange(16, 17);
        back.ShouldBe(0);
    }

    [Fact]
    public async Task Choosing_Footage_in_the_picker_closes_it_and_the_keys_go_on_working()
    {
        var (chosen, stillOpen, playing) = await InReplayAsync(
            (scene, replay, _) =>
            {
                var picker = scene.Window.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "FootagePicker");
                Click(scene, picker);
                var other = scene.Window.GetVisualDescendants().OfType<Button>()
                    .Single(button => button.CommandParameter is FootageItem { Pov: "Dps1" });
                Click(scene, other);
                scene.Window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
                return Task.FromResult((replay.Footage.Selected!.Pov, picker.Flyout!.IsOpen, replay.IsPlaying));
            },
            footage: true);

        chosen.ShouldBe("Dps1");
        stillOpen.ShouldBeFalse();
        playing.ShouldBeTrue();
    }

    private static void Click(SnapshotScene scene, Control control)
    {
        var middle = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), scene.Window)!.Value;
        scene.Window.MouseMove(middle);
        SnapshotInput.Settle();
        scene.Window.MouseDown(middle, MouseButton.Left);
        scene.Window.MouseUp(middle, MouseButton.Left);
        SnapshotInput.Settle();
    }

    [Fact]
    public async Task The_back_arrow_returns_to_the_Library()
    {
        var onLibrary = await InReplayAsync((scene, replay, _) =>
        {
            replay.BackCommand.Execute(null);
            SnapshotInput.Settle();
            return Task.FromResult(ReferenceEquals(scene.Shell.CurrentScreen, scene.Shell.Library));
        });

        onLibrary.ShouldBeTrue();
    }

    [Fact]
    public async Task Shift_with_Page_Down_and_Page_Up_step_between_the_deaths_and_Near_deaths()
    {
        var (next, further, back) = await InReplayAsync((scene, replay, _) =>
        {
            scene.Window.KeyPress(Key.PageDown, RawInputModifiers.Shift, PhysicalKey.PageDown, null);
            var first = replay.Position;
            scene.Window.KeyPress(Key.PageDown, RawInputModifiers.Shift, PhysicalKey.PageDown, null);
            var second = replay.Position;
            scene.Window.KeyPress(Key.PageUp, RawInputModifiers.Shift, PhysicalKey.PageUp, null);
            return Task.FromResult((first, second, replay.Position));
        });

        // The tank's Near-death at 450 s, then the healer's death at 481 s, each 3 s early.
        next.ShouldBe(new LogTime(447_000));
        further.ShouldBe(new LogTime(478_000));
        back.ShouldBe(next);
    }

    [Fact]
    public async Task Page_Down_and_Page_Up_step_between_the_Spikes_and_Shift_does_not_take_them()
    {
        var (next, further, back, shifted) = await InReplayAsync((scene, replay, _) =>
        {
            scene.Window.KeyPress(Key.PageDown, RawInputModifiers.None, PhysicalKey.PageDown, null);
            var first = replay.Position;
            scene.Window.KeyPress(Key.PageDown, RawInputModifiers.None, PhysicalKey.PageDown, null);
            var second = replay.Position;
            scene.Window.KeyPress(Key.PageUp, RawInputModifiers.None, PhysicalKey.PageUp, null);
            var previous = replay.Position;
            scene.Window.KeyPress(Key.PageDown, RawInputModifiers.Shift, PhysicalKey.PageDown, null);
            return Task.FromResult((first, second, previous, replay.Position));
        });

        // The Spikes at 60 s and 140 s, each 3 s early.
        next.ShouldBe(new LogTime(57_000));
        further.ShouldBe(new LogTime(137_000));
        back.ShouldBe(next);

        // Shift steps between the deaths and Near-deaths instead: the first of them is 3 s before 450 s.
        shifted.ShouldBe(new LogTime(447_000));
    }

    [Fact]
    public async Task A_click_on_a_Spike_chip_seeks_3_seconds_before_it_and_a_click_just_under_it_seeks_where_it_lands()
    {
        var (chip, under) = await InReplayAsync((scene, replay, plot) =>
        {
            var viewport = new TimelineViewport(replay.ViewStart, replay.ViewSpan, plot.Bounds.Width);
            var onChip = InPlot(scene, plot, viewport.XOf(new LogTime(145_000)), 3);
            scene.Window.MouseMove(onChip);
            scene.Window.MouseDown(onChip, MouseButton.Left);
            scene.Window.MouseUp(onChip, MouseButton.Left);
            var landed = replay.Position;

            // Below the chip band (12 px) the axis is an ordinary place to seek.
            var below = InPlot(scene, plot, viewport.XOf(new LogTime(145_000)), 14);
            scene.Window.MouseMove(below);
            scene.Window.MouseDown(below, MouseButton.Left);
            scene.Window.MouseUp(below, MouseButton.Left);
            return Task.FromResult((landed, replay.Position));
        });

        chip.ShouldBe(new LogTime(137_000));
        under.Milliseconds.ShouldBeInRange(144_000, 146_000);
    }

    private static Button LaneButton(SnapshotScene scene, int lane) =>
        scene.Window.GetVisualDescendants().OfType<TimelineRowHeaders>().Single().GetVisualDescendants().OfType<Button>()
            .Single(button => button.Name == "LaneToggle" && Equals(button.CommandParameter, lane));

    private static Button HeaderButton(SnapshotScene scene, string name) =>
        scene.Window.GetVisualDescendants().OfType<TimelineRowHeaders>().Single().GetVisualDescendants().OfType<Button>().Single(button => button.Name == name);

    [Fact]
    public async Task The_Enemy_row_s_header_buttons_show_all_casts_and_expand_the_row_and_the_keys_go_on_working()
    {
        var (showsAll, expanded, playing) = await InReplayAsync((scene, replay, _) =>
        {
            Click(scene, HeaderButton(scene, "EnemyShowAll"));
            Click(scene, HeaderButton(scene, "EnemyExpand"));
            scene.Window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
            return Task.FromResult((replay.ShowAllCasts, replay.IsEnemyRowExpanded, replay.IsPlaying));
        });

        showsAll.ShouldBeTrue();
        expanded.ShouldBeTrue();
        playing.ShouldBeTrue();
    }

    [Fact]
    public async Task A_click_on_the_healer_s_lane_header_collapses_and_expands_it_and_the_keys_go_on_working()
    {
        var (collapsed, expanded, playing, buttons) = await InReplayAsync((scene, replay, _) =>
        {
            var height = replay.Layout.Height;
            Click(scene, LaneButton(scene, lane: 1));
            var after = replay.Layout.Height < height;
            Click(scene, LaneButton(scene, lane: 1));
            scene.Window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
            var headers = scene.Window.GetVisualDescendants().OfType<TimelineRowHeaders>().Single();
            return Task.FromResult((after, replay.Layout.Height == height, replay.IsPlaying, headers.GetVisualDescendants().OfType<Button>().Count(button => button.Name == "LaneToggle")));
        });

        collapsed.ShouldBeTrue();
        expanded.ShouldBeTrue();
        playing.ShouldBeTrue();
        buttons.ShouldBe(5, "every lane can be tracked");
    }

    [Fact]
    public async Task Expanded_rows_that_do_not_fit_under_the_video_scroll_and_otherwise_the_timeline_fills_the_height()
    {
        var (compact, expanded) = await InReplayAsync(
            (scene, replay, plot) =>
            {
                // The sample's Pulls have few abilities: a shorter window than the usual makes four rows too many.
                // The healer's rows are put away, so that only the Enemy row's make the difference.
                replay.ToggleTrackedCommand.Execute(1);
                scene.Window.Height = 600;
                SnapshotInput.Settle();
                var scroll = scene.Window.GetVisualDescendants().OfType<ScrollViewer>().Single(viewer => viewer.Name == "TimelineScroll");
                var before = (scroll.Extent.Height, scroll.Viewport.Height, Plot: plot.Bounds.Height);
                replay.SeekTo(new LogTime(1_365_000));
                replay.ToggleShowAllCastsCommand.Execute(null);
                replay.ToggleEnemyRowCommand.Execute(null);
                SnapshotInput.Settle();
                return Task.FromResult((before, (scroll.Extent.Height, scroll.Viewport.Height, Plot: plot.Bounds.Height, Rows: replay.Layout.Height)));
            },
            footage: true);

        compact.Item1.ShouldBe(compact.Item2);
        compact.Plot.ShouldBe(compact.Item2);
        expanded.Item1.ShouldBeGreaterThan(expanded.Item2);
        expanded.Plot.ShouldBe(expanded.Rows);
    }

    [Fact]
    public async Task A_click_on_a_mark_of_a_party_lane_selects_it()
    {
        var selected = await InReplayAsync((scene, replay, plot) =>
        {
            replay.SeekTo(new LogTime(450_000));
            SnapshotInput.Settle();
            var x = new TimelineViewport(replay.ViewStart, replay.ViewSpan, plot.Bounds.Width).XOf(new LogTime(481_000));
            var point = InPlot(scene, plot, x + 4, replay.Layout.TopOf(TimelineRow.Lane, 1) + 8);
            scene.Window.MouseDown(point, MouseButton.Left);
            scene.Window.MouseUp(point, MouseButton.Left);
            return Task.FromResult(replay.Selected);
        });

        selected.ShouldBeOfType<PartyEvent.Death>().Time.ShouldBe(new LogTime(481_000));
    }

    // Each trip to Settings makes a new Replay view; the Replay behind it is the same one, still working.
    [Fact]
    public async Task The_keys_and_the_plot_work_again_after_a_trip_to_Settings()
    {
        var (sameScreen, position) = await InReplayAsync((scene, replay, _) =>
        {
            scene.Shell.StatusBar.OpenSettingsCommand.Execute(null);
            SnapshotInput.Settle();
            scene.Shell.Settings.BackCommand.Execute(null);
            SnapshotInput.Settle();
            scene.Window.KeyPress(Key.PageDown, RawInputModifiers.Shift, PhysicalKey.PageDown, null);
            return Task.FromResult((ReferenceEquals(scene.Shell.CurrentScreen, replay), replay.Position));
        });

        sameScreen.ShouldBeTrue();
        position.ShouldBe(new LogTime(447_000));
    }

    // A Run without a Log, open on its attach block in a shown window.
    private static Task<T> InReplayWithoutLogAsync<T>(Func<SnapshotScene, ReplayViewModel, Task<T>> body) => TestApp.OnUiThread(async () =>
    {
        using var scene = SnapshotScene.Create();
        scene.SaveValidClient();
        await scene.Shell.StartAsync(CancellationToken.None);
        var replay = await scene.OpenDesignReplayWithoutLogAsync();
        scene.Window.Width = SnapshotRenderer.Width;
        scene.Window.Height = SnapshotRenderer.Height;
        scene.Window.Show();
        SnapshotInput.Settle();
        return await body(scene, replay);
    });

    private static T Named<T>(SnapshotScene scene, string name)
        where T : Control =>
        scene.Window.GetVisualDescendants().OfType<T>().Single(control => control.Name == name);

    [Fact]
    public async Task The_attach_field_keeps_its_keys_Enter_attaches_and_the_keys_then_drive_the_timeline()
    {
        var (typed, built, playing) = await InReplayWithoutLogAsync(async (scene, replay) =>
        {
            var field = Named<TextBox>(scene, "AttachField");
            Click(scene, field);

            // The Replay has these keys too: in the field they edit the link, the full stop included.
            field.Text = "warcraftlogs";
            field.CaretIndex = field.Text.Length;
            scene.Window.KeyPress(Key.OemPeriod, RawInputModifiers.None, PhysicalKey.Period, ".");
            scene.Window.KeyTextInput(".");
            scene.Window.KeyPress(Key.Left, RawInputModifiers.None, PhysicalKey.ArrowLeft, null);
            scene.Window.KeyTextInput("!");
            var typed = field.Text;

            field.Text = SnapshotScene.DesignLogLink;
            scene.Window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            await replay.AttachCommand.ExecutionTask!;
            await replay.LoadTask;
            SnapshotInput.Settle();
            var built = replay.ShowsTimeline && !Named<Border>(scene, "AttachBlock").IsVisible;

            scene.Window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
            return (typed, built, replay.IsPlaying);
        });

        typed.ShouldBe("warcraftlogs!.");
        built.ShouldBeTrue();
        playing.ShouldBeTrue();
    }

    [Fact]
    public async Task A_Find_link_carries_the_character_page_and_says_the_address_when_no_browser_opens()
    {
        var (url, tip) = await InReplayWithoutLogAsync((scene, _) =>
        {
            var link = scene.Window.GetVisualDescendants().OfType<ExternalLink>().First();
            Click(scene, link);
            return Task.FromResult((link.Url, ToolTip.GetTip(link) as string));
        });

        url.ShouldBe("https://www.warcraftlogs.com/character/us/hyjal/Tank1");

        // The headless platform has no browser, which is the failure a desktop without one would give.
        tip.ShouldBe($"Couldn't open the browser. Address: {url}");
    }
}
