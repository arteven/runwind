using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;
using Runwind.Core.Library;
using Runwind.Core.Logs;
using Runwind.Core.Runs;
using Runwind.Core.WarcraftLogs;
using Runwind.Testing;
using Shouldly;

namespace Runwind.Core.Tests;

// A refused Log is never attached and the Run keeps whatever it had: checked on a Run that already has a Log.
public class AttachLogWorkflowTests : IAsyncLifetime
{
    private const string Good = "GoodGood12345678";
    private const string Other = "OtherRep12345678";

    private static readonly RaiderIoRunJson Run = new()
    {
        Season = "season-tww-3",
        Id = 100,
        Dungeon = "Den of Nalorakk",
        Level = 24,
        ClearTime = TimeSpan.FromMilliseconds(1707217),
        Timer = new TimeSpan(0, 33, 0),
    };

    private readonly InMemoryLibraryStore _store = new();
    private readonly InMemoryLogSource _logSource = new();
    private readonly FakeLoggerProvider _loggers = new();
    private readonly RunLibrary _library;
    private readonly AttachLogWorkflow _attach;
    private readonly OpenRunWithLogWorkflow _open;

    public AttachLogWorkflowTests()
    {
        var origin = new InMemoryRunOriginSource();
        origin.Add(Run.Origin, Run.ToBytes());
        _logSource.Add(new WarcraftLogsReportJson { Code = Good, Fights = [new WarcraftLogsReportJson.Fight(3, KeystoneTime: 1707217)] });
        _logSource.Add(new WarcraftLogsReportJson { Code = Other, Fights = [new WarcraftLogsReportJson.Fight(4, KeystoneLevel: 23, KeystoneTime: 1707217)] });
        _library = new RunLibrary(_store, NullLogger<RunLibrary>.Instance);
        var loggerFactory = new LoggerFactory([_loggers]);
        var logs = new LogRegistry([new PastedLinkLogFinder()], [_logSource], new WarcraftLogsBudget(TimeProvider.System, NullLogger<WarcraftLogsBudget>.Instance), TimeProvider.System, loggerFactory);
        _attach = new AttachLogWorkflow(_library, logs, loggerFactory.CreateLogger<AttachLogWorkflow>());
        var open = new OpenRunWorkflow(new RunOriginRegistry([origin]), _library, new FakeTimeProvider(), NullLogger<OpenRunWorkflow>.Instance);
        _open = new OpenRunWithLogWorkflow(open, _attach);
    }

    // Every test starts with a Run that already has the good Log.
    public async ValueTask InitializeAsync() => await _open.OpenAsync(Run.Link, Link(Good), null, Cancel);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static string Link(string code) => $"https://www.warcraftlogs.com/reports/{code}";

    [Fact]
    public async Task A_mismatched_Log_leaves_the_Run_and_the_Log_it_has()
    {
        var before = _library.Runs.Single();
        var filesBefore = _store.LogFiles[before.Id];

        var outcome = await _attach.AttachAsync(before, Link(Other), null, Cancel);

        outcome.ShouldBeOfType<AttachLogOutcome.Mismatched>().Differences.ShouldBe([new LogDifference.KeyLevel(23, 24)]);
        _library.Runs.Single().ShouldBeSameAs(before);
        _store.Runs.Single().ShouldBe(before);
        _store.LogFiles[before.Id].ShouldBeSameAs(filesBefore);
    }

    [Theory]
    [InlineData("private")]
    [InlineData("unknown")]
    public async Task A_private_or_unknown_Log_leaves_the_Run_and_the_Log_it_has(string kind)
    {
        const string Hidden = "HiddenRep12345678";
        if (kind == "private")
        {
            _logSource.MakePrivate(Hidden);
        }

        var before = _library.Runs.Single();
        var filesBefore = _store.LogFiles[before.Id];

        var outcome = await _attach.AttachAsync(before, Link(Hidden), null, Cancel);

        if (kind == "private")
        {
            outcome.ShouldBeOfType<AttachLogOutcome.Private>();
        }
        else
        {
            outcome.ShouldBeOfType<AttachLogOutcome.NotFound>();
        }

        _library.Runs.Single().ShouldBeSameAs(before);
        _store.LogFiles[before.Id].ShouldBeSameAs(filesBefore);
    }

    [Fact]
    public async Task An_answer_that_cannot_be_read_leaves_the_Run_and_the_Log_it_has_and_is_logged()
    {
        _logSource.Forced = new LogResponse.Fetched("not json"u8.ToArray());
        var before = _library.Runs.Single();
        var filesBefore = _store.LogFiles[before.Id];

        var outcome = await _attach.AttachAsync(before, Link(Other), null, Cancel);

        outcome.ShouldBeOfType<AttachLogOutcome.Unreadable>();
        _library.Runs.Single().ShouldBeSameAs(before);
        _store.LogFiles[before.Id].ShouldBeSameAs(filesBefore);
        _loggers.Collector.GetSnapshot().ShouldContain(record => record.Level == LogLevel.Error && record.Message.Contains("could not be read", StringComparison.Ordinal));
    }
}
