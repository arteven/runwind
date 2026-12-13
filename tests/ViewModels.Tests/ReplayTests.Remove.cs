using Microsoft.Extensions.Logging;
using Runwind.Core.Footage;
using Runwind.Testing;
using Runwind.ViewModels.Replay;
using Shouldly;

namespace Runwind.ViewModels.Tests;

// Remove from Library, from the Library row's ⋯ menu and from the Replay's, and the question it asks first.
public partial class ReplayTests
{
    private RemoveRunViewModel Confirmation => _shell.RemoveConfirmation.ShouldNotBeNull();

    private Task ConfirmAsync() => Confirmation.RemoveCommand.ExecuteAsync(null);

    [Fact]
    public async Task Remove_on_a_row_asks_first_and_deletes_nothing_yet()
    {
        var row = await RowOfRunAAsync();

        row.RemoveCommand.Execute(null);

        Confirmation.Question.ShouldBe("Remove Den of Nalorakk +24 from the Library? The Run’s folder is deleted. This can’t be undone.");
        Confirmation.ErrorMessage.ShouldBeNull();
        _harness.Store.Runs.ShouldHaveSingleItem();
        Library.Runs.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Cancelling_the_question_changes_nothing()
    {
        var row = await RowOfRunAAsync();
        var filesBefore = KeptFiles();
        row.RemoveCommand.Execute(null);

        Confirmation.CancelCommand.Execute(null);

        _shell.RemoveConfirmation.ShouldBeNull();
        _shell.CurrentScreen.ShouldBeSameAs(Library);
        Library.Runs.ShouldHaveSingleItem().ShouldBeSameAs(row);
        KeptFiles().ShouldBeSameAs(filesBefore);
    }

    [Fact]
    public async Task Confirming_deletes_the_Run_and_its_row_and_the_Run_is_gone_after_a_restart()
    {
        var row = await RowOfRunAAsync();
        await OpenRunAsync(RunB);
        row.RemoveCommand.Execute(null);

        await ConfirmAsync();

        _shell.RemoveConfirmation.ShouldBeNull();
        Library.Runs.ShouldHaveSingleItem().DungeonLevel.ShouldBe("Blinding Vale +18");
        Library.RunCount.ShouldBe(1);
        _harness.Store.Runs.ShouldHaveSingleItem().Summary.Dungeon.ShouldBe(RunB.Dungeon);
        _harness.Store.LogFiles.ShouldBeEmpty();

        var restarted = _harness.Restart();
        await restarted.LoadAsync(Cancel);

        restarted.Runs.ShouldHaveSingleItem().DungeonLevel.ShouldBe("Blinding Vale +18");
    }

    [Fact]
    public async Task A_Run_without_a_Log_can_be_removed_and_the_same_link_opens_it_anew()
    {
        await StartAsync();
        await OpenRunAsync(RunA);
        var row = Library.Runs.Single();
        var first = row.Id;

        row.RemoveCommand.Execute(null);
        await ConfirmAsync();

        Library.Runs.ShouldBeEmpty();
        Library.HasLibraryRuns.ShouldBeFalse();
        Library.SelectedRun.ShouldBeNull();

        await OpenRunAsync(RunA);

        Library.Runs.ShouldHaveSingleItem().Id.ShouldNotBe(first);
    }

    [Fact]
    public async Task Removing_from_the_Replay_returns_to_the_Library_without_the_Run()
    {
        var replay = await ReplayOfRunAAsync();

        replay.RemoveCommand.Execute(null);

        _shell.CurrentScreen.ShouldBeSameAs(replay);

        await ConfirmAsync();

        _shell.CurrentScreen.ShouldBeSameAs(Library);
        _shell.RemoveConfirmation.ShouldBeNull();
        Library.Runs.ShouldBeEmpty();
        _harness.Store.Runs.ShouldBeEmpty();
    }

    [Fact]
    public async Task Cancelling_in_the_Replay_stays_there()
    {
        var replay = await ReplayOfRunAAsync();
        var model = replay.Model;
        replay.RemoveCommand.Execute(null);

        Confirmation.CancelCommand.Execute(null);

        _shell.CurrentScreen.ShouldBeSameAs(replay);
        replay.Model.ShouldBeSameAs(model);
        _harness.Store.Runs.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Removing_a_Run_whose_video_is_in_its_own_window_closes_the_window()
    {
        var replay = await ReplayWithAsync(HealerTwitch);
        replay.DetachCommand.Execute(null);
        _shell.DetachedReplay.ShouldBeSameAs(replay);

        replay.RemoveCommand.Execute(null);
        await ConfirmAsync();

        _shell.DetachedReplay.ShouldBeNull();
        _shell.CurrentScreen.ShouldBeSameAs(Library);
    }

    [Fact]
    public async Task Remove_waits_for_a_re_download_on_the_row_and_in_the_Replay()
    {
        var replay = await ReplayOfRunAAsync();
        var row = Library.Runs.Single();
        var changes = 0;
        row.RemoveCommand.CanExecuteChanged += (_, _) => changes++;
        replay.RemoveCommand.CanExecuteChanged += (_, _) => changes++;
        var gate = HoldNextDownload();

        var redownloading = replay.RedownloadLogCommand.ExecuteAsync(null);

        row.RemoveCommand.CanExecute(null).ShouldBeFalse();
        replay.RemoveCommand.CanExecute(null).ShouldBeFalse();
        changes.ShouldBeGreaterThanOrEqualTo(2);

        gate.SetResult();
        await redownloading;

        row.RemoveCommand.CanExecute(null).ShouldBeTrue();
        replay.RemoveCommand.CanExecute(null).ShouldBeTrue();
    }

    // The other ways a Log is on its way are Log actions too: here, the first download of a Run being opened.
    [Fact]
    public async Task Remove_waits_for_the_Log_of_a_Run_being_opened()
    {
        await StartAsync();
        var gate = HoldNextDownload();
        var opening = OpenRunAsync(RunA, _runALogLink);
        var row = Library.Runs.Single();

        row.RemoveCommand.CanExecute(null).ShouldBeFalse();

        gate.SetResult();
        await opening;

        row.RemoveCommand.CanExecute(null).ShouldBeTrue();
    }

    [Theory]
    [MemberData(nameof(UndeletableFolder))]
    public async Task A_folder_that_cannot_be_deleted_keeps_the_Run_and_says_so_in_the_question(Exception failure)
    {
        var replay = await ReplayOfRunAAsync();
        _harness.Store.RemoveFailure = failure;
        replay.RemoveCommand.Execute(null);

        await ConfirmAsync();

        Confirmation.ErrorMessage.ShouldBe("Couldn't delete the Run’s folder. Details are in the log.");
        _shell.CurrentScreen.ShouldBeSameAs(replay);
        Library.Runs.ShouldHaveSingleItem();
        _harness.LibraryLogger.Collector.GetSnapshot().ShouldContain(record => record.Level == LogLevel.Error && record.Exception == failure);

        // And again, once whatever was in the way has gone.
        _harness.Store.RemoveFailure = null;
        await ConfirmAsync();

        _shell.CurrentScreen.ShouldBeSameAs(Library);
        Library.Runs.ShouldBeEmpty();
    }

    public static TheoryData<Exception> UndeletableFolder() => new() { new IOException("in use"), new UnauthorizedAccessException("denied") };

    [Fact]
    public async Task A_check_that_answers_after_its_Run_was_removed_keeps_nothing_and_is_no_error()
    {
        var run = RunAWith(HealerTwitch);
        _harness.Know(run);
        var gate = new TaskCompletionSource();
        _harness.Resolver.CheckGate = gate.Task;
        _harness.Resolver.SetCheck(new FootageLocator.Twitch(HealerTwitch.VideoId), new FootageAvailability.Gone("removed"));
        await StartAsync();
        await OpenRunAsync(run);
        var check = Library.Runs.Single().FootageLines.Single();
        Library.Runs.Single().RemoveCommand.Execute(null);
        await ConfirmAsync();

        gate.SetResult();
        await check.Check;

        _harness.Store.Runs.ShouldBeEmpty();
        Library.Runs.ShouldBeEmpty();
        _harness.LibraryLogger.Collector.GetSnapshot().ShouldNotContain(record => record.Level >= LogLevel.Error);
    }
}
