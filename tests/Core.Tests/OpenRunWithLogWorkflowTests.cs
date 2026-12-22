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

public class OpenRunWithLogWorkflowTests
{
    private const string Code = "aBcDeFgH12345678";

    private static readonly RaiderIoRunJson Run = new()
    {
        Season = "season-tww-3",
        Id = 100,
        Dungeon = "Den of Nalorakk",
        Level = 24,
        ClearTime = TimeSpan.FromMilliseconds(1707217),
        Timer = new TimeSpan(0, 33, 0),
    };

    private static readonly string LogLink = $"https://www.warcraftlogs.com/reports/{Code}";

    private readonly InMemoryRunOriginSource _origin = new();
    private readonly InMemoryLibraryStore _store = new();
    private readonly InMemoryWarcraftLogsLogSource _logSource = new();
    private readonly FakeLoggerProvider _loggers = new();
    private readonly OpenRunWithLogWorkflow _workflow;
    private readonly RunLibrary _library;

    public OpenRunWithLogWorkflowTests()
    {
        _origin.Add(Run.Origin, Run.ToBytes());
        _logSource.Add(new WarcraftLogsReportJson { Code = Code, Fights = [new WarcraftLogsReportJson.Fight(3, KeystoneTime: 1707217)] });
        _library = new RunLibrary(_store, NullLogger<RunLibrary>.Instance);
        var loggerFactory = new LoggerFactory([_loggers]);
        var logs = new LogRegistry([new PastedLinkLogFinder()], [_logSource], new WarcraftLogsBudget(TimeProvider.System, NullLogger<WarcraftLogsBudget>.Instance), TimeProvider.System, loggerFactory);
        var open = new OpenRunWorkflow(new RunOriginRegistry([_origin]), new RunFactsReaderRegistry([new RaiderIoRunFactsReader()]), _library, new FakeTimeProvider(), NullLogger<OpenRunWorkflow>.Instance);
        var attach = new AttachLogWorkflow(_library, logs, new LoadReplayWorkflow(_store, new RunFactsReaderRegistry([new RaiderIoRunFactsReader()]), new LogParserRegistry([new WarcraftLogsLogParser()]), [new LogPromotionRule()], TimeProvider.System, NullLogger<LoadReplayWorkflow>.Instance), loggerFactory.CreateLogger<AttachLogWorkflow>());
        _workflow = new OpenRunWithLogWorkflow(open, attach);
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_download_logs_under_its_own_category_not_the_workflows()
    {
        await _workflow.OpenAsync(Run.Link, LogLink, _ => false, null, Cancel);

        var records = _loggers.Collector.GetSnapshot();
        records.ShouldContain(record => record.Category!.EndsWith("WarcraftLogsDownload", StringComparison.Ordinal) && record.Message.Contains("is this Run", StringComparison.Ordinal));
        records.ShouldNotContain(record => record.Category!.EndsWith("AttachLogWorkflow", StringComparison.Ordinal) && record.Message.Contains("is this Run", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_Run_is_reported_in_before_its_Log_downloads()
    {
        var reports = new List<OpenRunWithLogProgress>();

        var outcome = await _workflow.OpenAsync(Run.Link, LogLink, _ => false, new Collecting(reports), Cancel);

        outcome.ShouldBeOfType<OpenRunWithLogOutcome.Opened>().Log.ShouldBeOfType<AttachLogOutcome.Attached>();
        reports.First().ShouldBeOfType<OpenRunWithLogProgress.RunOpened>();
        reports.Skip(1).ShouldAllBe(report => report is OpenRunWithLogProgress.LogDownloading);
        reports.Count.ShouldBeGreaterThan(2);
    }

    [Fact]
    public async Task A_link_that_is_not_a_Log_link_opens_nothing()
    {
        var outcome = await _workflow.OpenAsync(Run.Link, "nope", _ => false, null, Cancel);

        outcome.ShouldBeOfType<OpenRunWithLogOutcome.BadLogLink>();
        _library.Runs.ShouldBeEmpty();
        _origin.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task Without_a_Log_link_the_Run_opens_alone_and_the_Log_source_is_not_asked()
    {
        var outcome = await _workflow.OpenAsync(Run.Link, null, _ => false, null, Cancel);

        outcome.ShouldBeOfType<OpenRunWithLogOutcome.Opened>().Log.ShouldBeNull();
        _logSource.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_Run_that_is_refused_says_why()
    {
        var outcome = await _workflow.OpenAsync("not a link", LogLink, _ => false, null, Cancel);

        outcome.ShouldBeOfType<OpenRunWithLogOutcome.RunRefused>().Outcome.ShouldBeOfType<OpenRunOutcome.BadLink>();
    }

    [Fact]
    public async Task A_Run_that_already_has_a_Log_keeps_it_and_the_link_is_not_fetched_again()
    {
        await _workflow.OpenAsync(Run.Link, LogLink, _ => false, null, Cancel);
        var requests = _logSource.Requests.Count;

        var outcome = await _workflow.OpenAsync(Run.Link, LogLink, _ => false, null, Cancel);

        outcome.ShouldBeOfType<OpenRunWithLogOutcome.Opened>().Log.ShouldBeNull();
        _logSource.Requests.Count.ShouldBe(requests);
    }

    [Fact]
    public async Task A_Run_whose_Log_is_already_on_its_way_is_not_sent_for_a_second_one()
    {
        var outcome = await _workflow.OpenAsync(Run.Link, LogLink, _ => true, null, Cancel);

        outcome.ShouldBeOfType<OpenRunWithLogOutcome.Opened>().Log.ShouldBeNull();
        _logSource.Requests.ShouldBeEmpty();
    }

    private sealed class Collecting(List<OpenRunWithLogProgress> reports) : IProgress<OpenRunWithLogProgress>
    {
        public void Report(OpenRunWithLogProgress value) => reports.Add(value);
    }
}
