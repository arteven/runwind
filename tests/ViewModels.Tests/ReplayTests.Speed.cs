using Runwind.Core.Settings;
using Runwind.Core.Time;
using Runwind.ViewModels.Replay;
using Shouldly;

namespace Runwind.ViewModels.Tests;

// The Replay's speed: the keys and the menu, the clocks' rate and what the play bar says of it.
public partial class ReplayTests
{
    private static PlaybackSpeed SpeedOf(double rate) => PlaybackSpeed.FromRate(rate).ShouldNotBeNull();

    [Fact]
    public async Task The_speed_keys_step_through_the_four_speeds_and_Backspace_goes_back_to_1x()
    {
        var replay = await ReplayOfRunAAsync();
        replay.SpeedText.ShouldBeNull();
        var texts = new List<string?>();

        for (var press = 0; press < 3; press++)
        {
            replay.SpeedUpCommand.Execute(null);
            texts.Add(replay.SpeedText);
        }

        texts.ShouldBe(["2×", "4×", "4×"]);

        replay.ResetSpeedCommand.Execute(null);
        replay.SpeedText.ShouldBeNull();

        replay.SlowDownCommand.Execute(null);
        replay.SlowDownCommand.Execute(null);
        replay.SpeedText.ShouldBe("0.5×");
    }

    [Theory]
    [InlineData(0.5)]
    [InlineData(2)]
    [InlineData(4)]
    public async Task Speed_is_the_internal_clock_s_rate_and_changing_it_while_playing_moves_nothing(double rate)
    {
        var replay = await ReplayOfRunAAsync();
        replay.TogglePlayCommand.Execute(null);
        Play(TimeSpan.FromSeconds(1.6));
        var before = replay.Position;

        replay.SetSpeedCommand.Execute(SpeedOf(rate));

        replay.Position.ShouldBe(before);
        replay.IsPlaying.ShouldBeTrue();

        Play(TimeSpan.FromSeconds(3.2));

        (replay.Position - before).ShouldBe(TimeSpan.FromSeconds(3.2 * rate));
    }

    [Fact]
    public async Task The_menu_marks_the_speed_in_use()
    {
        var replay = await ReplayOfRunAAsync();
        replay.SpeedChoices.Select(choice => choice.Label).ShouldBe(["0.5×", "1×", "2×", "4×"]);
        replay.SpeedChoices.Single(choice => choice.IsSelected).Label.ShouldBe("1×");

        replay.SetSpeedCommand.Execute(SpeedOf(4));

        replay.SpeedChoices.Single(choice => choice.IsSelected).Label.ShouldBe("4×");
    }

    [Fact]
    public async Task The_menu_says_how_much_of_the_Run_the_view_shows()
    {
        var replay = await ReplayOfRunAAsync();
        replay.ZoomText.ShouldBe("3:00");
        var changed = new List<string?>();
        replay.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        replay.ZoomInCommand.Execute(null);

        replay.ZoomText.ShouldBe("2:00");
        changed.ShouldContain(nameof(ReplayViewModel.ZoomText));
    }

    [Fact]
    public async Task The_speed_and_follow_mode_are_kept_across_a_restart()
    {
        var replay = await ReplayOfRunAAsync();
        replay.SetSpeedCommand.Execute(SpeedOf(2));
        replay.NextFollowModeCommand.Execute(null);
        await replay.SaveTask;
        replay.BackCommand.Execute(null);

        var (shell, library) = await RestartAsync();
        var another = await ReplayOfAnotherRunAsync(shell, library);

        another.SpeedText.ShouldBe("2×");
        another.FollowChoices.Single(choice => choice.IsSelected).Mode.ShouldBe(FollowMode.Scroll);
        another.TogglePlayCommand.Execute(null);
        Play(TimeSpan.FromSeconds(3.2));
        (another.Position - LogTime.KeyStart).ShouldBe(TimeSpan.FromSeconds(6.4));
    }

    [Theory]
    [InlineData(3.0)]
    [InlineData(0.0)]
    public async Task A_saved_speed_that_is_not_one_of_the_four_plays_at_1x(double saved)
    {
        _harness.ViewSettingsStore.Saved = new ViewSettings(Speed: saved, FollowMode: "sideways");

        var replay = await ReplayOfRunAAsync();

        replay.SpeedText.ShouldBeNull();
        replay.FollowChoices.Single(choice => choice.IsSelected).Mode.ShouldBe(FollowMode.Page);
    }

    [Fact]
    public async Task A_speed_that_cannot_be_saved_still_applies_and_the_play_bar_says_so()
    {
        var replay = await ReplayOfRunAAsync();
        _harness.ViewSettingsStore.SaveFailure = new IOException("disk full");

        replay.SpeedUpCommand.Execute(null);
        await replay.SaveTask;

        replay.SpeedText.ShouldBe("2×");
        replay.ShowsViewSettingUnsaved.ShouldBeTrue();
    }

    [Fact]
    public async Task A_later_save_of_another_setting_writes_the_one_that_failed_before_the_icon_clears()
    {
        var replay = await ReplayOfRunAAsync();
        _harness.ViewSettingsStore.SaveFailure = new IOException("disk full");
        replay.SpeedUpCommand.Execute(null);
        await replay.SaveTask;

        _harness.ViewSettingsStore.SaveFailure = null;
        replay.ZoomInCommand.Execute(null);
        await replay.SaveTask;

        _harness.ViewSettingsStore.Saved.Speed.ShouldBe(2);
        replay.ShowsViewSettingUnsaved.ShouldBeFalse();
    }

    [Fact]
    public async Task Footage_plays_at_the_chosen_speed_and_the_playhead_keeps_with_it()
    {
        var replay = await ReplayWithAsync(HealerTwitch);
        replay.SetSpeedCommand.Execute(SpeedOf(2));
        Player.Speed.Rate.ShouldBe(2);
        replay.TogglePlayCommand.Execute(null);

        Watch(TimeSpan.FromSeconds(10));

        replay.Position.ShouldBe(KeyStartPlus(20));
    }

    [Theory]
    [InlineData(0.5, 50)]
    [InlineData(4, 400)]
    public async Task Between_the_player_s_reports_the_Footage_playhead_moves_on_at_the_speed(double rate, long movedMs)
    {
        var replay = await ReplayWithAsync(HealerTwitch);
        replay.SetSpeedCommand.Execute(SpeedOf(rate));
        replay.TogglePlayCommand.Execute(null);
        var from = replay.Position;

        // The player says nothing for 100 ms.
        _harness.Time.Advance(TimeSpan.FromMilliseconds(100));

        (replay.Position - from).ShouldBe(TimeSpan.FromMilliseconds(movedMs));
    }

    [Fact]
    public async Task A_speed_chosen_before_the_Run_opens_is_the_Footage_s_from_the_start()
    {
        _harness.ViewSettingsStore.Saved = new ViewSettings(Speed: 0.5);

        await ReplayWithAsync(HealerTwitch);

        Player.Speed.Rate.ShouldBe(0.5);
    }

    [Fact]
    public async Task Both_players_of_a_Resync_go_at_the_chosen_speed()
    {
        var replay = await ReplayWithAsync(HealerTwitch);
        replay.SetSpeedCommand.Execute(SpeedOf(2));
        replay.ResyncCommand.Execute(null);
        replay.ToggleTimelinePlayCommand.Execute(null);

        Play(TimeSpan.FromSeconds(3.2));

        (replay.Position - LogTime.KeyStart).ShouldBe(TimeSpan.FromSeconds(6.4));

        replay.SetSpeedCommand.Execute(SpeedOf(4));

        Player.Speed.Rate.ShouldBe(4);
    }

    [Fact]
    public async Task A_speed_the_video_refuses_is_said_on_the_play_bar_until_one_it_takes()
    {
        var replay = await ReplayWithAsync(HealerTwitch);
        replay.ShowsSpeedError.ShouldBeFalse();
        Player.SpeedFailureReason = "mpv could not set the speed";

        replay.SetSpeedCommand.Execute(SpeedOf(2));

        replay.SpeedError.ShouldBe("The video couldn't play at 2×.");
        replay.ShowsSpeedError.ShouldBeTrue();

        Player.SpeedFailureReason = null;
        replay.SetSpeedCommand.Execute(SpeedOf(4));

        replay.ShowsSpeedError.ShouldBeFalse();
    }

    [Fact]
    public async Task A_saved_speed_the_video_refuses_as_it_opens_is_said_too()
    {
        _harness.ViewSettingsStore.Saved = new ViewSettings(Speed: 2);
        Player.SpeedFailureReason = "mpv could not set the speed";

        var replay = await ReplayWithAsync(HealerTwitch);

        replay.SpeedError.ShouldBe("The video couldn't play at 2×.");
    }

    [Fact]
    public async Task A_speed_the_video_refuses_during_a_Resync_is_said_and_stays_said_after_it()
    {
        var replay = await ReplayWithAsync(HealerTwitch);
        replay.ResyncCommand.Execute(null);
        Player.SpeedFailureReason = "mpv could not set the speed";

        replay.SetSpeedCommand.Execute(SpeedOf(2));

        replay.SpeedError.ShouldBe("The video couldn't play at 2×.");

        replay.RestorePreviousSyncCommand.Execute(null);

        replay.SpeedError.ShouldBe("The video couldn't play at 2×.");
    }

    [Fact]
    public async Task A_refused_speed_is_no_longer_said_once_the_video_is_gone()
    {
        var replay = await ReplayWithAsync(HealerTwitch);
        Player.SpeedFailureReason = "mpv could not set the speed";
        replay.SetSpeedCommand.Execute(SpeedOf(2));

        _harness.Resolver.Set(HealersVideo, Removed);

        Player.FailFootage("The stream dropped.");

        replay.ShowsSpeedError.ShouldBeFalse();
    }
}
