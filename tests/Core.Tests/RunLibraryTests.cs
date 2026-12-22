using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Runwind.Core.Footage;
using Runwind.Core.Library;
using Runwind.Core.Logs;
using Runwind.Core.Runs;
using Runwind.Core.Time;
using Runwind.Testing;
using Shouldly;

namespace Runwind.Core.Tests;

// What no screen can bring about on its own: two writes of the same Run crossing.
public class RunLibraryTests
{
    private static readonly Sync Set = Sync.AtKeyStart(new FootageTime(500_000), new DateTimeOffset(2026, 12, 9, 18, 30, 0, TimeSpan.Zero));

    private readonly InMemoryLibraryStore _store = new();
    private readonly FakeLogger<RunLibrary> _logger = new();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private async Task<(RunLibrary Library, RunRecord Run)> LibraryWithARunAsync()
    {
        var json = new RaiderIoRunJson { Videos = [new("twitch", "2100000001", "Healer1", 95)] };
        var facts = RaiderIoRunParser.Parse(json.Origin, json.ToBytes()).ShouldBeOfType<RunFactsResult.Parsed>().Facts;
        var run = RunRecord.From(RunId.Parse("01J0KEYAAAAAAAAAAAAAAAAAAA"), facts);
        var library = new RunLibrary(_store, _logger);
        await library.AddAsync(run, json.ToFiles(), Cancel);
        return (library, run);
    }

    [Fact]
    public async Task A_Log_that_arrives_after_a_Sync_was_set_does_not_put_the_old_Sync_back()
    {
        var (library, asItWas) = await LibraryWithARunAsync();
        await library.SetSyncAsync(asItWas.Id, new FootageLocator.Twitch("2100000001"), Set, Cancel);

        // The download was begun with the Run as it was before.
        var attached = await library.AttachLogAsync(asItWas, new LogLocator.WarcraftLogs("aBcDeFgH12345678", 3), [], Cancel);

        attached.Footage[0].Sync.ShouldBe(Set);
        var kept = _store.Runs.ShouldHaveSingleItem();
        kept.Footage[0].Sync.ShouldBe(Set);
        kept.Summary.HasLog.ShouldBeTrue();
    }

    private async Task<(RunLibrary Library, RunRecord Run)> LibraryWithARecordedRunAsync()
    {
        var (library, raiderIo) = await LibraryWithARunAsync();
        var recorded = raiderIo with
        {
            Id = RunId.Parse("01J0KEYBBBBBBBBBBBBBBBBBBB"),
            Footage = [new RunFootage(new FootageLocator.Local("01J0KEYBBBBBBBBBBBBBBBBBBB.mp4"), null, "Healer1", null)],
            Video = new VideoState.Recorded(),
        };
        await library.AddAsync(recorded, [], Cancel);
        return (library, recorded);
    }

    [Fact]
    public async Task A_recorded_Run_is_Temporary_until_it_is_Saved_and_a_Saved_one_can_be_made_Temporary_again()
    {
        var (library, run) = await LibraryWithARecordedRunAsync();
        library.Runs.Single(kept => kept.Id == run.Id).IsTemporary.ShouldBeTrue();

        (await library.SetSavedAsync(run.Id, true, Cancel)).ShouldBeTrue();
        library.Runs.Single(kept => kept.Id == run.Id).IsTemporary.ShouldBeFalse();
        _store.Runs.Single(kept => kept.Id == run.Id).Saved.ShouldBeTrue();

        (await library.SetSavedAsync(run.Id, false, Cancel)).ShouldBeTrue();
        library.Runs.Single(kept => kept.Id == run.Id).IsTemporary.ShouldBeTrue();
        _store.Runs.Single(kept => kept.Id == run.Id).Saved.ShouldBeFalse();
    }

    [Fact]
    public async Task Saving_announces_the_change_so_the_row_follows()
    {
        var (library, run) = await LibraryWithARecordedRunAsync();
        var changes = 0;
        library.Changed += (_, _) => changes++;

        await library.SetSavedAsync(run.Id, true, Cancel);

        changes.ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task A_Run_with_no_Recording_cannot_be_Saved_or_made_Temporary()
    {
        var (library, raiderIo) = await LibraryWithARunAsync();

        (await library.SetSavedAsync(raiderIo.Id, true, Cancel)).ShouldBeFalse();

        library.Runs.ShouldHaveSingleItem().Saved.ShouldBeFalse();
        _store.Runs.ShouldHaveSingleItem().Saved.ShouldBeFalse();
    }

    [Fact]
    public async Task A_Run_with_no_video_is_never_Temporary()
    {
        var (library, recorded) = await LibraryWithARecordedRunAsync();
        var noVideo = recorded with { Id = RunId.Parse("01J0KEYCCCCCCCCCCCCCCCCCCC"), Footage = [], Video = new VideoState.NoVideo("capture didn't start") };
        await library.AddAsync(noVideo, [], Cancel);

        library.Runs.Single(kept => kept.Id == noVideo.Id).IsTemporary.ShouldBeFalse();
        (await library.SetSavedAsync(noVideo.Id, true, Cancel)).ShouldBeFalse();
    }

    [Fact]
    public async Task A_Save_that_cannot_be_written_holds_in_memory_and_is_logged()
    {
        var (library, run) = await LibraryWithARecordedRunAsync();
        _store.SaveFailure = new UnauthorizedAccessException("read-only");

        (await library.SetSavedAsync(run.Id, true, Cancel)).ShouldBeFalse();

        library.Runs.Single(kept => kept.Id == run.Id).Saved.ShouldBeTrue();
        _logger.Collector.GetSnapshot().ShouldContain(record => record.Level == LogLevel.Error && record.Exception is UnauthorizedAccessException);
    }

    [Fact]
    public async Task A_Sync_that_cannot_be_written_holds_in_memory_and_is_logged()
    {
        var (library, run) = await LibraryWithARunAsync();
        _store.SaveFailure = new UnauthorizedAccessException("read-only");

        var saved = await library.SetSyncAsync(run.Id, new FootageLocator.Twitch("2100000001"), Set, Cancel);

        saved.ShouldBeFalse();
        library.Runs.ShouldHaveSingleItem().Footage[0].Sync.ShouldBe(Set);
        _logger.Collector.GetSnapshot().ShouldContain(record => record.Level == LogLevel.Error && record.Exception is UnauthorizedAccessException);
    }

    [Fact]
    public async Task The_Library_is_loaded_once_it_has_been_scanned_even_when_the_scan_failed()
    {
        var library = new RunLibrary(_store, _logger);
        library.IsLoaded.ShouldBeFalse();

        await library.LoadAsync(Cancel);
        library.IsLoaded.ShouldBeTrue();

        var failing = new RunLibrary(new InMemoryLibraryStore { ScanFailure = new IOException("disk") }, _logger);
        await failing.LoadAsync(Cancel);
        failing.IsLoaded.ShouldBeTrue();
        failing.LoadFailed.ShouldBeTrue();
    }

    [Fact]
    public async Task A_Run_added_from_another_thread_is_put_in_the_list_and_announced_on_the_thread_the_Library_was_loaded_on()
    {
        var context = new QueueContext();
        var library = new RunLibrary(_store, _logger);
        SynchronizationContext.SetSynchronizationContext(context);
        try
        {
            await library.LoadAsync(Cancel);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(null);
        }

        var announcedOn = new List<SynchronizationContext?>();
        library.Changed += (_, _) => announcedOn.Add(SynchronizationContext.Current);
        var json = new RaiderIoRunJson();
        var facts = RaiderIoRunParser.Parse(json.Origin, json.ToBytes()).ShouldBeOfType<RunFactsResult.Parsed>().Facts;
        var run = RunRecord.From(RunId.Parse("01J0KEYAAAAAAAAAAAAAAAAAAA"), facts);

        // Added from a thread with no context, as the Recorder's is.
        var adding = Task.Run(() => library.AddAsync(run, json.ToFiles(), Cancel), Cancel);
        context.RunUntil(adding);
        await adding;

        library.Runs.ShouldHaveSingleItem();
        announcedOn.ShouldBe([context]);
    }

    [Fact]
    public async Task A_Run_added_while_the_thread_it_would_be_announced_on_is_gone_is_still_kept()
    {
        var library = new RunLibrary(_store, _logger);
        SynchronizationContext.SetSynchronizationContext(new QueueContext()); // never run: the UI loop has ended
        try
        {
            await library.LoadAsync(Cancel);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(null);
        }

        var json = new RaiderIoRunJson();
        var facts = RaiderIoRunParser.Parse(json.Origin, json.ToBytes()).ShouldBeOfType<RunFactsResult.Parsed>().Facts;
        var run = RunRecord.From(RunId.Parse("01J0KEYAAAAAAAAAAAAAAAAAAA"), facts);

        await Task.Run(() => library.AddAsync(run, json.ToFiles(), Cancel), Cancel);

        library.Runs.ShouldHaveSingleItem();
        _logger.Collector.GetSnapshot().ShouldContain(record => record.Level == LogLevel.Warning);
    }

    [Fact]
    public async Task A_Temporary_Run_is_removed_for_room_and_handed_back()
    {
        var (library, recorded) = await LibraryWithARecordedRunAsync();

        var removed = await library.RemoveTemporaryAsync(recorded.Id, Cancel);

        removed.ShouldNotBeNull().Id.ShouldBe(recorded.Id);
        library.Runs.ShouldNotContain(run => run.Id == recorded.Id);
        _store.Runs.ShouldNotContain(run => run.Id == recorded.Id);
    }

    [Fact]
    public async Task A_Run_Saved_since_it_was_chosen_for_room_stays()
    {
        var (library, recorded) = await LibraryWithARecordedRunAsync();
        await library.SetSavedAsync(recorded.Id, true, Cancel);

        (await library.RemoveTemporaryAsync(recorded.Id, Cancel)).ShouldBeNull();

        library.Runs.ShouldContain(run => run.Id == recorded.Id);
        _store.Runs.ShouldContain(run => run.Id == recorded.Id);
    }

    [Fact]
    public async Task A_Run_with_no_Recording_is_never_removed_for_room()
    {
        var (library, raiderIo) = await LibraryWithARunAsync();

        (await library.RemoveTemporaryAsync(raiderIo.Id, Cancel)).ShouldBeNull();

        library.Runs.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task The_Runs_asked_for_from_another_thread_are_read_on_the_thread_the_Library_was_loaded_on()
    {
        var context = new QueueContext();
        var library = new RunLibrary(_store, _logger);
        SynchronizationContext.SetSynchronizationContext(context);
        try
        {
            await library.LoadAsync(Cancel);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(null);
        }

        var asking = Task.Run(() => library.SnapshotAsync(), Cancel);
        context.RunUntil(asking);

        (await asking).ShouldBeEmpty();
        context.Ran.ShouldBe(1);
    }

    // A context that runs what is posted to it when the test says, on the test's thread: a stand-in for the UI thread.
    private sealed class QueueContext : SynchronizationContext
    {
        private readonly System.Collections.Concurrent.BlockingCollection<(SendOrPostCallback, object?)> _queue = [];

        public int Ran { get; private set; }

        public override void Post(SendOrPostCallback d, object? state) => _queue.Add((d, state));

        public void RunUntil(Task task)
        {
            SetSynchronizationContext(this);
            try
            {
                while (!task.IsCompleted)
                {
                    if (_queue.TryTake(out var work, 20))
                    {
                        work.Item1(work.Item2);
                        Ran++;
                    }
                }
            }
            finally
            {
                SetSynchronizationContext(null);
            }
        }
    }
}
