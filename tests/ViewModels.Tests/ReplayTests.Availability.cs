using Runwind.Core.Footage;
using Runwind.Core.Library;
using Runwind.Core.Time;
using Runwind.Core.Tools;
using Runwind.Testing;
using Runwind.ViewModels.Replay;
using Shouldly;

namespace Runwind.ViewModels.Tests;

// The availability check as the Replay shows it: in the picker, and in falling back to the timeline.
public partial class ReplayTests
{
    private const string RemovedReason = "the video was removed";

    private static readonly FootageLocator HealersFootage = new FootageLocator.Twitch(HealerVideo);
    private static readonly FootageLocator TanksFootage = new FootageLocator.Twitch(TankVideo);

    private static FootageResolution Removed => new FootageResolution.Unavailable(RemovedReason);

    // As an earlier opening of the Run would have left it.
    private async Task<ReplayViewModel> ReplayOfRunKeptAsUnavailableAsync(params string[] unavailable)
    {
        var replay = await ReplayWithAsync(HealerTwitch, TankTwitch);
        replay.BackCommand.Execute(null);
        var kept = _harness.Store.Runs.Single();
        var check = new FootageCheck(new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero), RemovedReason);
        _harness.Store.Seed(
            kept with { Footage = [.. kept.Footage.Select(footage => unavailable.Contains(footage.Locator.Id) ? footage with { Check = check } : footage)] },
            RunAWith(HealerTwitch, TankTwitch).ToBytes());

        var library = _harness.Restart();
        await library.LoadAsync(Cancel);
        _harness.Resolver.Resolved.Clear();
        _harness.Resolver.Checked.Clear();
        var reopened = _harness.Replays.Create(library.Runs.Single().Run);
        reopened.StartLoading();
        await reopened.LoadTask;
        await reopened.FootageTask;
        return reopened;
    }

    [Fact]
    public async Task Every_Footage_is_checked_every_time_the_Run_opens()
    {
        var replay = await ReplayWithAsync(HealerTwitch, TankYouTube, TankTwitch);
        _harness.Resolver.Checked.Clear();

        replay.BackCommand.Execute(null);
        Library.Runs.Single().OpenCommand.Execute(null);

        _harness.Resolver.Checked.ShouldBe([HealersFootage, new FootageLocator.YouTube("abcDEF12345"), TanksFootage]);
    }

    [Fact]
    public async Task Building_the_model_again_does_not_check_again()
    {
        var replay = await ReplayWithAsync(HealerTwitch);
        _harness.Resolver.Checked.Clear();

        replay.StartLoading();
        await replay.LoadTask;

        _harness.Resolver.Checked.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_Footage_bar_shows_the_ring_until_the_checks_are_done()
    {
        var gate = new TaskCompletionSource();
        _harness.Resolver.CheckGate = gate.Task;

        // Nothing is being opened: every Footage was thought gone.
        var replay = await ReplayOfRunKeptAsUnavailableAsync(HealerVideo, TankVideo);
        replay.Footage.IsResolving.ShouldBeFalse();
        replay.Footage.ShowsRing.ShouldBeTrue();

        gate.SetResult();
        await replay.ChecksTask;
        await replay.FootageTask;

        replay.Footage.ShowsRing.ShouldBeFalse();
    }

    [Fact]
    public async Task A_check_still_under_way_from_the_Library_is_joined_not_run_again()
    {
        _harness.Resolver.CheckGate = new TaskCompletionSource().Task;

        var replay = await ReplayWithAsync(HealerTwitch);

        _harness.Resolver.Checked.ShouldBe([HealersFootage]);
        replay.Footage.ShowsRing.ShouldBeTrue();
    }

    [Theory]
    [InlineData(RemovedReason)]
    [InlineData("the video is private")]
    public async Task Footage_found_gone_is_unavailable_in_the_picker_without_being_chosen(string reason)
    {
        _harness.Resolver.Set(TanksFootage, new FootageResolution.Unavailable(reason));

        var replay = await ReplayWithAsync(HealerTwitch, TankTwitch);

        var tank = replay.Footage.Items[1];
        tank.IsUnavailable.ShouldBeTrue();
        tank.Problem.ShouldBe($"Twitch: {reason} · checked on open");
        replay.Footage.Selected.ShouldNotBeNull().Pov.ShouldBe("Healer1");
        replay.Footage.ShowsVideo.ShouldBeTrue();
        replay.SelectFootageCommand.Execute(tank);
        replay.Footage.Selected.Pov.ShouldBe("Healer1");
    }

    [Fact]
    public async Task With_every_Footage_unavailable_the_Replay_is_the_timeline_alone_under_the_Footage_bar()
    {
        _harness.Resolver.Set(HealersFootage, Removed);
        _harness.Resolver.Set(TanksFootage, Removed);

        var replay = await ReplayWithAsync(HealerTwitch, TankTwitch);

        replay.ShowsFootageArea.ShouldBeTrue();
        replay.Footage.HasFootage.ShouldBeTrue();
        replay.Footage.Items.ShouldAllBe(item => item.IsUnavailable);
        replay.Footage.ShowsVideo.ShouldBeFalse();
        replay.Footage.IsResolving.ShouldBeFalse();
        replay.SyncStatus.ShouldBeNull();
        replay.CanStepFrames.ShouldBeFalse();
        replay.TogglePlayCommand.Execute(null);
        _harness.Time.Advance(TimeSpan.FromSeconds(2));
        replay.Position.ShouldBe(KeyStartPlus(2));
    }

    [Fact]
    public async Task Footage_gone_last_time_is_struck_through_until_this_check_answers()
    {
        var gate = new TaskCompletionSource();
        _harness.Resolver.Set(TanksFootage, Removed);
        _harness.Resolver.CheckGate = gate.Task;

        var replay = await ReplayOfRunKeptAsUnavailableAsync(TankVideo);

        var tank = replay.Footage.Items[1];
        tank.Problem.ShouldBe($"Twitch: {RemovedReason} · checked Dec 1");
        replay.Footage.Selected.ShouldNotBeNull().Pov.ShouldBe("Healer1");

        gate.SetResult();
        await replay.ChecksTask;

        tank.Problem.ShouldBe($"Twitch: {RemovedReason} · checked on open");
    }

    [Fact]
    public async Task The_Replay_starts_on_Footage_not_known_to_be_gone()
    {
        _harness.Resolver.CheckGate = new TaskCompletionSource().Task;

        var replay = await ReplayOfRunKeptAsUnavailableAsync(HealerVideo);

        replay.Footage.Selected.ShouldNotBeNull().Pov.ShouldBe("Tank1");
        _harness.Resolver.Resolved.ShouldBe([TanksFootage]);
    }

    [Fact]
    public async Task Footage_found_back_again_can_be_chosen()
    {
        var replay = await ReplayOfRunKeptAsUnavailableAsync(TankVideo);

        var tank = replay.Footage.Items[1];
        tank.IsUnavailable.ShouldBeFalse();
        replay.SelectFootageCommand.Execute(tank);
        await replay.FootageTask;
        replay.Footage.Selected.ShouldNotBeNull().Pov.ShouldBe("Tank1");
        replay.Footage.ShowsVideo.ShouldBeTrue();
    }

    [Fact]
    public async Task The_video_comes_on_when_Footage_thought_gone_is_found_back_and_nothing_else_plays()
    {
        var gate = new TaskCompletionSource();
        _harness.Resolver.CheckGate = gate.Task;
        var replay = await ReplayOfRunKeptAsUnavailableAsync(HealerVideo, TankVideo);
        replay.Footage.ShowsVideo.ShouldBeFalse();
        _harness.Resolver.Resolved.ShouldBeEmpty();
        replay.SeekTo(KeyStartPlus(60));

        gate.SetResult();
        await replay.ChecksTask;
        await replay.FootageTask;

        replay.Footage.Selected.ShouldNotBeNull().Pov.ShouldBe("Healer1");
        replay.Footage.ShowsVideo.ShouldBeTrue();
        replay.Position.ShouldBe(KeyStartPlus(60));
        Player.Position.ShouldBe(new FootageTime(HealerKeyStart.Milliseconds + 60_000));
    }

    [Fact]
    public async Task Chosen_Footage_found_gone_before_its_video_was_asked_for_gives_way_to_one_that_can_play()
    {
        var checks = new TaskCompletionSource();
        var log = new TaskCompletionSource();
        _harness.Resolver.CheckGate = checks.Task;
        _harness.Resolver.Set(HealersFootage, Removed);
        KnowVideos(HealerVideo, TankVideo);
        _harness.Know(RunAWith(HealerTwitch, TankTwitch));
        await StartAsync();
        await OpenRunAsync(RunA, _runALogLink);
        _harness.Store.ReadLogGate = log.Task;
        Library.Runs.Single().OpenCommand.Execute(null);
        var replay = _shell.CurrentScreen.ShouldBeOfType<ReplayViewModel>();

        // The answer is in while the model is still being built.
        checks.SetResult();
        await replay.ChecksTask;
        log.SetResult();
        await replay.LoadTask;
        await replay.FootageTask;

        replay.Footage.Selected.ShouldNotBeNull().Pov.ShouldBe("Tank1");
        replay.Footage.ShowsVideo.ShouldBeTrue();
        _harness.Resolver.Resolved.ShouldBe([TanksFootage]);
    }

    [Fact]
    public async Task With_all_thought_gone_the_one_found_back_comes_on_though_it_was_not_the_one_chosen()
    {
        var gate = new TaskCompletionSource();
        _harness.Resolver.CheckGate = gate.Task;
        _harness.Resolver.Set(HealersFootage, Removed);
        var replay = await ReplayOfRunKeptAsUnavailableAsync(HealerVideo, TankVideo);
        replay.Footage.Selected.ShouldNotBeNull().Pov.ShouldBe("Healer1");

        gate.SetResult();
        await replay.ChecksTask;
        await replay.FootageTask;

        replay.Footage.Selected.Pov.ShouldBe("Tank1");
        replay.Footage.ShowsVideo.ShouldBeTrue();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Only_a_check_that_could_not_find_out_leaves_the_chosen_Footage_to_the_video(bool toolMissing)
    {
        _harness.Resolver.SetCheck(HealersFootage, toolMissing ? new FootageAvailability.ToolMissing(new ToolProblem(Tool.YtDlp)) : new FootageAvailability.Unknown("yt-dlp took too long"));

        var replay = await ReplayWithAsync(HealerTwitch);

        replay.Footage.Selected.ShouldNotBeNull().IsUnavailable.ShouldBe(toolMissing);
        replay.Footage.ShowsVideo.ShouldBe(!toolMissing);
    }

    [Fact]
    public async Task A_check_that_could_not_find_out_leaves_the_other_Footage_to_be_chosen()
    {
        _harness.Resolver.SetCheck(TanksFootage, new FootageAvailability.Unknown("yt-dlp took too long"));
        var replay = await ReplayWithAsync(HealerTwitch, TankTwitch);

        var tank = replay.Footage.Items[1];
        tank.Problem.ShouldBeNull();
        replay.SelectFootageCommand.Execute(tank);
        await replay.FootageTask;

        replay.Footage.Selected.ShouldNotBeNull().Pov.ShouldBe("Tank1");
        replay.Footage.ShowsVideo.ShouldBeTrue();
    }

    [Fact]
    public async Task A_check_that_could_not_find_out_leaves_what_was_known_in_the_picker()
    {
        _harness.Resolver.SetCheck(TanksFootage, new FootageAvailability.Unknown("yt-dlp took too long"));

        var replay = await ReplayOfRunKeptAsUnavailableAsync(TankVideo);

        replay.Footage.Items[1].Problem.ShouldBe($"Twitch: {RemovedReason} · checked Dec 1");
    }

    [Fact]
    public async Task A_check_that_answers_late_does_not_take_away_the_video_that_is_on()
    {
        var gate = new TaskCompletionSource();
        _harness.Resolver.CheckGate = gate.Task;
        _harness.Resolver.SetCheck(HealersFootage, new FootageAvailability.Gone(RemovedReason));
        var replay = await ReplayWithAsync(HealerTwitch);
        replay.TogglePlayCommand.Execute(null);

        gate.SetResult();
        await replay.ChecksTask;

        replay.Footage.Selected.ShouldNotBeNull().IsUnavailable.ShouldBeFalse();
        replay.Footage.ShowsVideo.ShouldBeTrue();
        replay.IsPlaying.ShouldBeTrue();
    }

    [Fact]
    public async Task A_video_that_failed_stays_unavailable_when_its_check_says_otherwise()
    {
        var gate = new TaskCompletionSource();
        _harness.Resolver.CheckGate = gate.Task;
        var replay = await ReplayWithAsync(HealerTwitch, TankTwitch);
        _harness.Resolver.Set(HealersFootage, new FootageResolution.Unavailable("loading failed"));
        Player.FailFootage("the stream dropped");
        replay.SelectFootageCommand.Execute(replay.Footage.Items[1]);
        await replay.FootageTask;

        gate.SetResult();
        await replay.ChecksTask;

        replay.Footage.Items[0].Problem.ShouldNotBeNull().ShouldContain("loading failed");
    }

    [Fact]
    public async Task A_Run_without_a_Log_is_checked_and_falls_back_the_same_way()
    {
        _harness.Resolver.Set(HealersFootage, Removed);
        KnowVideos(HealerVideo);
        _harness.Know(RunAWith(HealerTwitch));
        await StartAsync();
        await OpenRunAsync(RunA);

        Library.Runs.Single().OpenCommand.Execute(null);
        var replay = _shell.CurrentScreen.ShouldBeOfType<ReplayViewModel>();
        await replay.LoadTask;

        replay.IsAwaitingLog.ShouldBeTrue();
        replay.Footage.Items.ShouldHaveSingleItem().IsUnavailable.ShouldBeTrue();
        replay.Footage.ShowsVideo.ShouldBeFalse();
    }

    [Fact]
    public async Task A_check_that_answers_after_the_Replay_is_left_changes_nothing_on_it()
    {
        var gate = new TaskCompletionSource();
        _harness.Resolver.CheckGate = gate.Task;
        _harness.Resolver.Set(TanksFootage, Removed);
        var replay = await ReplayWithAsync(HealerTwitch, TankTwitch);
        var checks = replay.ChecksTask;

        replay.BackCommand.Execute(null);
        gate.SetResult();
        await checks;

        replay.Footage.Items[1].IsUnavailable.ShouldBeFalse();
        Library.Runs.Single().FootageCells[1].IsUnavailable.ShouldBeTrue();
    }
}
