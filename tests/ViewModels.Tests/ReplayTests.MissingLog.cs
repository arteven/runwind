using Runwind.Core.Footage;
using Runwind.Core.Replay;
using Runwind.Core.Time;
using Runwind.Testing;
using Runwind.ViewModels.Replay;
using Shouldly;

namespace Runwind.ViewModels.Tests;

// A Run without a Log: its Replay screen, where the Log is attached later.
public partial class ReplayTests
{
    // Run A with loggers and players on several realms.
    private static RaiderIoRunJson RunALoggedBy(params string[] loggers) => new()
    {
        Season = RunA.Season,
        Id = RunA.Id,
        Dungeon = RunA.Dungeon,
        Level = RunA.Level,
        Region = "EU",
        CompletedAt = RunA.CompletedAt,
        ClearTime = RunA.ClearTime,
        Timer = RunA.Timer,
        Chests = RunA.Chests,
        Roster =
        [
            new("Tank1", "tank", "Protection", "Paladin") { Realm = "hyjal" },
            new("Healer1", "healer", "Restoration", "Shaman") { Realm = "ysondre" },
            new("Dps1", "dps", "Havoc", "Demon Hunter") { Realm = "burning-legion" },
        ],
        Loggers = loggers,
    };

    // Run A, opened without a Log link, then its Replay opened from the row.
    private async Task<ReplayViewModel> ReplayWithoutLogAsync()
    {
        await StartAsync();
        await OpenRunAsync(RunA);
        return await OpenReplayOfTopRowAsync();
    }

    private async Task<ReplayViewModel> OpenReplayOfTopRowAsync()
    {
        Library.Runs[0].OpenCommand.Execute(null);
        var replay = _shell.CurrentScreen.ShouldBeOfType<ReplayViewModel>();
        await replay.LoadTask;
        return replay;
    }

    [Fact]
    public async Task A_Run_without_a_Log_opens_to_its_Replay_with_the_attach_block()
    {
        await StartAsync();
        await OpenRunAsync(RunA);
        var row = Library.Runs.Single();
        row.ShowsNoLog.ShouldBeTrue();
        row.OpenCommand.CanExecute(null).ShouldBeTrue();
        row.CanOpenReplay.ShouldBeTrue();

        var replay = await OpenReplayOfTopRowAsync();

        replay.Title.ShouldBe("Den of Nalorakk +24");
        replay.IsAwaitingLog.ShouldBeTrue();
        replay.ShowsTimeline.ShouldBeFalse();
        replay.ErrorMessage.ShouldBeNull();
        replay.TogglePlayCommand.CanExecute(null).ShouldBeFalse();
    }

    [Fact]
    public async Task The_Find_links_are_the_pages_of_the_characters_who_logged_the_Run()
    {
        _harness.Know(RunALoggedBy("Dps1", "Healer1"));

        var replay = await ReplayWithoutLogAsync();

        replay.FindLinks.Select(link => (link.Name, link.Url)).ShouldBe(
        [
            ("Dps1", "https://www.warcraftlogs.com/character/eu/burning-legion/Dps1"),
            ("Healer1", "https://www.warcraftlogs.com/character/eu/ysondre/Healer1"),
        ]);
        replay.HasFindLinks.ShouldBeTrue();
    }

    [Theory]
    [InlineData]
    [InlineData("Stranger")]
    public async Task With_no_logger_among_the_party_the_Find_links_are_for_the_roster(params string[] loggers)
    {
        _harness.Know(RunALoggedBy(loggers));

        var replay = await ReplayWithoutLogAsync();

        replay.FindLinks.Select(link => link.Name).ShouldBe(["Tank1", "Healer1", "Dps1"]);
    }

    // Attaching there

    private const string PrivateCode = "PrivateReport001";

    private async Task AttachAsync(ReplayViewModel replay, string link)
    {
        replay.AttachLink = link;
        await replay.AttachCommand.ExecuteAsync(null);
        await replay.LoadTask;
    }

    [Fact]
    public async Task Attaching_the_Log_builds_the_timeline_without_leaving_the_screen()
    {
        var replay = await ReplayWithoutLogAsync();

        await AttachAsync(replay, _runALogLink);

        _shell.CurrentScreen.ShouldBeSameAs(replay);
        replay.ShowsTimeline.ShouldBeTrue();
        replay.IsAwaitingLog.ShouldBeFalse();
        replay.Model.ShouldNotBeNull().Pulls.Length.ShouldBe(12);
        replay.Position.ShouldBe(LogTime.KeyStart);
        replay.TogglePlayCommand.CanExecute(null).ShouldBeTrue();
        replay.LogStatus.IsShown.ShouldBeFalse();
        var row = Library.Runs.Single();
        row.HasLog.ShouldBeTrue();
        row.ShowsNoLog.ShouldBeFalse();
    }

    [Fact]
    public async Task While_the_Log_downloads_there_is_progress_and_no_second_attach()
    {
        var replay = await ReplayWithoutLogAsync();
        var gate = new TaskCompletionSource();
        _harness.LogSource.Gate = gate.Task;
        replay.AttachLink = _runALogLink;

        var attaching = replay.AttachCommand.ExecuteAsync(null);

        replay.LogStatus.ShowsProgress.ShouldBeTrue();
        replay.LogStatus.Text.ShouldBe("Downloading Log…");
        replay.CanAttach.ShouldBeFalse();
        replay.AttachCommand.CanExecute(null).ShouldBeFalse();
        replay.IsAwaitingLog.ShouldBeTrue();
        gate.SetResult();
        await attaching;
        await replay.LoadTask;
        replay.ShowsTimeline.ShouldBeTrue();
    }

    [Theory]
    [InlineData("https://example.com/nothing", "That isn't a Warcraft Logs report link. It should look like warcraftlogs.com/reports/…")]
    [InlineData("https://www.warcraftlogs.com/reports/PrivateReport001", "This Log is private. Make it unlisted or public on Warcraft Logs.")]
    [InlineData("https://www.warcraftlogs.com/reports/NoSuchReport0001", "Can't read this Log — it may be private or deleted.")]
    [InlineData("", "That isn't a Warcraft Logs report link. It should look like warcraftlogs.com/reports/…")]
    public async Task A_refused_Log_says_why_under_the_field_and_leaves_the_Run_as_it_was(string link, string reason)
    {
        _harness.LogSource.MakePrivate(PrivateCode);
        var replay = await ReplayWithoutLogAsync();

        await AttachAsync(replay, link);

        replay.LogStatus.ShowsFailure.ShouldBeTrue();
        replay.LogStatus.Text.ShouldBe(reason);
        replay.IsAwaitingLog.ShouldBeTrue();
        replay.CanAttach.ShouldBeTrue();
        replay.AttachLink.ShouldBe(link);
        Library.Runs.Single().HasLog.ShouldBeFalse();
    }

    [Fact]
    public async Task A_mismatched_Log_is_refused_with_the_words_used_when_opening()
    {
        _harness.Know(RunB);
        await StartAsync();
        await OpenRunAsync(RunB, _runALogLink);
        var whenOpening = Library.Runs.Single().LogStatus.Text.ShouldNotBeNull();
        var replay = await OpenReplayOfTopRowAsync();

        // Opening the Run takes its line away, and the attach block starts clean.
        replay.LogStatus.IsShown.ShouldBeFalse();
        await AttachAsync(replay, _runALogLink);

        replay.LogStatus.Text.ShouldBe(whenOpening);
        whenOpening.ShouldStartWith("This Log doesn't match the Run:");
    }

    [Fact]
    public async Task Editing_the_link_takes_the_refusal_away()
    {
        var replay = await ReplayWithoutLogAsync();
        await AttachAsync(replay, "nonsense");

        replay.AttachLink = _runALogLink;

        replay.LogStatus.IsShown.ShouldBeFalse();
    }

    [Fact]
    public async Task With_the_points_used_up_the_attach_waits_in_amber_and_resumes_by_itself()
    {
        var replay = await ReplayWithoutLogAsync();
        _harness.LogSource.UsePointsUpAfter(4, TimeSpan.FromMinutes(20));
        replay.AttachLink = _runALogLink;

        var attaching = replay.AttachCommand.ExecuteAsync(null);

        replay.LogStatus.ShowsWait.ShouldBeTrue();
        replay.LogStatus.Text.ShouldBe("Warcraft Logs points used up · resumes 12:20");
        replay.CanAttach.ShouldBeFalse();
        _harness.Time.Advance(TimeSpan.FromMinutes(20));
        await attaching;
        await replay.LoadTask;
        replay.ShowsTimeline.ShouldBeTrue();
    }

    [Fact]
    public async Task A_download_goes_on_after_the_screen_is_left_and_shows_on_the_Library_row()
    {
        var replay = await ReplayWithoutLogAsync();
        var gate = new TaskCompletionSource();
        _harness.LogSource.Gate = gate.Task;
        replay.AttachLink = _runALogLink;
        var attaching = replay.AttachCommand.ExecuteAsync(null);

        replay.BackCommand.Execute(null);

        var row = Library.Runs.Single();
        row.LogStatus.ShowsProgress.ShouldBeTrue();
        row.ShowsNoLog.ShouldBeFalse();
        row.OpenCommand.CanExecute(null).ShouldBeFalse();
        gate.SetResult();
        await attaching;
        row.HasLog.ShouldBeTrue();
        row.OpenCommand.CanExecute(null).ShouldBeTrue();
        row.LogStatus.IsShown.ShouldBeFalse();
        _shell.CurrentScreen.ShouldBeSameAs(Library);
    }

    [Fact]
    public async Task A_refusal_that_arrives_after_the_screen_is_left_is_on_the_Library_row()
    {
        _harness.LogSource.MakePrivate(PrivateCode);
        var replay = await ReplayWithoutLogAsync();
        var gate = new TaskCompletionSource();
        _harness.LogSource.Gate = gate.Task;
        replay.AttachLink = $"https://www.warcraftlogs.com/reports/{PrivateCode}";
        var attaching = replay.AttachCommand.ExecuteAsync(null);
        replay.BackCommand.Execute(null);

        gate.SetResult();
        await attaching;

        var row = Library.Runs.Single();
        row.LogStatus.Text.ShouldBe("This Log is private. Make it unlisted or public on Warcraft Logs.");
        row.OpenCommand.CanExecute(null).ShouldBeTrue();
    }

    [Fact]
    public async Task A_refusal_seen_under_the_field_is_not_repeated_on_the_row()
    {
        var replay = await ReplayWithoutLogAsync();
        await AttachAsync(replay, "nonsense");

        replay.BackCommand.Execute(null);

        Library.Runs.Single().LogStatus.IsShown.ShouldBeFalse();
        Library.Runs.Single().ShowsNoLog.ShouldBeTrue();
    }

    [Fact]
    public async Task Without_a_Warcraft_Logs_client_the_field_is_off_and_says_why()
    {
        await StartAsync();
        await OpenRunAsync(RunA);
        _credentials.Saved = null;
        await _session.LoadSavedAsync(Cancel);

        var replay = await OpenReplayOfTopRowAsync();

        replay.CanAttach.ShouldBeFalse();
        replay.AttachCommand.CanExecute(null).ShouldBeFalse();
        replay.AttachPlaceholder.ShouldBe("Connect Warcraft Logs first");
    }

    // Its Footage

    [Fact]
    public async Task Without_a_Log_the_Footage_is_on_screen_still_at_Key_start_with_nothing_to_drive_it()
    {
        KnowVideos(HealerVideo);
        _harness.Know(RunAWith(HealerTwitch));

        var replay = await ReplayWithoutLogAsync();
        await replay.FootageTask;

        replay.ShowsFootageArea.ShouldBeTrue();
        replay.Footage.ShowsVideo.ShouldBeTrue();
        Player.Position.ShouldBe(HealerKeyStart);
        Player.IsPlaying.ShouldBeFalse();
        replay.TogglePlayCommand.CanExecute(null).ShouldBeFalse();
        replay.SeekForwardCommand.CanExecute(null).ShouldBeFalse();

        // A full stop is part of every link: the frame keys must leave it to the field.
        replay.StepFrameForwardCommand.CanExecute(null).ShouldBeFalse();
        replay.StepFrameBackCommand.CanExecute(null).ShouldBeFalse();
    }

    [Fact]
    public async Task The_video_stays_open_when_the_timeline_is_built_under_it()
    {
        KnowVideos(HealerVideo);
        _harness.Know(RunAWith(HealerTwitch));
        var replay = await ReplayWithoutLogAsync();
        await replay.FootageTask;

        await AttachAsync(replay, _runALogLink);

        _harness.Resolver.Resolved.Count.ShouldBe(1);
        replay.ShowsTimeline.ShouldBeTrue();
        replay.StepFrameForwardCommand.CanExecute(null).ShouldBeTrue();
        replay.SyncStatus.ShouldNotBeNull().State.ShouldBe(SyncState.Estimated);
        replay.TogglePlayCommand.Execute(null);
        Watch(TimeSpan.FromSeconds(2));
        replay.Position.ShouldBe(KeyStartPlus(2));

        // And the playhead keeps to the Run the Log tells of.
        replay.SeekTo(replay.Model.ShouldNotBeNull().End + TimeSpan.FromMinutes(1));
        replay.Position.ShouldBe(replay.Model.End);
    }

    [Fact]
    public async Task A_Log_that_is_in_before_the_video_keeps_the_same_video_coming()
    {
        KnowVideos(HealerVideo);
        _harness.Know(RunAWith(HealerTwitch));
        var gate = new TaskCompletionSource();
        _harness.Resolver.Gate = gate.Task;
        var replay = await ReplayWithoutLogAsync();

        await AttachAsync(replay, _runALogLink);
        replay.ShowsTimeline.ShouldBeTrue();
        replay.Footage.IsResolving.ShouldBeTrue();
        gate.SetResult();
        await replay.FootageTask;

        _harness.Resolver.Resolved.Count.ShouldBe(1);
        Player.Position.ShouldBe(HealerKeyStart);
        replay.Footage.ShowsVideo.ShouldBeTrue();
    }

    [Fact]
    public async Task Other_Footage_can_be_chosen_while_the_Log_is_awaited()
    {
        KnowVideos(HealerVideo, TankVideo);
        _harness.Know(RunAWith(HealerTwitch, TankTwitch));
        var replay = await ReplayWithoutLogAsync();
        await replay.FootageTask;

        replay.SelectFootageCommand.Execute(replay.Footage.Items[1]);
        await replay.FootageTask;

        replay.Footage.Selected.ShouldNotBeNull().Pov.ShouldBe("Tank1");
        _harness.Resolver.Resolved.Count.ShouldBe(2);
        replay.IsAwaitingLog.ShouldBeTrue();
    }

    [Fact]
    public async Task Footage_that_stops_working_while_the_Log_is_awaited_is_marked_and_nothing_else_happens()
    {
        KnowVideos(HealerVideo);
        _harness.Know(RunAWith(HealerTwitch));
        var replay = await ReplayWithoutLogAsync();
        await replay.FootageTask;

        _harness.Resolver.Set(new FootageLocator.Twitch(HealerVideo), new FootageResolution.Unavailable("the video was removed"));

        Player.FailFootage("The stream dropped.");

        replay.Footage.Selected.ShouldNotBeNull().IsUnavailable.ShouldBeTrue();
        replay.Footage.ShowsVideo.ShouldBeFalse();
        replay.IsAwaitingLog.ShouldBeTrue();

        await AttachAsync(replay, _runALogLink);
        replay.ShowsTimeline.ShouldBeTrue();
        replay.TogglePlayCommand.CanExecute(null).ShouldBeTrue();
    }

    [Fact]
    public async Task Footage_that_cannot_be_opened_is_marked_while_the_Log_is_awaited()
    {
        // The player knows no such video, so opening it fails.
        _harness.Know(RunAWith(HealerTwitch));

        var replay = await ReplayWithoutLogAsync();
        await replay.FootageTask;

        replay.Footage.Selected.ShouldNotBeNull().IsUnavailable.ShouldBeTrue();
        replay.IsAwaitingLog.ShouldBeTrue();
    }

    [Fact]
    public async Task A_new_Near_death_threshold_leaves_the_waiting_screen_and_its_video_alone()
    {
        KnowVideos(HealerVideo);
        _harness.Know(RunAWith(HealerTwitch));
        var replay = await ReplayWithoutLogAsync();
        await replay.FootageTask;

        await _harness.ViewSettings.SetNearDeathAtAsync(NearDeathThreshold.Choices[^1], Cancel);
        await replay.LoadTask;

        _harness.Resolver.Resolved.Count.ShouldBe(1);
        replay.IsAwaitingLog.ShouldBeTrue();
    }

    [Fact]
    public async Task A_Log_that_is_attached_but_cannot_be_shown_says_so_in_place_of_the_block()
    {
        KnowVideos(HealerVideo);
        _harness.Know(RunAWith(HealerTwitch));
        var replay = await ReplayWithoutLogAsync();
        await replay.FootageTask;
        _harness.Store.ReadLogFailure = new IOException("disk gone");

        await AttachAsync(replay, _runALogLink);

        replay.IsAwaitingLog.ShouldBeFalse();
        replay.ShowsTimeline.ShouldBeFalse();
        replay.ErrorMessage.ShouldNotBeNull().ShouldContain("can't read this Run's Log");
    }
}
