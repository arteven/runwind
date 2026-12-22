using Microsoft.Extensions.Logging.Abstractions;
using Runwind.Core.Library;
using Runwind.Core.Runs;
using Runwind.Core.Time;
using Runwind.Core.WarcraftLogs;
using Runwind.Testing;
using Shouldly;

namespace Runwind.ViewModels.Tests;

// Temporary and Saved recorded Runs in the Library: the Footage cell, Save on a Temporary row and Make temporary on a Saved one,
// over the real Core.
public sealed class TemporaryRunsTests
{
    private const string TemporaryTooltip = "Temporary · deleted with its Run when space runs out";

    private readonly Harness _harness;

    public TemporaryRunsTests()
    {
        var session = new WarcraftLogsSession(new InMemoryWarcraftLogsAuthSource(TimeProvider.System), new InMemoryCredentialsStore(), TimeProvider.System, NullLogger<WarcraftLogsSession>.Instance);
        _harness = new Harness(session);
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private async Task<RunRowViewModel> KeepAsync(RecordedFixtureRun fixture, string? footageFile, VideoState video)
    {
        var workflow = new AddRecordedRunWorkflow(new RunFactsReaderRegistry([new RecordedRunFactsReader()]), _harness.RunLibrary, NullLogger<AddRecordedRunWorkflow>.Instance);
        (await workflow.AddAsync(new RecordedRun(fixture.Id, FixtureRuns.ReadSlice(fixture), footageFile, video), Cancel)).ShouldBeOfType<AddRecordedRunOutcome.Created>();
        return _harness.Library.Runs.Single(row => row.Id == fixture.Id);
    }

    private Task<RunRowViewModel> KeepRecordedAsync() => KeepAsync(FixtureRuns.Voidscar, FixtureRuns.Voidscar.FootageFile, new VideoState.Recorded());

    [Fact]
    public async Task A_new_Recording_is_Temporary_with_the_hourglass_the_tooltip_and_Save_on_its_row()
    {
        var row = await KeepRecordedAsync();

        row.FootageCells.ShouldBe([new FootageCell("Recorded", false, IsTemporary: true)]);
        row.FootagePlatforms.ShouldBe("Recorded");
        row.FootageTooltip.ShouldBe(TemporaryTooltip);
        row.ShowsSave.ShouldBeTrue();
        row.ShowsMakeTemporary.ShouldBeFalse();
    }

    [Fact]
    public async Task A_partial_video_reads_Recorded_with_a_warning_mark_and_says_where_it_stops_and_why()
    {
        var row = await KeepAsync(FixtureRuns.Voidscar, FixtureRuns.Voidscar.FootageFile, new VideoState.Partial(FootageTime.FromSeconds(760), "capture stopped"));
        await row.SaveCommand.ExecuteAsync(null);

        row.FootageCells.ShouldBe([new FootageCell("Recorded", false, IsPartial: true)]);
        row.FootagePlatforms.ShouldBe("Recorded");
        row.FootageTooltip.ShouldBe("Video stops at 12:40 · capture stopped");
    }

    [Fact]
    public async Task A_partial_video_that_is_Temporary_has_the_hourglass_too_and_both_lines_in_the_tooltip()
    {
        var row = await KeepAsync(FixtureRuns.Voidscar, FixtureRuns.Voidscar.FootageFile, new VideoState.Partial(FootageTime.FromSeconds(760), "disk full"));

        row.FootageCells.ShouldBe([new FootageCell("Recorded", false, IsTemporary: true, IsPartial: true)]);
        row.FootageTooltip.ShouldBe("Video stops at 12:40 · disk full" + Environment.NewLine + TemporaryTooltip);
    }

    [Fact]
    public async Task Save_makes_the_Recording_plain_Recorded_and_keeps_it_in_the_Library()
    {
        var row = await KeepRecordedAsync();

        await row.SaveCommand.ExecuteAsync(null);

        row.FootageCells.ShouldBe([new FootageCell("Recorded", false)]);
        row.FootageTooltip.ShouldBe("Healer1 · Recorded");
        row.ShowsSave.ShouldBeFalse();
        row.ShowsMakeTemporary.ShouldBeTrue();
        _harness.Store.Runs.Single(run => run.Id == row.Id).Saved.ShouldBeTrue();
    }

    [Fact]
    public async Task Make_temporary_turns_a_Saved_Run_back_into_a_Temporary_one()
    {
        var row = await KeepRecordedAsync();
        await row.SaveCommand.ExecuteAsync(null);

        await row.MakeTemporaryCommand.ExecuteAsync(null);

        row.FootageCells[0].IsTemporary.ShouldBeTrue();
        row.ShowsSave.ShouldBeTrue();
        row.ShowsMakeTemporary.ShouldBeFalse();
        _harness.Store.Runs.Single(run => run.Id == row.Id).Saved.ShouldBeFalse();
    }

    [Fact]
    public async Task A_Saved_Run_stays_Saved_when_the_Library_is_started_again()
    {
        var row = await KeepRecordedAsync();
        await row.SaveCommand.ExecuteAsync(null);

        await _harness.Restart().LoadAsync(Cancel);

        var again = _harness.Library.Runs.Single();
        again.ShowsMakeTemporary.ShouldBeTrue();
        again.FootageCells[0].IsTemporary.ShouldBeFalse();
    }

    [Fact]
    public async Task A_Run_with_no_video_reads_No_video_with_its_reason_and_is_neither_Temporary_nor_Saved()
    {
        var row = await KeepAsync(FixtureRuns.MurderRow, footageFile: null, new VideoState.NoVideo("screen capture didn't start"));

        row.FootageCells.ShouldBe([new FootageCell("No video", false)]);
        row.FootageTooltip.ShouldBe("screen capture didn't start");
        row.ShowsSave.ShouldBeFalse();
        row.ShowsMakeTemporary.ShouldBeFalse();
    }

    [Fact]
    public async Task A_Run_opened_from_Raider_IO_has_no_Recording_to_Save()
    {
        var listing = new RaiderIoRunJson { Videos = [new("youtube", "abcDEF12345", "Healer1")] };
        _harness.Know(listing);
        _harness.Library.Link = listing.Link;
        await _harness.Library.OpenCommand.ExecuteAsync(null);

        var row = _harness.Library.Runs.Single();

        row.FootageCells.ShouldAllBe(cell => !cell.IsTemporary);
        row.ShowsSave.ShouldBeFalse();
        row.ShowsMakeTemporary.ShouldBeFalse();
    }

    [Fact]
    public async Task Removing_a_Run_with_a_Recording_says_the_Recording_goes_too_whether_it_is_Saved_or_not()
    {
        var row = await KeepRecordedAsync();

        new RemoveRunViewModel(row.Run, _harness.RunLibrary).Question
            .ShouldBe("Remove Voidscar Arena +16 from the Library? The Run’s folder and its recording are deleted. This can’t be undone.");
        await row.SaveCommand.ExecuteAsync(null);
        new RemoveRunViewModel(row.Run, _harness.RunLibrary).Question
            .ShouldBe("Remove Voidscar Arena +16 from the Library? The Run’s folder and its recording are deleted. This can’t be undone.");
    }
}
