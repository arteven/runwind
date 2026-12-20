using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;
using Runwind.Core.Library;
using Runwind.Core.Logs;
using Runwind.Core.Replay;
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
    private const string Better = "BetterRep12345678";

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
    private readonly InMemoryWarcraftLogsLogSource _logSource = new();
    private readonly FakeLoggerProvider _loggers = new();
    private readonly RunLibrary _library;
    private readonly AttachLogWorkflow _attach;
    private readonly OpenRunWithLogWorkflow _open;
    private readonly RedownloadLogWorkflow _redownload;
    private readonly BreakableParser _parser = new();

    public AttachLogWorkflowTests()
    {
        var origin = new InMemoryRunOriginSource();
        origin.Add(Run.Origin, Run.ToBytes());
        _logSource.Add(new WarcraftLogsReportJson { Code = Good, Fights = [new WarcraftLogsReportJson.Fight(3, KeystoneTime: 1707217)] });
        _logSource.Add(new WarcraftLogsReportJson { Code = Better, Fights = [new WarcraftLogsReportJson.Fight(5, KeystoneTime: 1707217)] });
        _logSource.Add(new WarcraftLogsReportJson { Code = Other, Fights = [new WarcraftLogsReportJson.Fight(4, KeystoneLevel: 23, KeystoneTime: 1707217)] });
        _library = new RunLibrary(_store, NullLogger<RunLibrary>.Instance);
        var loggerFactory = new LoggerFactory([_loggers]);
        var logs = new LogRegistry([new PastedLinkLogFinder()], [_logSource], new WarcraftLogsBudget(TimeProvider.System, NullLogger<WarcraftLogsBudget>.Instance), TimeProvider.System, loggerFactory);
        _attach = new AttachLogWorkflow(_library, logs, new LoadReplayWorkflow(_store, new RunFactsReaderRegistry([new RaiderIoRunFactsReader()]), new LogParserRegistry([_parser]), [new LogPromotionRule()], TimeProvider.System, NullLogger<LoadReplayWorkflow>.Instance), loggerFactory.CreateLogger<AttachLogWorkflow>());
        _redownload = new RedownloadLogWorkflow(_attach, loggerFactory.CreateLogger<RedownloadLogWorkflow>());
        var open = new OpenRunWorkflow(new RunOriginRegistry([origin]), new RunFactsReaderRegistry([new RaiderIoRunFactsReader()]), _library, new FakeTimeProvider(), NullLogger<OpenRunWorkflow>.Instance);
        _open = new OpenRunWithLogWorkflow(open, _attach);
    }

    // Every test starts with a Run that already has the good Log.
    public async ValueTask InitializeAsync() => await _open.OpenAsync(Run.Link, Link(Good), _ => false, null, Cancel);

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

    [Fact]
    public async Task Another_upload_of_the_same_key_replaces_the_Log_and_leaves_the_rest_of_the_Run()
    {
        var before = _library.Runs.Single();
        var replaced = new List<RunId>();
        _library.LogReplaced += (_, id) => replaced.Add(id);

        var outcome = await _attach.AttachAsync(before, Link(Better), null, Cancel);

        var run = outcome.ShouldBeOfType<AttachLogOutcome.Attached>().Run;
        run.Log.ShouldBe(new LogLocator.WarcraftLogs(Better, 5));
        run.Footage.ShouldBe(before.Footage);
        _library.Runs.Single().ShouldBe(run);
        _store.Runs.Single().ShouldBe(run);
        replaced.ShouldBe([run.Id]);
    }

    [Fact]
    public async Task The_same_link_pasted_again_replaces_the_Log_with_a_new_copy()
    {
        var before = _library.Runs.Single();
        var filesBefore = _store.LogFiles[before.Id];
        var requestsBefore = _logSource.Requests.Count;

        var outcome = await _attach.AttachAsync(before, Link(Good), null, Cancel);

        outcome.ShouldBeOfType<AttachLogOutcome.Attached>().Run.Log.ShouldBe(before.Log);
        _logSource.Requests.Count.ShouldBeGreaterThan(requestsBefore);
        _store.LogFiles[before.Id].ShouldNotBeSameAs(filesBefore);
    }

    [Fact]
    public async Task Re_downloading_asks_for_the_Log_the_Run_names_again_and_keeps_the_new_copy()
    {
        var before = _library.Runs.Single();
        var filesBefore = _store.LogFiles[before.Id];
        var requestsBefore = _logSource.Requests.Count;
        var replaced = new List<RunId>();
        _library.LogReplaced += (_, id) => replaced.Add(id);

        var outcome = await _redownload.RedownloadAsync(before, null, Cancel);

        outcome.ShouldBeOfType<AttachLogOutcome.Attached>().Run.Log.ShouldBe(before.Log);
        _logSource.Requests.Count.ShouldBeGreaterThan(requestsBefore);
        _store.LogFiles[before.Id].ShouldNotBeSameAs(filesBefore);
        replaced.ShouldBe([before.Id]);
        _loggers.Collector.GetSnapshot().ShouldContain(record => record.Level == LogLevel.Information && record.Message.Contains("again", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_new_copy_that_does_not_build_is_not_kept_and_the_old_one_stays_in_use()
    {
        var before = _library.Runs.Single();
        var filesBefore = _store.LogFiles[before.Id];
        _parser.Broken = true;

        var outcome = await _redownload.RedownloadAsync(before, null, Cancel);

        outcome.ShouldBeOfType<AttachLogOutcome.NotBuilt>();
        _library.Runs.Single().ShouldBeSameAs(before);
        _store.LogFiles[before.Id].ShouldBeSameAs(filesBefore);
        _loggers.Collector.GetSnapshot().ShouldContain(record => record.Level == LogLevel.Error && record.Message.Contains("did not build", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_new_copy_that_cannot_be_saved_leaves_the_old_one_in_use()
    {
        var before = _library.Runs.Single();
        var filesBefore = _store.LogFiles[before.Id];
        _store.AttachLogFailure = new IOException("disk full");
        var replaced = new List<RunId>();
        _library.LogReplaced += (_, id) => replaced.Add(id);

        var outcome = await _redownload.RedownloadAsync(before, null, Cancel);

        outcome.ShouldBeOfType<AttachLogOutcome.NotSaved>();
        _store.LogFiles[before.Id].ShouldBeSameAs(filesBefore);
        replaced.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("private")]
    [InlineData("unknown")]
    [InlineData("unreadable")]
    [InlineData("broken")]
    public async Task Re_downloading_a_Log_that_is_now_private_gone_or_unreadable_leaves_the_old_copy(string kind)
    {
        var before = _library.Runs.Single();
        var filesBefore = _store.LogFiles[before.Id];
        switch (kind)
        {
            case "private":
                _logSource.MakePrivate(Good);
                break;
            case "unknown":
                _logSource.Add(new WarcraftLogsReportJson { Code = "Elsewhere12345678", Fights = [] });
                _logSource.Forced = new LogResponse.Fetched(WarcraftLogsReportJson.Bytes(WarcraftLogsReportJson.NotFoundAnswer()));
                break;
            case "unreadable":
                _logSource.Forced = new LogResponse.Fetched("not json"u8.ToArray());
                break;
            default:
                _logSource.Failure = new HttpRequestException("offline");
                break;
        }

        var outcome = await _redownload.RedownloadAsync(before, null, Cancel);

        outcome.ShouldNotBeOfType<AttachLogOutcome.Attached>();
        _library.Runs.Single().ShouldBeSameAs(before);
        _store.LogFiles[before.Id].ShouldBeSameAs(filesBefore);
    }

    [Fact]
    public async Task A_Run_without_a_Log_has_nothing_to_download_again()
    {
        var run = _library.Runs.Single() with { Log = null };

        var outcome = await _redownload.RedownloadAsync(run, null, Cancel);

        outcome.ShouldBeOfType<AttachLogOutcome.NotAttached>();
    }

    // Reads Logs as the real parser does, until it is told its next read is of a file it can't make sense of.
    private sealed class BreakableParser : ILogParser
    {
        private readonly WarcraftLogsLogParser _real = new();

        public bool Broken { get; set; }

        public bool Handles(LogLocator locator) => _real.Handles(locator);

        public LogParseResult Parse(IReadOnlyList<LogFile> files) => Broken ? new LogParseResult.Unreadable("scripted") : _real.Parse(files);
    }
}
