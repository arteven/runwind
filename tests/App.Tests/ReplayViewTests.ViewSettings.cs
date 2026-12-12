using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Runwind.App.Snapshots;
using Runwind.Core.Settings;
using Runwind.Core.Time;
using Runwind.ViewModels.Replay;
using Shouldly;

namespace Runwind.App.Tests;

// The View settings menu, Jump to playhead and the speed, on screen and from the keys.
public partial class ReplayViewTests
{
    private static void Press(SnapshotScene scene, Key key, PhysicalKey physical, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        scene.Window.KeyPress(key, modifiers, physical, null);
        SnapshotInput.Settle();
    }

    // Opens the View settings menu as a click on its icon does, and gives what is in it.
    private static StackPanel OpenViewMenu(SnapshotScene scene)
    {
        var button = Named<Button>(scene, "ViewSettings");
        Click(scene, button);
        var flyout = button.Flyout.ShouldBeOfType<Flyout>();
        flyout.IsOpen.ShouldBeTrue();
        return flyout.Content.ShouldBeOfType<StackPanel>();
    }

    // A line or segment of the menu: by name, or for the speeds and follow modes by what it reads.
    private static Button MenuButton(StackPanel menu, string nameOrLabel) =>
        menu.GetVisualDescendants().OfType<Button>().Single(button => button.Name == nameOrLabel || button.Tag as string == nameOrLabel);

    [Fact]
    public async Task The_bracket_keys_change_the_speed_and_Backspace_goes_back_to_1x()
    {
        var (faster, slower, reset) = await InReplayAsync((scene, replay, _) =>
        {
            Press(scene, Key.OemCloseBrackets, PhysicalKey.BracketRight);
            Press(scene, Key.OemCloseBrackets, PhysicalKey.BracketRight);
            var up = replay.SpeedText;
            Press(scene, Key.OemOpenBrackets, PhysicalKey.BracketLeft);
            var down = replay.SpeedText;
            Press(scene, Key.Back, PhysicalKey.Backspace);
            return Task.FromResult((up, down, replay.SpeedText));
        });

        faster.ShouldBe("4×");
        slower.ShouldBe("2×");
        reset.ShouldBeNull();
    }

    [Fact]
    public async Task F_jumps_to_the_playhead_and_Shift_F_takes_the_next_follow_mode()
    {
        var (outOfView, inView, mode) = await InReplayAsync((scene, replay, _) =>
        {
            replay.Pan(TimeSpan.FromMinutes(5));
            var panned = replay.ShowsJumpToPlayhead;
            Press(scene, Key.F, PhysicalKey.F);
            var jumped = replay.View.Contains(replay.Position);
            Press(scene, Key.F, PhysicalKey.F, RawInputModifiers.Shift);
            return Task.FromResult((panned, jumped, replay.FollowChoices.Single(choice => choice.IsSelected).Mode));
        });

        outOfView.ShouldBeTrue();
        inView.ShouldBeTrue();
        mode.ShouldBe(FollowMode.Scroll);
    }

    [Fact]
    public async Task The_play_bar_shows_the_speed_and_Jump_to_playhead_only_when_there_is_something_to_say()
    {
        var (atStart, away, back) = await InReplayAsync((scene, replay, _) =>
        {
            (bool Speed, bool Jump) Shown() => (Named<TextBlock>(scene, "SpeedNow").IsVisible, Named<Button>(scene, "JumpToPlayhead").IsVisible);

            var first = Shown();
            replay.SpeedUpCommand.Execute(null);
            replay.Pan(TimeSpan.FromMinutes(5));
            SnapshotInput.Settle();
            var second = Shown();
            Click(scene, Named<Button>(scene, "JumpToPlayhead"));
            replay.ResetSpeedCommand.Execute(null);
            SnapshotInput.Settle();
            return Task.FromResult((first, second, Shown()));
        });

        atStart.ShouldBe((false, false));
        away.ShouldBe((true, true));
        back.ShouldBe((false, false));
    }

    [Fact]
    public async Task Speed_and_zoom_clicks_leave_the_menu_open_and_the_keys_work_once_it_is_closed()
    {
        var (speed, span, openAfter, playing) = await InReplayAsync((scene, replay, _) =>
        {
            var menu = OpenViewMenu(scene);
            var flyout = Named<Button>(scene, "ViewSettings").Flyout!;
            Click(scene, MenuButton(menu, "2×"));
            Click(scene, MenuButton(menu, "ZoomInStep"));
            Click(scene, MenuButton(menu, "ZoomInStep"));
            var chosen = (replay.SpeedText, replay.ViewSpan, ((Flyout)flyout).IsOpen);
            flyout.Hide();
            SnapshotInput.Settle();
            Press(scene, Key.Space, PhysicalKey.Space);
            return Task.FromResult((chosen.SpeedText, chosen.ViewSpan, chosen.IsOpen, replay.IsPlaying));
        });

        speed.ShouldBe("2×");
        span.ShouldBeLessThan(TimeSpan.FromMinutes(2));
        openAfter.ShouldBeTrue();
        playing.ShouldBeTrue();
    }

    [Fact]
    public async Task Whole_Run_in_the_menu_shows_the_whole_Run()
    {
        var whole = await InReplayAsync((scene, replay, _) =>
        {
            Click(scene, MenuButton(OpenViewMenu(scene), "WholeRunLine"));
            return Task.FromResult(replay.View.Contains(LogTime.Zero) && replay.View.Contains(replay.Model!.End));
        });

        whole.ShouldBeTrue();
    }

    [Fact]
    public async Task Choosing_a_follow_mode_in_the_menu_leaves_it_open_to_show_the_choice()
    {
        var (mode, open) = await InReplayAsync((scene, replay, _) =>
        {
            var menu = OpenViewMenu(scene);
            Click(scene, MenuButton(menu, "Edge scroll"));
            var flyout = (Flyout)Named<Button>(scene, "ViewSettings").Flyout!;
            return Task.FromResult((replay.FollowChoices.Single(choice => choice.IsSelected).Mode, flyout.IsOpen));
        });

        mode.ShouldBe(FollowMode.EdgeScroll);
        open.ShouldBeTrue();
    }

    [Fact]
    public async Task Timeline_settings_in_the_menu_shows_Settings_with_Follow_playhead()
    {
        var follow = await InReplayAsync((scene, replay, _) =>
        {
            Click(scene, MenuButton(OpenViewMenu(scene), "TimelineSettings"));
            SnapshotInput.Settle();
            var dropdown = Named<ComboBox>(scene, "FollowPlayhead");
            dropdown.SelectedIndex = 3;
            return Task.FromResult((dropdown.IsEffectivelyVisible, scene.Shell.Settings.FollowPlayhead!.Mode));
        });

        follow.ShouldBe((true, FollowMode.StayPut));
    }
}
