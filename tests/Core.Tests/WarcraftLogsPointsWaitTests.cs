using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;
using Runwind.Core.Logs;
using Runwind.Core.WarcraftLogs;
using Runwind.Testing;
using Shouldly;

namespace Runwind.Core.Tests;

// What the download does, and logs, when the Warcraft Logs points run out part-way: the one refused
// request is asked again after the reset, and every answer before it is kept.
public class WarcraftLogsPointsWaitTests
{
    private const string Code = "aBcDeFgH12345678";

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.Zero));
    private readonly InMemoryWarcraftLogsLogSource _source = new();
    private readonly FakeLoggerProvider _loggers = new();
    private readonly WarcraftLogsBudget _budget;
    private readonly LogRegistry _logs;

    public WarcraftLogsPointsWaitTests()
    {
        _source.Add(new WarcraftLogsReportJson { Code = Code, Fights = [new WarcraftLogsReportJson.Fight(3, KeystoneTime: 1707217)] });
        var loggerFactory = new LoggerFactory([_loggers]);
        _budget = new WarcraftLogsBudget(_time, loggerFactory.CreateLogger<WarcraftLogsBudget>());
        _logs = new LogRegistry([], [_source], _budget, _time, loggerFactory);
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private Task<LogDownloadResult> DownloadAsync(IProgress<LogProgress>? progress = null) => _logs.DownloadAsync(
        new LogLocator.WarcraftLogs(Code, null),
        new LogRunKey("Den of Nalorakk", 24, TimeSpan.FromMilliseconds(1707217)),
        progress,
        Cancel);

    [Fact]
    public async Task The_wait_is_reported_with_its_resume_time_and_cleared_when_the_download_carries_on()
    {
        _source.UsePointsUpAfter(5, TimeSpan.FromMinutes(20));
        var reported = new List<LogProgress>();

        var download = DownloadAsync(new Collect(reported));

        reported.Last().ShouldBe(new LogProgress(5, 11, _time.GetUtcNow().AddMinutes(20)));
        _budget.ResumesAt.ShouldBe(_time.GetUtcNow().AddMinutes(20));

        _time.Advance(TimeSpan.FromMinutes(20));
        (await download).ShouldBeOfType<LogDownloadResult.Downloaded>();

        reported.ShouldContain(new LogProgress(5, 11));
        reported.Last().ShouldBe(new LogProgress(11, 11));
        reported.Count(progress => progress.ResumesAt is not null).ShouldBe(1);
        _budget.ResumesAt.ShouldBeNull();
    }

    [Fact]
    public async Task The_points_spent_and_the_wait_are_logged()
    {
        _source.UsePointsUpAfter(5, TimeSpan.FromMinutes(20));

        var download = DownloadAsync();
        _time.Advance(TimeSpan.FromMinutes(20));
        await download;

        var records = _loggers.Collector.GetSnapshot();
        records.ShouldContain(record => record.Level == LogLevel.Warning && record.Message.Contains("points used up", StringComparison.Ordinal) && record.Message.Contains("00:20:00", StringComparison.Ordinal));
        records.ShouldContain(record => record.Level == LogLevel.Information && record.Message.Contains("points are back", StringComparison.Ordinal));
        records.ShouldContain(record => record.Level == LogLevel.Debug && record.Message.Contains("5 of 3600 spent this hour", StringComparison.Ordinal));
        records.ShouldContain(record => record.Level == LogLevel.Information && record.Message.Contains("11 of 3600 points spent this hour", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Cancelling_during_the_wait_ends_it_and_leaves_nothing_waiting()
    {
        _source.UsePointsUpAfter(5, TimeSpan.FromMinutes(20));
        using var cancel = new CancellationTokenSource();

        var download = _logs.DownloadAsync(
            new LogLocator.WarcraftLogs(Code, null),
            new LogRunKey("Den of Nalorakk", 24, TimeSpan.FromMilliseconds(1707217)),
            null,
            cancel.Token);
        _budget.ResumesAt.ShouldNotBeNull();

        await cancel.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => download);
        _budget.ResumesAt.ShouldBeNull();
    }

    private sealed class Collect(List<LogProgress> into) : IProgress<LogProgress>
    {
        public void Report(LogProgress value) => into.Add(value);
    }
}
