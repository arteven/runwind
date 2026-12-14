using Microsoft.Extensions.Logging;
using Runwind.Core.Footage;
using Runwind.Testing;
using Runwind.ViewModels.Replay;
using Shouldly;

namespace Runwind.ViewModels.Tests;

// The video in its own window: which Replay has one, what the main window keeps, and that moving the video there and
// back changes nothing about how the Replay plays.
public partial class ReplayTests
{
    // The names of the Footage's properties that change, in the order they are told.
    private static List<string> ToldBy(ReplayFootage footage)
    {
        var told = new List<string>();
        footage.PropertyChanged += (_, e) => told.Add(e.PropertyName!);
        return told;
    }

    [Fact]
    public async Task Detach_moves_the_video_into_its_own_window_while_it_plays_on()
    {
        var replay = await ReplayWithAsync(HealerTwitch);
        replay.TogglePlayCommand.Execute(null);
        Watch(TimeSpan.FromSeconds(5));
        var sync = replay.SyncStatus;

        replay.DetachCommand.Execute(null);

        replay.IsDetached.ShouldBeTrue();
        _shell.DetachedReplay.ShouldBeSameAs(replay);
        replay.Footage.DockedVideo.ShouldBeNull();
        replay.Footage.DetachedVideo.ShouldBeSameAs(replay.Footage);
        replay.ShowsDockedFootageArea.ShouldBeFalse();
        Player.IsPlaying.ShouldBeTrue();
        Watch(TimeSpan.FromSeconds(5));
        replay.Position.ShouldBe(KeyStartPlus(10));
        replay.SyncStatus.ShouldBe(sync);
    }

    [Fact]
    public async Task Dock_brings_the_video_back_while_it_plays_on()
    {
        var replay = await ReplayWithAsync(HealerTwitch);
        replay.DetachCommand.Execute(null);
        replay.TogglePlayCommand.Execute(null);
        Watch(TimeSpan.FromSeconds(5));
        var sync = replay.SyncStatus;

        replay.DockCommand.Execute(null);

        replay.IsDetached.ShouldBeFalse();
        _shell.DetachedReplay.ShouldBeNull();
        replay.Footage.DockedVideo.ShouldBeSameAs(replay.Footage);
        replay.Footage.DetachedVideo.ShouldBeNull();
        replay.ShowsDockedFootageArea.ShouldBeTrue();
        Player.IsPlaying.ShouldBeTrue();
        Watch(TimeSpan.FromSeconds(5));
        replay.Position.ShouldBe(KeyStartPlus(10));
        replay.SyncStatus.ShouldBe(sync);
    }

    // mpv draws into one surface at a time, so the one that goes has to be gone before the other comes.
    [Fact]
    public async Task The_window_losing_the_video_is_told_before_the_one_getting_it()
    {
        var replay = await ReplayWithAsync(HealerTwitch);
        var told = ToldBy(replay.Footage);

        replay.DetachCommand.Execute(null);
        told.ShouldBe([nameof(ReplayFootage.DockedVideo), nameof(ReplayFootage.DetachedVideo)]);

        told.Clear();
        replay.DockCommand.Execute(null);
        told.ShouldBe([nameof(ReplayFootage.DetachedVideo), nameof(ReplayFootage.DockedVideo)]);
    }

    [Fact]
    public async Task A_Resync_goes_on_while_the_video_moves_between_the_windows()
    {
        var replay = await ResyncingAsync();
        var video = replay.Unlinked;

        replay.DetachCommand.Execute(null);

        replay.Unlinked.ShouldBeSameAs(video);
        replay.RestorePreviousSyncCommand.CanExecute(null).ShouldBeTrue();
        replay.DockCommand.Execute(null);
        replay.Unlinked.ShouldBeSameAs(video);
    }

    [Fact]
    public async Task The_chip_names_whose_video_is_out_and_follows_the_picker()
    {
        var replay = await ReplayWithAsync(HealerTwitch, TankTwitch);
        replay.DetachCommand.Execute(null);
        var changed = new List<string>();
        replay.PropertyChanged += (_, e) => changed.Add(e.PropertyName!);
        replay.DetachedCaption.ShouldBe("Healer1 POV in its own window");

        replay.SelectFootageCommand.Execute(replay.Footage.Items.Single(item => item.Pov == "Tank1"));
        await replay.FootageTask;

        replay.DetachedCaption.ShouldBe("Tank1 POV in its own window");
        changed.ShouldContain(nameof(ReplayViewModel.DetachedCaption));
        replay.IsDetached.ShouldBeTrue();
    }

    [Fact]
    public async Task The_video_windows_picker_says_which_of_the_Footage_is_on()
    {
        var replay = await ReplayWithAsync(HealerTwitch, TankTwitch);

        replay.Footage.Selected!.PovCaption.ShouldBe("Healer1 POV");
        replay.Footage.SelectedDetail.ShouldBe("Twitch · 1 of 2");

        replay.SelectFootageCommand.Execute(replay.Footage.Items[1]);
        await replay.FootageTask;
        replay.Footage.SelectedDetail.ShouldBe("Twitch · 2 of 2");
    }

    [Fact]
    public async Task A_Runs_only_Footage_has_no_place_to_count()
    {
        var replay = await ReplayWithAsync(HealerTwitch);

        replay.Footage.SelectedDetail.ShouldBe("Twitch");
    }

    [Fact]
    public async Task A_Run_without_Footage_has_no_video_to_detach()
    {
        var replay = await ReplayWithAsync();

        replay.DetachCommand.Execute(null);

        replay.IsDetached.ShouldBeFalse();
        _shell.DetachedReplay.ShouldBeNull();
    }

    [Fact]
    public async Task With_no_Footage_that_can_play_there_is_no_video_to_detach()
    {
        _harness.Resolver.Set(new FootageLocator.Twitch(HealerVideo), new FootageResolution.Unavailable("the VOD was removed"));
        var replay = await ReplayWithAsync(HealerTwitch);
        await replay.ChecksTask;

        replay.DetachCommand.Execute(null);

        replay.IsDetached.ShouldBeFalse();
    }

    [Fact]
    public async Task Footage_that_fails_while_detached_leaves_the_window_open_with_the_picker_to_say_so()
    {
        var replay = await ReplayWithAsync(HealerTwitch);
        replay.DetachCommand.Execute(null);
        _harness.Resolver.Set(new FootageLocator.Twitch(HealerVideo), new FootageResolution.Unavailable("the video was removed"));

        Player.FailFootage("the stream ended");

        replay.IsDetached.ShouldBeTrue();
        _shell.DetachedReplay.ShouldBeSameAs(replay);
        replay.Footage.DetachedVideo.ShouldBeNull();
        replay.Footage.Selected!.IsUnavailable.ShouldBeTrue();
        replay.ShowsTimeline.ShouldBeTrue();
        replay.DockCommand.Execute(null);
        replay.DetachCommand.Execute(null);
        replay.IsDetached.ShouldBeFalse();
    }

    [Fact]
    public async Task Back_takes_the_video_window_with_it()
    {
        var replay = await ReplayWithAsync(HealerTwitch);
        replay.DetachCommand.Execute(null);

        replay.BackCommand.Execute(null);

        _shell.DetachedReplay.ShouldBeNull();
        _shell.CurrentScreen.ShouldBeSameAs(Library);
    }

    [Fact]
    public async Task A_Replay_opened_again_starts_with_the_video_docked()
    {
        var replay = await ReplayWithAsync(HealerTwitch);
        replay.DetachCommand.Execute(null);
        replay.BackCommand.Execute(null);

        Library.Runs[0].OpenCommand.Execute(null);

        var again = (ReplayViewModel)_shell.CurrentScreen;
        again.IsDetached.ShouldBeFalse();
        _shell.DetachedReplay.ShouldBeNull();
    }

    [Fact]
    public async Task Settings_leaves_the_video_window_up_with_the_video_paused()
    {
        var replay = await ReplayWithAsync(HealerTwitch);
        replay.DetachCommand.Execute(null);
        replay.TogglePlayCommand.Execute(null);

        replay.OpenTimelineSettingsCommand.Execute(null);

        _shell.CurrentScreen.ShouldBeSameAs(_shell.Settings);
        _shell.DetachedReplay.ShouldBeSameAs(replay);
        Player.IsPlaying.ShouldBeFalse();
    }

    [Fact]
    public async Task The_video_can_be_detached_while_the_Run_still_waits_for_its_Log()
    {
        KnowVideos(HealerVideo);
        _harness.Know(RunAWith(HealerTwitch));
        await StartAsync();
        await OpenRunAsync(RunA);
        Library.Runs[0].OpenCommand.Execute(null);
        var replay = (ReplayViewModel)_shell.CurrentScreen;
        await replay.FootageTask;
        replay.IsAwaitingLog.ShouldBeTrue();

        replay.DetachCommand.Execute(null);

        _shell.DetachedReplay.ShouldBeSameAs(replay);
    }

    [Fact]
    public async Task Moving_the_video_is_logged()
    {
        var replay = await ReplayWithAsync(HealerTwitch);

        replay.DetachCommand.Execute(null);
        replay.DockCommand.Execute(null);

        var messages = _harness.ReplayLogger.Collector.GetSnapshot().Where(record => record.Level == LogLevel.Information).Select(record => record.Message).ToList();
        messages.ShouldContain(message => message.Contains("own window"));
        messages.ShouldContain(message => message.Contains("docked"));
    }
}
