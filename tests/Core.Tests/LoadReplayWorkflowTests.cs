using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging.Testing;
using Runwind.Core.Library;
using Runwind.Core.Logs;
using Runwind.Core.Replay;
using Runwind.Core.Runs;
using Runwind.Core.WarcraftLogs;
using Runwind.Testing;
using Shouldly;

namespace Runwind.Core.Tests;

public class LoadReplayWorkflowTests
{
    private static readonly RaiderIoRunJson Run = new()
    {
        Season = "season-design-1",
        Id = 1001,
        Dungeon = "Den of Nalorakk",
        Level = 24,
        ClearTime = TimeSpan.FromMilliseconds(1707000),
        Timer = new TimeSpan(0, 33, 0),
    };

    private readonly InMemoryLibraryStore _store = new();
    private readonly FakeLogger<LoadReplayWorkflow> _logger = new();

    private RunRecord SeedRun(bool withLog = true)
    {
        var facts = RaiderIoRunParser.Parse(Run.Origin, Run.ToBytes()).ShouldBeOfType<RunFactsResult.Parsed>().Facts;
        var record = RunRecord.From(RunId.Parse("01J0KEYAAAAAAAAAAAAAAAAAAA"), facts);
        _store.Seed(record, Run.ToBytes());
        if (!withLog)
        {
            return record;
        }

        var report = SampleLogs.RunA(Run.Dungeon, Run.Level, 1707000);
        var withLogRecord = record with { Log = new LogLocator.WarcraftLogs(SampleLogs.RunACode, SampleLogs.RunAFight), Summary = record.Summary with { HasLog = true } };
        _store.Seed(withLogRecord, Run.ToBytes());
        _store.LogFiles[record.Id] = [new LogFile(WarcraftLogsLogParser.FightFileName, WarcraftLogsReportJson.Bytes(report.FightHeaderAnswer(SampleLogs.RunAFight)))];
        return withLogRecord;
    }

    private LoadReplayWorkflow Workflow(ILogParser? parser = null) =>
        new(_store, new RunFactsReaderRegistry([new RaiderIoRunFactsReader()]), new LogParserRegistry([parser ?? new WarcraftLogsLogParser()]), [new LogPromotionRule()], TimeProvider.System, _logger);

    [Fact]
    public async Task A_Run_with_a_Log_loads_into_a_model()
    {
        var outcome = await Workflow().LoadAsync(SeedRun(), NearDeathThreshold.Default, CooldownThreshold.Default, catalog: null, CancellationToken.None);

        var model = outcome.ShouldBeOfType<ReplayLoadOutcome.Loaded>().Model;
        model.Dungeon.ShouldBe("Den of Nalorakk");
        model.Pulls.Length.ShouldBe(12);
        _logger.Collector.GetSnapshot().ShouldContain(record => record.Level == LogLevel.Information && record.Message.Contains("12 Pulls"));
    }

    [Fact]
    public async Task A_Run_without_a_Log_has_nothing_to_replay()
    {
        var outcome = await Workflow().LoadAsync(SeedRun(withLog: false), NearDeathThreshold.Default, CooldownThreshold.Default, catalog: null, CancellationToken.None);

        outcome.ShouldBeOfType<ReplayLoadOutcome.NoLog>().FindOn.Select(link => link.Name).ShouldBe(["Tank1", "Healer1", "Dps1", "Dps2", "Dps3"]);
    }

    [Fact]
    public async Task A_snapshot_that_cannot_be_read_leaves_a_Run_without_a_Log_with_nobody_to_search_for()
    {
        var run = SeedRun(withLog: false);
        _store.Seed(run, "not json"u8.ToArray());

        var outcome = await Workflow().LoadAsync(run, NearDeathThreshold.Default, CooldownThreshold.Default, catalog: null, CancellationToken.None);

        outcome.ShouldBeOfType<ReplayLoadOutcome.NoLog>().FindOn.ShouldBeEmpty();
        _logger.Collector.GetSnapshot().ShouldContain(record => record.Level == LogLevel.Warning);
    }

    [Fact]
    public async Task A_Log_the_Library_cannot_read_is_unreadable_not_a_crash()
    {
        var run = SeedRun();
        _store.ReadLogFailure = new IOException("disk gone");

        var outcome = await Workflow().LoadAsync(run, NearDeathThreshold.Default, CooldownThreshold.Default, catalog: null, CancellationToken.None);

        outcome.ShouldBeOfType<ReplayLoadOutcome.Unreadable>();
        _logger.Collector.GetSnapshot().ShouldContain(record => record.Level == LogLevel.Error && record.Exception is IOException);
    }

    [Fact]
    public async Task A_Log_whose_responses_are_not_what_the_host_sends_is_unreadable()
    {
        var run = SeedRun();
        _store.LogFiles[run.Id] = [new LogFile(WarcraftLogsLogParser.FightFileName, "nope"u8.ToArray())];

        var outcome = await Workflow().LoadAsync(run, NearDeathThreshold.Default, CooldownThreshold.Default, catalog: null, CancellationToken.None);

        outcome.ShouldBeOfType<ReplayLoadOutcome.Unreadable>();
    }

    [Fact]
    public async Task Something_unexpected_ends_as_a_message_and_is_logged()
    {
        var outcome = await Workflow(new ThrowingParser()).LoadAsync(SeedRun(), NearDeathThreshold.Default, CooldownThreshold.Default, catalog: null, CancellationToken.None);

        outcome.ShouldBeOfType<ReplayLoadOutcome.NotLoaded>();
        _logger.Collector.GetSnapshot().ShouldContain(record => record.Level == LogLevel.Error && record.Exception is InvalidOperationException);
    }

    [Fact]
    public async Task Pulls_that_make_no_sense_are_logged_as_a_warning_with_their_count()
    {
        var run = SeedRun();
        var body = """{"data":{"reportData":{"report":{"fights":[{"id":7,"startTime":0,"endTime":9000,"dungeonPulls":[{"name":"x","encounterID":0,"startTime":5000,"endTime":4000}]}]}}}}""";
        _store.LogFiles[run.Id] = [new LogFile(WarcraftLogsLogParser.FightFileName, System.Text.Encoding.UTF8.GetBytes(body))];

        await Workflow().LoadAsync(run, NearDeathThreshold.Default, CooldownThreshold.Default, catalog: null, CancellationToken.None);

        _logger.Collector.GetSnapshot().ShouldContain(record => record.Level == LogLevel.Warning && record.Message.Contains("(1)"));
    }

    [Fact]
    public void Parsing_and_building_never_run_on_the_thread_that_asked()
    {
        var run = SeedRun();
        var parser = new ThreadRecordingParser();
        int? caller = null;
        ReplayLoadOutcome? outcome = null;

        // A thread of its own that waits for the load, so the load cannot be handed back to it by luck.
        var thread = new Thread(() =>
        {
            caller = Environment.CurrentManagedThreadId;
            outcome = Workflow(parser).LoadAsync(run, NearDeathThreshold.Default, CooldownThreshold.Default, catalog: null, CancellationToken.None).GetAwaiter().GetResult();
        });
        thread.Start();
        thread.Join();

        outcome.ShouldBeOfType<ReplayLoadOutcome.Loaded>();
        parser.ParsedOn.ShouldNotBeNull().ShouldNotBe(caller!.Value);
    }

    private sealed class ThrowingParser : ILogParser
    {
        public bool Handles(LogLocator locator) => true;

        public LogParseResult Parse(IReadOnlyList<LogFile> files) => throw new InvalidOperationException("boom");
    }

    private sealed class ThreadRecordingParser : ILogParser
    {
        private readonly WarcraftLogsLogParser _inner = new();

        public int? ParsedOn { get; private set; }

        public bool Handles(LogLocator locator) => true;

        public LogParseResult Parse(IReadOnlyList<LogFile> files)
        {
            ParsedOn = Environment.CurrentManagedThreadId;
            return _inner.Parse(files);
        }
    }
}
