using Runwind.Core.Library;
using Runwind.Core.Logs;
using Runwind.Core.Time;
using Runwind.Core.WarcraftLogs;
using Runwind.Testing;
using Runwind.ViewModels.Replay;
using Runwind.ViewModels.Status;
using Shouldly;

namespace Runwind.ViewModels.Tests;

// The Run's ⋯ menu: Re-download Log and Replace Log…, from the Library row and from the Replay.
public partial class ReplayTests
{
    private const string BetterCode = "DesignReport0002";

    private string BetterLink => $"https://www.warcraftlogs.com/reports/{BetterCode}#fight={SampleLogs.RunAFight}";

    // A second upload of Run A's key, with another report code.
    private void KnowAnotherUploadOfRunA() =>
        _harness.LogSource.Add(SampleLogs.RunA(RunA.Dungeon, RunA.Level, (long)RunA.ClearTime.TotalMilliseconds) with { Code = BetterCode });

    // Run A with its Log, on the Library, no Replay open.
    private async Task<RunRowViewModel> RowOfRunAAsync()
    {
        await StartAsync();
        await OpenRunAsync(RunA, _runALogLink);
        return Library.Runs.Single();
    }

    // Stops the next Log download after two requests, so that a test can look at the app while it runs.
    private TaskCompletionSource HoldNextDownload()
    {
        var gate = new TaskCompletionSource();
        _harness.LogSource.RequestsBeforeGate = _harness.LogSource.Requests.Count + 2;
        _harness.LogSource.Gate = gate.Task;
        return gate;
    }

    private IReadOnlyList<LogFile> KeptFiles() => _harness.Store.LogFiles[_harness.Store.Runs.Single().Id];

    // The menu on the row

    [Fact]
    public async Task The_menu_items_are_hidden_on_a_Run_without_a_Log_and_shown_on_one_with()
    {
        await StartAsync();
        await OpenRunAsync(RunA);
        var row = Library.Runs.Single();
        row.ShowsLogItems.ShouldBeFalse();
        row.CanChangeLog.ShouldBeFalse();

        await OpenRunAsync(RunB, _harness.KnowLogOf(RunB));
        var withLog = Library.Runs.Single(candidate => candidate.Run.Summary.Dungeon == RunB.Dungeon);

        withLog.ShowsLogItems.ShouldBeTrue();
        withLog.CanChangeLog.ShouldBeTrue();
        withLog.RedownloadLogCommand.CanExecute(null).ShouldBeTrue();
        withLog.ReplaceLogCommand.CanExecute(null).ShouldBeTrue();
    }

    [Fact]
    public async Task Re_download_shows_a_ring_in_the_Log_column_and_disables_both_items_until_it_is_done()
    {
        var row = await RowOfRunAAsync();
        var filesBefore = KeptFiles();
        var gate = HoldNextDownload();

        var redownloading = row.RedownloadLogCommand.ExecuteAsync(null);

        row.LogStatus.State.ShouldBe(StatusState.Busy);
        row.ShowsLogIcon.ShouldBeTrue();
        row.LogStatus.Tooltip.ShouldBe("Re-downloading Log");
        row.ShowsLogLine.ShouldBeFalse();
        row.ShowsNoLog.ShouldBeFalse();
        row.CanChangeLog.ShouldBeFalse();
        row.RedownloadLogCommand.CanExecute(null).ShouldBeFalse();
        row.ReplaceLogCommand.CanExecute(null).ShouldBeFalse();
        row.OpenCommand.CanExecute(null).ShouldBeTrue();
        KeptFiles().ShouldBeSameAs(filesBefore);

        gate.SetResult();
        await redownloading;

        row.LogStatus.IsShown.ShouldBeFalse();
        row.ShowsLogIcon.ShouldBeFalse();
        row.CanChangeLog.ShouldBeTrue();
        KeptFiles().ShouldNotBeSameAs(filesBefore);
        row.HasLog.ShouldBeTrue();
    }

    [Fact]
    public async Task Re_download_chosen_with_the_replace_field_up_takes_the_field_away_first()
    {
        var row = await RowOfRunAAsync();
        row.ReplaceLogCommand.Execute(null);
        row.ReplaceLink = "not a link";
        await row.ReplaceCommand.ExecuteAsync(null);
        var gate = HoldNextDownload();

        var redownloading = row.RedownloadLogCommand.ExecuteAsync(null);

        row.IsReplacing.ShouldBeFalse();
        row.ShowsRefusal.ShouldBeFalse();
        row.ShowsLogLine.ShouldBeFalse();
        row.ShowsLogIcon.ShouldBeTrue();
        gate.SetResult();
        await redownloading;
    }

    [Fact]
    public async Task Re_download_from_the_Replay_takes_its_replace_field_away_first()
    {
        var row = await RowOfRunAAsync();
        row.OpenCommand.Execute(null);
        var replay = _shell.CurrentScreen.ShouldBeOfType<ReplayViewModel>();
        await replay.LoadTask;
        replay.ReplaceLogCommand.Execute(null);
        var gate = HoldNextDownload();

        var redownloading = replay.RedownloadLogCommand.ExecuteAsync(null);

        replay.IsReplacingLog.ShouldBeFalse();
        replay.ShowsReplaceLine.ShouldBeFalse();
        replay.ShowsLogIcon.ShouldBeTrue();
        gate.SetResult();
        await redownloading;
    }

    [Fact]
    public async Task Re_download_asks_for_the_Log_the_Run_names_without_asking_for_a_link()
    {
        var row = await RowOfRunAAsync();
        var asked = _harness.LogSource.Requests.Count;

        await row.RedownloadLogCommand.ExecuteAsync(null);

        _harness.LogSource.Requests.Skip(asked).OfType<WarcraftLogsRequest.ReportFights>().Single().ReportCode.ShouldBe(SampleLogs.RunACode);
    }

    [Theory]
    [InlineData("private", "Can't re-download: the Log may be private or deleted. Keeping your copy.")]
    [InlineData("unknown", "Can't re-download: the Log may be private or deleted. Keeping your copy.")]
    [InlineData("offline", "Can't re-download: Warcraft Logs can't be reached. Keeping your copy.")]
    [InlineData("mismatch", "Can't re-download: This Log doesn't match the Run: key level")]
    [InlineData("unsaved", "Can't re-download: the new copy couldn't be saved. Keeping your copy.")]
    public async Task A_re_download_that_fails_keeps_the_old_Log_and_shows_the_reason_as_a_red_icon(string kind, string reason)
    {
        var row = await RowOfRunAAsync();
        var filesBefore = KeptFiles();
        switch (kind)
        {
            case "private":
                _harness.LogSource.MakePrivate(SampleLogs.RunACode);
                break;
            case "unknown":
                _harness.LogSource.Forced = new LogResponse.Fetched(WarcraftLogsReportJson.Bytes(WarcraftLogsReportJson.NotFoundAnswer()));
                break;
            case "offline":
                _harness.LogSource.Forced = new LogResponse.Unavailable("Warcraft Logs can't be reached");
                break;
            case "mismatch":
                _harness.LogSource.Add(SampleLogs.RunA(RunA.Dungeon, RunA.Level + 1, (long)RunA.ClearTime.TotalMilliseconds));
                break;
            default:
                _harness.Store.AttachLogFailure = new IOException("disk full");
                break;
        }

        await row.RedownloadLogCommand.ExecuteAsync(null);

        row.LogStatus.State.ShouldBe(StatusState.Error);
        row.LogStatus.Tooltip.ShouldNotBeNull().ShouldStartWith(reason);
        row.ShowsLogIcon.ShouldBeTrue();
        row.ShowsNoLog.ShouldBeFalse();
        row.HasLog.ShouldBeTrue();
        KeptFiles().ShouldBeSameAs(filesBefore);
        row.CanChangeLog.ShouldBeTrue();
    }

    [Fact]
    public async Task A_new_copy_that_downloads_and_matches_but_does_not_build_is_not_blamed_on_the_Log_being_private()
    {
        var row = await RowOfRunAAsync();
        var filesBefore = KeptFiles();

        // Nothing builds for a Run whose Raider.IO snapshot can't be read.
        _harness.Store.Seed(_harness.Store.Runs.Single(), "not json"u8.ToArray());

        await row.RedownloadLogCommand.ExecuteAsync(null);

        row.LogStatus.Tooltip.ShouldBe("Can't re-download: the new copy doesn't build a timeline. Keeping your copy.");

        row.ReplaceLogCommand.Execute(null);
        row.ReplaceLink = _runALogLink;
        await row.ReplaceCommand.ExecuteAsync(null);

        row.LogStatus.Text.ShouldBe("Couldn't build a timeline from this Log. Keeping your copy. Details are in the log.");
        KeptFiles().ShouldBeSameAs(filesBefore);
    }

    [Fact]
    public async Task The_red_icon_lasts_until_the_next_attempt_or_a_restart_and_is_never_written_to_the_Run()
    {
        var row = await RowOfRunAAsync();
        _harness.LogSource.MakePrivate(SampleLogs.RunACode);
        await row.RedownloadLogCommand.ExecuteAsync(null);
        row.LogStatus.ShowsFailure.ShouldBeTrue();
        var kept = _harness.Store.Runs.Single();

        // Opening the Replay and coming back is not an attempt.
        row.OpenCommand.Execute(null);
        _shell.CurrentScreen.ShouldBeOfType<ReplayViewModel>().BackCommand.Execute(null);
        row.LogStatus.ShowsFailure.ShouldBeTrue();
        _harness.Store.Runs.Single().ShouldBe(kept);

        // A restart forgets it.
        var restarted = _harness.Restart();
        await restarted.LoadAsync(Cancel);
        restarted.Runs.Single().LogStatus.IsShown.ShouldBeFalse();
        restarted.Runs.Single().ShowsLogIcon.ShouldBeFalse();

        // The next attempt clears it.
        _harness.LogSource.MakePublic(SampleLogs.RunACode);
        await row.RedownloadLogCommand.ExecuteAsync(null);
        row.LogStatus.IsShown.ShouldBeFalse();
    }

    private const string RedownloadOfPrivate = "Can't re-download: the Log may be private or deleted. Keeping your copy.";

    [Fact]
    public async Task Opening_editing_and_cancelling_the_replace_field_on_a_row_leaves_the_red_icon_of_a_failed_re_download()
    {
        var row = await RowOfRunAAsync();
        _harness.LogSource.MakePrivate(SampleLogs.RunACode);
        await row.RedownloadLogCommand.ExecuteAsync(null);

        row.ReplaceLogCommand.Execute(null);

        // The field starts clean: the failure is not about anything pasted into it, so the icon still says it.
        row.ShowsRefusal.ShouldBeFalse();
        row.ShowsLogLine.ShouldBeFalse();
        row.ShowsLogIcon.ShouldBeTrue();
        row.ReplaceLink = "https://www.warcraftlogs.com/";
        row.CancelReplaceCommand.Execute(null);

        row.ShowsLogIcon.ShouldBeTrue();
        row.LogStatus.Tooltip.ShouldBe(RedownloadOfPrivate);
    }

    [Fact]
    public async Task Opening_editing_and_cancelling_the_replace_field_in_the_Replay_leaves_the_red_icon_of_a_failed_re_download()
    {
        var replay = await ReplayOfRunAAsync();
        _harness.LogSource.MakePrivate(SampleLogs.RunACode);
        await replay.RedownloadLogCommand.ExecuteAsync(null);

        replay.ReplaceLogCommand.Execute(null);

        replay.ShowsRefusal.ShouldBeFalse();
        replay.ShowsReplaceLine.ShouldBeFalse();
        replay.ShowsLogIcon.ShouldBeTrue();
        replay.AttachLink = "https://www.warcraftlogs.com/";
        replay.CancelReplaceLogCommand.Execute(null);

        replay.ShowsLogIcon.ShouldBeTrue();
        replay.LogStatus.Tooltip.ShouldBe(RedownloadOfPrivate);
    }

    [Fact]
    public async Task Leaving_the_Replay_with_the_replace_field_open_leaves_the_red_icon_of_a_failed_re_download()
    {
        var replay = await ReplayOfRunAAsync();
        _harness.LogSource.MakePrivate(SampleLogs.RunACode);
        await replay.RedownloadLogCommand.ExecuteAsync(null);
        replay.ReplaceLogCommand.Execute(null);

        replay.BackCommand.Execute(null);

        var row = Library.Runs.Single();
        row.ShowsLogIcon.ShouldBeTrue();
        row.LogStatus.Tooltip.ShouldBe(RedownloadOfPrivate);
    }

    [Fact]
    public async Task Leaving_the_Replay_takes_the_refusal_under_the_replace_field_with_it()
    {
        var replay = await ReplayOfRunAAsync();
        replay.ReplaceLogCommand.Execute(null);
        replay.AttachLink = "not a link";
        await replay.AttachCommand.ExecuteAsync(null);
        replay.ShowsRefusal.ShouldBeTrue();

        replay.BackCommand.Execute(null);

        var row = Library.Runs.Single();
        row.LogStatus.IsShown.ShouldBeFalse();
        row.ShowsLogIcon.ShouldBeFalse();
    }

    [Fact]
    public async Task A_refusal_under_the_replace_field_gives_way_to_the_next_action()
    {
        var row = await RowOfRunAAsync();
        row.ReplaceLogCommand.Execute(null);
        row.ReplaceLink = "not a link";
        await row.ReplaceCommand.ExecuteAsync(null);
        row.ShowsRefusal.ShouldBeTrue();
        _harness.LogSource.MakePrivate(SampleLogs.RunACode);

        await row.RedownloadLogCommand.ExecuteAsync(null);

        row.ShowsRefusal.ShouldBeFalse();
        row.ShowsLogIcon.ShouldBeTrue();
        row.CancelReplaceCommand.Execute(null);
        row.LogStatus.Tooltip.ShouldBe(RedownloadOfPrivate);
    }

    [Fact]
    public async Task A_re_download_that_runs_out_of_points_shows_the_amber_clock_and_resumes_by_itself()
    {
        var row = await RowOfRunAAsync();
        var filesBefore = KeptFiles();
        _harness.LogSource.UsePointsUpAfter(_harness.LogSource.Requests.Count + 4, TimeSpan.FromMinutes(20));

        var redownloading = row.RedownloadLogCommand.ExecuteAsync(null);

        row.LogStatus.State.ShouldBe(StatusState.Warning);
        row.LogStatus.Tooltip.ShouldBe("Warcraft Logs points used up · resumes 12:20");
        row.ShowsLogIcon.ShouldBeTrue();
        KeptFiles().ShouldBeSameAs(filesBefore);

        _harness.Time.Advance(TimeSpan.FromMinutes(20));
        await redownloading;

        row.LogStatus.IsShown.ShouldBeFalse();
        KeptFiles().ShouldNotBeSameAs(filesBefore);
    }

    [Fact]
    public async Task A_re_download_goes_on_after_a_Replay_opened_during_it_and_the_Replay_builds_from_the_new_copy()
    {
        var row = await RowOfRunAAsync();
        var gate = HoldNextDownload();
        var redownloading = row.RedownloadLogCommand.ExecuteAsync(null);
        row.OpenCommand.Execute(null);
        var replay = _shell.CurrentScreen.ShouldBeOfType<ReplayViewModel>();
        await replay.LoadTask;
        var before = replay.Model.ShouldNotBeNull();
        replay.ShowsLogIcon.ShouldBeTrue();
        replay.CanChangeLog.ShouldBeFalse();

        gate.SetResult();
        await redownloading;
        await replay.LoadTask;

        replay.Model.ShouldNotBeNull().ShouldNotBeSameAs(before);
        replay.ShowsLogIcon.ShouldBeFalse();
        replay.CanChangeLog.ShouldBeTrue();
    }

    [Fact]
    public async Task Replace_Log_puts_up_a_field_next_to_the_row_and_a_new_upload_of_the_key_replaces_the_Log()
    {
        KnowAnotherUploadOfRunA();
        var row = await RowOfRunAAsync();
        row.ReplaceLogCommand.Execute(null);
        row.IsReplacing.ShouldBeTrue();
        row.ShowsStatusLines.ShouldBeTrue();
        row.ReplaceCommand.CanExecute(null).ShouldBeFalse();

        row.ReplaceLink = BetterLink;
        await row.ReplaceCommand.ExecuteAsync(null);

        row.IsReplacing.ShouldBeFalse();
        row.LogStatus.IsShown.ShouldBeFalse();
        row.Run.Log.ShouldBe(new LogLocator.WarcraftLogs(BetterCode, SampleLogs.RunAFight));
        _harness.Store.Runs.Single().Log.ShouldBe(new LogLocator.WarcraftLogs(BetterCode, SampleLogs.RunAFight));
    }

    [Fact]
    public async Task The_same_link_pasted_again_replaces_the_Log_with_a_new_copy()
    {
        var row = await RowOfRunAAsync();
        var filesBefore = KeptFiles();
        row.ReplaceLogCommand.Execute(null);

        row.ReplaceLink = _runALogLink;
        await row.ReplaceCommand.ExecuteAsync(null);

        row.IsReplacing.ShouldBeFalse();
        KeptFiles().ShouldNotBeSameAs(filesBefore);
    }

    [Fact]
    public async Task A_refused_replacement_leaves_the_field_up_with_the_reason_and_the_old_Log_in_use()
    {
        _harness.LogSource.Add(SampleLogs.RunA(RunA.Dungeon, RunA.Level + 1, (long)RunA.ClearTime.TotalMilliseconds) with { Code = BetterCode });
        var row = await RowOfRunAAsync();
        var filesBefore = KeptFiles();
        row.ReplaceLogCommand.Execute(null);

        row.ReplaceLink = BetterLink;
        await row.ReplaceCommand.ExecuteAsync(null);

        row.IsReplacing.ShouldBeTrue();
        row.ShowsLogLine.ShouldBeTrue();
        row.ShowsRefusal.ShouldBeTrue();
        row.LogStatus.Text.ShouldNotBeNull().ShouldStartWith("This Log doesn't match the Run");
        row.ShowsLogIcon.ShouldBeFalse();
        row.Run.Log.ShouldBe(new LogLocator.WarcraftLogs(SampleLogs.RunACode, SampleLogs.RunAFight));
        KeptFiles().ShouldBeSameAs(filesBefore);

        // Editing the link takes the refusal away, and cancelling takes the field.
        row.ReplaceLink = "x";
        row.LogStatus.IsShown.ShouldBeFalse();
        row.CancelReplaceCommand.Execute(null);
        row.IsReplacing.ShouldBeFalse();
        row.ShowsStatusLines.ShouldBeFalse();
    }

    [Fact]
    public async Task A_replacement_in_progress_shows_the_ring_and_disables_the_menu_items()
    {
        KnowAnotherUploadOfRunA();
        var row = await RowOfRunAAsync();
        row.ReplaceLogCommand.Execute(null);
        var gate = HoldNextDownload();
        row.ReplaceLink = BetterLink;

        var replacing = row.ReplaceCommand.ExecuteAsync(null);

        row.LogStatus.Tooltip.ShouldBe("Replacing Log");
        row.ShowsLogIcon.ShouldBeTrue();
        row.RedownloadLogCommand.CanExecute(null).ShouldBeFalse();
        row.ReplaceLogCommand.CanExecute(null).ShouldBeFalse();
        row.ReplaceCommand.CanExecute(null).ShouldBeFalse();

        gate.SetResult();
        await replacing;
        row.RedownloadLogCommand.CanExecute(null).ShouldBeTrue();
    }

    [Fact]
    public async Task Cancel_while_a_replacement_downloads_stops_it_and_keeps_the_Log()
    {
        KnowAnotherUploadOfRunA();
        var row = await RowOfRunAAsync();
        var filesBefore = KeptFiles();
        row.ReplaceLogCommand.Execute(null);
        var gate = HoldNextDownload();
        row.ReplaceLink = BetterLink;
        var replacing = row.ReplaceCommand.ExecuteAsync(null);

        row.CancelReplaceCommand.Execute(null);
        await replacing;
        gate.SetResult();

        row.IsReplacing.ShouldBeFalse();
        row.LogStatus.IsShown.ShouldBeFalse();
        row.CanChangeLog.ShouldBeTrue();
        row.Run.Log.ShouldBe(new LogLocator.WarcraftLogs(SampleLogs.RunACode, SampleLogs.RunAFight));
        KeptFiles().ShouldBeSameAs(filesBefore);
    }

    [Fact]
    public async Task Cancel_while_a_replacement_waits_for_points_ends_the_wait()
    {
        KnowAnotherUploadOfRunA();
        var row = await RowOfRunAAsync();
        var filesBefore = KeptFiles();
        _harness.LogSource.UsePointsUpAfter(_harness.LogSource.Requests.Count + 4, TimeSpan.FromMinutes(20));
        row.ReplaceLogCommand.Execute(null);
        row.ReplaceLink = BetterLink;
        var replacing = row.ReplaceCommand.ExecuteAsync(null);
        row.LogStatus.State.ShouldBe(StatusState.Warning);

        row.CancelReplaceCommand.Execute(null);
        await replacing;

        row.LogStatus.IsShown.ShouldBeFalse();
        KeptFiles().ShouldBeSameAs(filesBefore);
    }

    [Fact]
    public async Task Cancel_in_the_Replay_stops_the_replacement_and_keeps_the_Log_it_was_built_from()
    {
        KnowAnotherUploadOfRunA();
        var replay = await ReplayOfRunAAsync();
        var model = replay.Model.ShouldNotBeNull();
        var filesBefore = KeptFiles();
        replay.ReplaceLogCommand.Execute(null);
        var gate = HoldNextDownload();
        replay.AttachLink = BetterLink;
        var replacing = replay.AttachCommand.ExecuteAsync(null);

        replay.CancelReplaceLogCommand.Execute(null);
        await replacing;
        gate.SetResult();

        replay.IsReplacingLog.ShouldBeFalse();
        replay.LogStatus.IsShown.ShouldBeFalse();
        replay.CanChangeLog.ShouldBeTrue();
        replay.Model.ShouldBeSameAs(model);
        KeptFiles().ShouldBeSameAs(filesBefore);
    }

    // The menu in the Replay

    [Fact]
    public async Task The_Replay_of_a_Run_without_a_Log_has_no_menu_items_and_gets_them_once_the_Log_is_in()
    {
        var replay = await ReplayWithoutLogAsync();
        replay.ShowsLogItems.ShouldBeFalse();
        replay.RedownloadLogCommand.CanExecute(null).ShouldBeFalse();

        await AttachAsync(replay, _runALogLink);

        replay.ShowsLogItems.ShouldBeTrue();
        replay.RedownloadLogCommand.CanExecute(null).ShouldBeTrue();
        replay.ReplaceLogCommand.CanExecute(null).ShouldBeTrue();
    }

    // Playhead, zoom and Sync, moved away from where a Replay starts.
    private async Task<ReplayViewModel> ReplayMovedAboutAsync()
    {
        var replay = await ReplayWithAsync(HealerTwitch);
        replay.ZoomInCommand.Execute(null);
        replay.Click(KeyStartPlus(300), row: null, lane: 0, TimeSpan.Zero);
        replay.KeyStartIsHereCommand.Execute(null);
        await replay.SyncSaveTask;
        return replay;
    }

    [Fact]
    public async Task Re_download_rebuilds_the_open_Replay_and_keeps_the_playhead_the_zoom_and_the_Sync()
    {
        var replay = await ReplayMovedAboutAsync();
        var model = replay.Model.ShouldNotBeNull();
        var (position, start, span) = (replay.Position, replay.ViewStart, replay.ViewSpan);
        var sync = KeptSync();
        var footage = replay.Footage.Selected;

        await replay.RedownloadLogCommand.ExecuteAsync(null);
        await replay.LoadTask;

        replay.Model.ShouldNotBeNull().ShouldNotBeSameAs(model);
        replay.Position.ShouldBe(position);
        replay.ViewStart.ShouldBe(start);
        replay.ViewSpan.ShouldBe(span);
        replay.Footage.Selected.ShouldBe(footage);
        KeptSync().ShouldBe(sync);
        replay.ErrorMessage.ShouldBeNull();
        replay.LogStatus.IsShown.ShouldBeFalse();
    }

    [Fact]
    public async Task Replacing_the_Log_with_another_upload_of_the_same_key_keeps_every_Sync_and_the_Replay_where_it_was()
    {
        KnowAnotherUploadOfRunA();
        var replay = await ReplayMovedAboutAsync();
        var model = replay.Model.ShouldNotBeNull();
        var (position, start, span) = (replay.Position, replay.ViewStart, replay.ViewSpan);
        var sync = KeptSync();

        replay.ReplaceLogCommand.Execute(null);
        replay.IsReplacingLog.ShouldBeTrue();
        replay.CanAttach.ShouldBeTrue();
        replay.AttachCommand.CanExecute(null).ShouldBeFalse();
        replay.AttachLink = BetterLink;
        replay.AttachCommand.CanExecute(null).ShouldBeTrue();
        await replay.AttachCommand.ExecuteAsync(null);
        await replay.LoadTask;

        replay.IsReplacingLog.ShouldBeFalse();
        replay.AttachLink.ShouldBeEmpty();
        replay.Model.ShouldNotBeNull().ShouldNotBeSameAs(model);
        replay.Position.ShouldBe(position);
        replay.ViewStart.ShouldBe(start);
        replay.ViewSpan.ShouldBe(span);
        KeptSync().ShouldBe(sync);
        _harness.Store.Runs.Single().Log.ShouldBe(new LogLocator.WarcraftLogs(BetterCode, SampleLogs.RunAFight));
        Library.Runs.Single().Run.Log.ShouldBe(new LogLocator.WarcraftLogs(BetterCode, SampleLogs.RunAFight));
        replay.ShowsTimeline.ShouldBeTrue();
        replay.IsAwaitingLog.ShouldBeFalse();
    }

    [Fact]
    public async Task A_refused_replacement_leaves_the_Replay_built_from_the_old_Log_and_the_field_up_with_the_reason()
    {
        _harness.LogSource.Add(SampleLogs.RunA(RunA.Dungeon, RunA.Level + 1, (long)RunA.ClearTime.TotalMilliseconds) with { Code = BetterCode });
        var replay = await ReplayOfRunAAsync();
        var model = replay.Model.ShouldNotBeNull();
        var filesBefore = KeptFiles();
        replay.ReplaceLogCommand.Execute(null);

        replay.AttachLink = BetterLink;
        await replay.AttachCommand.ExecuteAsync(null);

        replay.IsReplacingLog.ShouldBeTrue();
        replay.ShowsRefusal.ShouldBeTrue();
        replay.ShowsReplaceLine.ShouldBeTrue();
        replay.ShowsLogIcon.ShouldBeFalse();
        replay.Model.ShouldBeSameAs(model);
        replay.ShowsTimeline.ShouldBeTrue();
        KeptFiles().ShouldBeSameAs(filesBefore);

        replay.CancelReplaceLogCommand.Execute(null);
        replay.IsReplacingLog.ShouldBeFalse();
        replay.LogStatus.IsShown.ShouldBeFalse();
    }

    [Fact]
    public async Task A_failed_re_download_leaves_the_Replay_as_it_is_and_shows_a_red_icon_next_to_the_menu()
    {
        var replay = await ReplayOfRunAAsync();
        var model = replay.Model.ShouldNotBeNull();
        _harness.LogSource.MakePrivate(SampleLogs.RunACode);

        await replay.RedownloadLogCommand.ExecuteAsync(null);

        replay.ShowsLogIcon.ShouldBeTrue();
        replay.LogStatus.Tooltip.ShouldBe("Can't re-download: the Log may be private or deleted. Keeping your copy.");
        replay.Model.ShouldBeSameAs(model);
        replay.ErrorMessage.ShouldBeNull();
        replay.ShowsTimeline.ShouldBeTrue();
        Library.Runs.Single().ShowsLogIcon.ShouldBeTrue();
    }

    [Fact]
    public async Task The_ring_shows_next_to_the_menu_while_re_downloading_and_the_Replay_stays_usable()
    {
        var replay = await ReplayOfRunAAsync();
        var gate = HoldNextDownload();

        var redownloading = replay.RedownloadLogCommand.ExecuteAsync(null);

        replay.ShowsLogIcon.ShouldBeTrue();
        replay.LogStatus.Tooltip.ShouldBe("Re-downloading Log");
        replay.RedownloadLogCommand.CanExecute(null).ShouldBeFalse();
        replay.ReplaceLogCommand.CanExecute(null).ShouldBeFalse();
        replay.TogglePlayCommand.CanExecute(null).ShouldBeTrue();

        gate.SetResult();
        await redownloading;
        replay.ShowsLogIcon.ShouldBeFalse();
    }
}
