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
        await library.AddAsync(run, json.ToBytes(), Cancel);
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
}
