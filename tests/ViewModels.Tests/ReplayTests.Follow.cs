using Runwind.Core.Settings;
using Runwind.Core.Time;
using Runwind.Testing;
using Runwind.ViewModels.Replay;
using Shouldly;

namespace Runwind.ViewModels.Tests;

// How the view tracks the playhead: the four follow modes, seeks and Jump to playhead.
public partial class ReplayTests
{
    // A view short enough to watch the playhead cross it in a few seconds.
    private static readonly TimeSpan FollowSpan = TimeSpan.FromSeconds(20);

    // Run A's Replay with a 20 s view, at rest well inside the Run, the playhead at the view's left edge.
    private async Task<ReplayViewModel> ReplayFollowingAsync(FollowMode mode)
    {
        _harness.ViewSettingsStore.Saved = new ViewSettings(ZoomSpanMs: (long)FollowSpan.TotalMilliseconds);
        var replay = await ReplayOfRunAAsync();
        replay.SetFollowCommand.Execute(mode);
        replay.SeekTo(new LogTime(600_000));
        replay.Pan(replay.Position - replay.ViewStart);
        return replay;
    }

    // Plays on for this long, a tick at a time.
    private void Play(TimeSpan time)
    {
        for (var passed = TimeSpan.Zero; passed < time; passed += TimeSpan.FromMilliseconds(16))
        {
            _harness.Time.Advance(TimeSpan.FromMilliseconds(16));
        }
    }

    [Fact]
    public async Task Page_leaves_the_view_still_until_95_percent_then_jumps_the_playhead_to_5_percent()
    {
        var replay = await ReplayFollowingAsync(FollowMode.Page);
        var start = replay.ViewStart;
        replay.TogglePlayCommand.Execute(null);

        Play(TimeSpan.FromSeconds(18.9));

        replay.ViewStart.ShouldBe(start);

        Play(TimeSpan.FromSeconds(0.2));

        replay.ViewStart.ShouldBeGreaterThan(start);
        Across(replay, replay.Position).ShouldBe(0.05, 0.01);
    }

    [Fact]
    public async Task Edge_scroll_lets_the_playhead_run_to_80_percent_and_holds_it_there()
    {
        var replay = await ReplayFollowingAsync(FollowMode.EdgeScroll);
        var start = replay.ViewStart;
        replay.TogglePlayCommand.Execute(null);

        Play(TimeSpan.FromSeconds(15.9));

        replay.ViewStart.ShouldBe(start);

        Play(TimeSpan.FromSeconds(0.2));
        Across(replay, replay.Position).ShouldBe(0.8, 0.001);

        Play(TimeSpan.FromSeconds(30));
        Across(replay, replay.Position).ShouldBe(0.8, 0.001);
    }

    [Fact]
    public async Task Stay_put_never_moves_the_view_even_when_the_playhead_runs_out_of_it()
    {
        var replay = await ReplayFollowingAsync(FollowMode.StayPut);
        var view = replay.View;
        replay.TogglePlayCommand.Execute(null);

        Play(TimeSpan.FromSeconds(30));

        replay.View.ShouldBe(view);
        replay.Position.ShouldBeGreaterThan(view.End);
    }

    [Theory]
    [InlineData(FollowMode.Page)]
    [InlineData(FollowMode.EdgeScroll)]
    public async Task Page_and_Edge_scroll_leave_the_view_be_while_the_playhead_is_out_of_it(FollowMode mode)
    {
        var replay = await ReplayFollowingAsync(mode);
        replay.TogglePlayCommand.Execute(null);
        replay.Pan(TimeSpan.FromMinutes(5));
        var view = replay.View;

        Play(TimeSpan.FromSeconds(30));

        replay.View.ShouldBe(view);
    }

    [Fact]
    public async Task Scroll_pins_the_playhead_at_30_percent()
    {
        var replay = await ReplayFollowingAsync(FollowMode.Scroll);
        replay.SeekTo(new LogTime(600_000));
        replay.TogglePlayCommand.Execute(null);

        Across(replay, replay.Position).ShouldBe(0.3, 0.001);
        Play(TimeSpan.FromSeconds(25));

        Across(replay, replay.Position).ShouldBe(0.3, 0.001);
    }

    [Fact]
    public async Task A_pan_turns_Scroll_off_and_F_turns_it_back_on()
    {
        var replay = await ReplayFollowingAsync(FollowMode.Scroll);
        replay.SeekTo(new LogTime(600_000));
        replay.TogglePlayCommand.Execute(null);

        // Earlier, so the 30 % line is behind the playhead, which never reaches it.
        replay.Pan(TimeSpan.FromSeconds(-2));
        var view = replay.View;
        Play(TimeSpan.FromSeconds(3));

        replay.View.ShouldBe(view);

        replay.JumpToPlayheadCommand.Execute(null);
        Play(TimeSpan.FromSeconds(3));

        Across(replay, replay.Position).ShouldBe(0.3, 0.001);
    }

    [Fact]
    public async Task A_seek_turns_Scroll_back_on()
    {
        var replay = await ReplayFollowingAsync(FollowMode.Scroll);
        replay.Pan(TimeSpan.FromSeconds(-2));

        replay.SeekTo(replay.ViewStart + TimeSpan.FromSeconds(12));

        Across(replay, replay.Position).ShouldBe(0.3, 0.001);
        replay.TogglePlayCommand.Execute(null);
        Play(TimeSpan.FromSeconds(3));
        Across(replay, replay.Position).ShouldBe(0.3, 0.001);
    }

    [Fact]
    public async Task The_playhead_reaching_the_30_percent_line_turns_Scroll_back_on()
    {
        var replay = await ReplayFollowingAsync(FollowMode.Scroll);
        replay.SeekTo(new LogTime(600_000));
        replay.TogglePlayCommand.Execute(null);

        // Later, so the 30 % line is 2 s ahead of the playhead.
        replay.Pan(TimeSpan.FromSeconds(2));
        var view = replay.View;
        Play(TimeSpan.FromSeconds(1.9));

        replay.View.ShouldBe(view);

        Play(TimeSpan.FromSeconds(3));

        Across(replay, replay.Position).ShouldBe(0.3, 0.001);
    }

    [Theory]
    [InlineData(OverviewPart.StartEdge)]
    [InlineData(OverviewPart.EndEdge)]
    public async Task Zooming_by_an_overview_edge_keeps_Scroll_following_once_the_drag_ends(OverviewPart edge)
    {
        var replay = await ReplayFollowingAsync(FollowMode.Scroll);
        replay.SeekTo(new LogTime(600_000));
        replay.TogglePlayCommand.Execute(null);
        var pressed = replay.View;

        replay.DragView(new OverviewDrag(edge, pressed, TimeSpan.FromSeconds(10)));
        var dragged = replay.View;
        Play(TimeSpan.FromSeconds(1));

        // While the edge is held the drag has the view: the other edge stays where it was.
        replay.View.ShouldBe(dragged);

        replay.EndDrag();

        replay.ViewSpan.ShouldBe(dragged.Span);
        Across(replay, replay.Position).ShouldBe(0.3, 0.001);
        Play(TimeSpan.FromSeconds(10));
        Across(replay, replay.Position).ShouldBe(0.3, 0.001);
    }

    [Theory]
    [InlineData(FollowMode.Page, 0.05)]
    [InlineData(FollowMode.EdgeScroll, 0.8)]
    public async Task A_playhead_that_played_past_the_view_while_an_edge_was_held_is_followed_again(FollowMode mode, double across)
    {
        var replay = await ReplayFollowingAsync(mode);
        replay.TogglePlayCommand.Execute(null);

        replay.DragView(new OverviewDrag(OverviewPart.StartEdge, replay.View, TimeSpan.FromSeconds(-5)));
        Play(TimeSpan.FromSeconds(30));
        replay.EndDrag();

        // Page puts it back near the start and lets it run from there; Edge scroll holds it at its line.
        Across(replay, replay.Position).ShouldBe(across, 0.001);
        Play(TimeSpan.FromSeconds(30));
        replay.View.Contains(replay.Position).ShouldBeTrue();
    }

    [Theory]
    [InlineData(FollowMode.Page, 0.05)]
    [InlineData(FollowMode.EdgeScroll, 0.8)]
    public async Task A_playhead_that_played_through_the_view_while_its_edge_was_held_is_followed_again(FollowMode mode, double across)
    {
        var replay = await ReplayFollowingAsync(mode);
        replay.TogglePlayCommand.Execute(null);

        // The start edge goes past the playhead, which then plays into the view and out of its end.
        replay.DragView(new OverviewDrag(OverviewPart.StartEdge, replay.View, TimeSpan.FromSeconds(5)));
        Play(TimeSpan.FromSeconds(30));
        replay.EndDrag();

        Across(replay, replay.Position).ShouldBe(across, 0.001);
    }

    [Fact]
    public async Task The_30_percent_line_crossed_while_an_edge_was_held_turns_Scroll_back_on()
    {
        var replay = await ReplayFollowingAsync(FollowMode.Scroll);
        replay.SeekTo(new LogTime(600_000));
        replay.TogglePlayCommand.Execute(null);

        // Later, so the 30 % line is ahead of the playhead.
        replay.Pan(TimeSpan.FromSeconds(2));
        replay.DragView(new OverviewDrag(OverviewPart.EndEdge, replay.View, TimeSpan.FromSeconds(10)));
        Play(TimeSpan.FromSeconds(6));
        replay.EndDrag();

        Across(replay, replay.Position).ShouldBe(0.3, 0.001);
        Play(TimeSpan.FromSeconds(10));
        Across(replay, replay.Position).ShouldBe(0.3, 0.001);
    }

    [Theory]
    [InlineData(FollowMode.Page, 0.1)]
    [InlineData(FollowMode.Scroll, 0.3)]
    [InlineData(FollowMode.EdgeScroll, 0.5)]
    [InlineData(FollowMode.StayPut, 0.1)]
    public async Task A_seek_outside_the_view_and_F_put_the_playhead_where_the_mode_says(FollowMode mode, double across)
    {
        var replay = await ReplayFollowingAsync(mode);

        replay.SeekTo(new LogTime(1_200_000));

        Across(replay, replay.Position).ShouldBe(across, 0.001);

        replay.Pan(TimeSpan.FromMinutes(-5));
        replay.JumpToPlayheadCommand.Execute(null);

        Across(replay, replay.Position).ShouldBe(across, 0.001);
    }

    [Theory]
    [InlineData(FollowMode.Page)]
    [InlineData(FollowMode.EdgeScroll)]
    [InlineData(FollowMode.StayPut)]
    public async Task A_seek_inside_the_view_leaves_it_where_it_is(FollowMode mode)
    {
        var replay = await ReplayFollowingAsync(mode);
        var view = replay.View;

        replay.SeekTo(view.Start + TimeSpan.FromSeconds(19.5));

        replay.View.ShouldBe(view);
    }

    [Fact]
    public async Task Playing_again_from_the_end_brings_the_view_back_to_Key_start()
    {
        var replay = await ReplayFollowingAsync(FollowMode.StayPut);
        replay.SeekTo(replay.Model!.End);

        replay.TogglePlayCommand.Execute(null);

        replay.Position.ShouldBe(LogTime.KeyStart);
        replay.View.Contains(replay.Position).ShouldBeTrue();
    }

    [Fact]
    public async Task Jump_to_playhead_shows_only_while_the_playhead_is_out_of_view()
    {
        var replay = await ReplayFollowingAsync(FollowMode.Page);
        var shown = new List<bool>();
        replay.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ReplayViewModel.ShowsJumpToPlayhead))
            {
                shown.Add(replay.ShowsJumpToPlayhead);
            }
        };
        replay.ShowsJumpToPlayhead.ShouldBeFalse();

        replay.Pan(TimeSpan.FromMinutes(5));

        replay.ShowsJumpToPlayhead.ShouldBeTrue();

        replay.JumpToPlayheadCommand.Execute(null);

        replay.ShowsJumpToPlayhead.ShouldBeFalse();
        shown.ShouldContain(true);
        shown[^1].ShouldBeFalse();
    }

    [Fact]
    public async Task Jump_to_playhead_shows_when_the_playhead_plays_out_of_a_view_that_stays_put()
    {
        var replay = await ReplayFollowingAsync(FollowMode.StayPut);
        replay.TogglePlayCommand.Execute(null);

        Play(TimeSpan.FromSeconds(21));

        replay.ShowsJumpToPlayhead.ShouldBeTrue();
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(0, 1)]
    public async Task Zooming_keeps_Scroll_following_with_the_playhead_at_30_percent(int zoomIns, int wheelNotches)
    {
        var replay = await ReplayFollowingAsync(FollowMode.Scroll);
        replay.SeekTo(new LogTime(600_000));

        for (var press = 0; press < zoomIns; press++)
        {
            replay.ZoomInCommand.Execute(null);
        }

        if (wheelNotches > 0)
        {
            replay.Wheel(replay.ViewStart, 0, wheelNotches, shift: false, ctrl: false);
        }

        replay.ViewSpan.ShouldBeLessThan(FollowSpan);
        Across(replay, replay.Position).ShouldBe(0.3, 0.001);
        replay.TogglePlayCommand.Execute(null);
        Play(TimeSpan.FromSeconds(2));
        Across(replay, replay.Position).ShouldBe(0.3, 0.001);
    }

    [Fact]
    public async Task Dragging_the_overview_s_window_turns_Scroll_off()
    {
        var replay = await ReplayFollowingAsync(FollowMode.Scroll);
        replay.SeekTo(new LogTime(600_000));

        replay.DragView(new OverviewDrag(OverviewPart.Window, replay.View, TimeSpan.FromSeconds(-2)));
        var view = replay.View;
        replay.TogglePlayCommand.Execute(null);
        Play(TimeSpan.FromSeconds(3));

        replay.View.ShouldBe(view);
    }

    [Fact]
    public async Task Choosing_Scroll_pins_a_playhead_in_view_at_once()
    {
        var replay = await ReplayFollowingAsync(FollowMode.Page);

        replay.SetFollowCommand.Execute(FollowMode.Scroll);

        Across(replay, replay.Position).ShouldBe(0.3, 0.001);
    }

    [Fact]
    public async Task Shift_F_cycles_the_follow_modes_and_says_which()
    {
        var replay = await ReplayOfRunAAsync();
        var notes = new List<string>();

        for (var press = 0; press < 4; press++)
        {
            replay.NextFollowModeCommand.Execute(null);
            replay.Note.IsShown.ShouldBeTrue();
            notes.Add(replay.Note.Text);
        }

        notes.ShouldBe(["Follow: Scroll", "Follow: Edge scroll", "Follow: Stay put", "Follow: Page"]);

        _harness.Time.Advance(FadingNote.Duration);
        replay.Note.IsShown.ShouldBeFalse();
    }

    [Fact]
    public async Task The_follow_mode_is_one_setting_for_the_menu_and_Settings_and_is_remembered()
    {
        var replay = await ReplayOfRunAAsync();
        _shell.Settings.FollowPlayhead!.Mode.ShouldBe(FollowMode.Page);
        _shell.Settings.FollowChoices.Select(choice => choice.ToString()).ShouldBe(["Page", "Scroll", "Edge scroll", "Stay put"]);
        replay.FollowChoices.Single(choice => choice.IsSelected).Label.ShouldBe("Page");

        replay.SetFollowCommand.Execute(FollowMode.EdgeScroll);
        await replay.SaveTask;

        _shell.Settings.FollowPlayhead!.Mode.ShouldBe(FollowMode.EdgeScroll);
        _harness.ViewSettingsStore.Saved.FollowMode.ShouldBe("edgescroll");

        _shell.Settings.FollowPlayhead = _shell.Settings.FollowChoices[3];
        await _shell.Settings.SaveTask;

        replay.FollowChoices.Single(choice => choice.IsSelected).Label.ShouldBe("Stay put");
        replay.BackCommand.Execute(null);
        var (shell, _) = await RestartAsync();
        shell.Settings.FollowPlayhead!.Mode.ShouldBe(FollowMode.StayPut);
    }

    [Fact]
    public async Task A_follow_mode_that_cannot_be_saved_still_applies_and_both_screens_say_so()
    {
        var replay = await ReplayOfRunAAsync();
        _harness.ViewSettingsStore.SaveFailure = new IOException("disk full");

        replay.SetFollowCommand.Execute(FollowMode.StayPut);
        await replay.SaveTask;

        replay.FollowChoices.Single(choice => choice.IsSelected).Mode.ShouldBe(FollowMode.StayPut);
        replay.ShowsViewSettingUnsaved.ShouldBeTrue();

        _shell.Settings.FollowPlayhead = _shell.Settings.FollowChoices[1];
        await _shell.Settings.SaveTask;

        _shell.Settings.ShowsFollowSaveError.ShouldBeTrue();
    }

    [Fact]
    public async Task Timeline_settings_in_the_menu_opens_Settings_and_Back_returns_to_the_Replay_paused()
    {
        var replay = await ReplayOfRunAAsync();
        replay.TogglePlayCommand.Execute(null);

        replay.OpenTimelineSettingsCommand.Execute(null);

        _shell.CurrentScreen.ShouldBeSameAs(_shell.Settings);
        replay.IsPlaying.ShouldBeFalse();

        _shell.Settings.BackCommand.Execute(null);

        _shell.CurrentScreen.ShouldBeSameAs(replay);
    }
}
