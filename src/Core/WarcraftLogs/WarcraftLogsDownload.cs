using System.Text.Json;
using Microsoft.Extensions.Logging;
using Runwind.Core.Logs;

namespace Runwind.Core.WarcraftLogs;

/// <summary>
/// Downloads a Log from Warcraft Logs, per Run and not per player: the report's fights (to find the
/// one that is this Run), that fight's header with its <c>dungeonPulls</c>, the ability table, and the
/// party-wide event streams every lane needs. Pages follow <c>nextPageTimestamp</c>. About 11
/// requests. Answers nothing until all of it is in, so a failure keeps nothing.
/// </summary>
/// <remarks>
/// When Warcraft Logs says the hourly points are used up, the download waits for the reset and asks
/// again for the one request that was refused: what is already in is kept and never fetched twice.
/// </remarks>
internal sealed class WarcraftLogsDownload(WarcraftLogsBudget budget, TimeProvider timeProvider, ILogger<WarcraftLogsDownload> logger)
{
    // Refused this many times in a row for one request, the download stops waiting and says so.
    private const int MaxWaitsPerRequest = 3;

    // How long to wait when neither the answer nor an earlier reading says when the points come back.
    private static readonly TimeSpan UnknownReset = TimeSpan.FromMinutes(1);

    // A reset that is "now" must not become a loop of instant retries.
    private static readonly TimeSpan MinimumWait = TimeSpan.FromSeconds(1);

    // A page that doesn't move on would loop forever; no real fight has this many.
    private const int MaxPagesPerStream = 200;

    private static readonly LogStream[] Streams = Enum.GetValues<LogStream>();

    /// <summary>Report fights, fight header, abilities and one request per stream, as the progress counts them.</summary>
    private static readonly int Steps = 3 + Streams.Length;

    // The kept file of the report's fights, which says what each one is.
    private const string ReportFileName = "report";

    /// <summary>How the kept fight differs from <paramref name="run"/>; null when the kept files can't say.</summary>
    public static IReadOnlyList<LogDifference>? Differences(LogLocator.WarcraftLogs locator, IReadOnlyList<LogFile> files, LogRunKey run) =>
        files.FirstOrDefault(file => file.Name == ReportFileName) is { } report
        && WarcraftLogsReportParser.ReadFights(report.Body) is ReportRead.Fights fights
        && fights.Items.FirstOrDefault(fight => fight.Id == locator.Fight) is { } kept
            ? LogMatch.Differences(run, kept)
            : null;

    public async Task<LogDownloadResult> RunAsync(
        LogLocator.WarcraftLogs locator,
        LogRunKey run,
        IWarcraftLogsLogSource source,
        IProgress<LogProgress>? progress,
        CancellationToken cancellationToken)
    {
        var code = locator.ReportCode;
        var files = new List<LogFile>();
        var done = 0;

        void Step()
        {
            done++;
            progress?.Report(new LogProgress(done, Steps));
        }

        progress?.Report(new LogProgress(0, Steps));

        var fights = await FetchAsync(new WarcraftLogsRequest.ReportFights(code), cancellationToken);
        if (fights.Failure is not null)
        {
            return fights.Failure;
        }

        var read = WarcraftLogsReportParser.ReadFights(fights.Body);
        switch (read)
        {
            case ReportRead.Private:
                return new LogDownloadResult.Private();
            case ReportRead.NotFound:
                return new LogDownloadResult.NotFound();
            case ReportRead.Unreadable unreadable:
                return new LogDownloadResult.Unreadable(unreadable.Reason);
        }

        var all = ((ReportRead.Fights)read).Items;
        var match = LogMatch.Find(run, all, locator.Fight);
        if (match is not LogMatchResult.Matched { Fight: var fight })
        {
            var differences = ((LogMatchResult.Mismatched)match).Differences;
            logger.LogInformation("No fight of report {ReportCode} is this Run: {Differences}", code, string.Join(", ", differences));
            return new LogDownloadResult.Mismatched(differences);
        }

        logger.LogInformation("Fight {Fight} of report {ReportCode} is this Run (linked fight {LinkedFight})", fight.Id, code, locator.Fight);
        files.Add(new LogFile(ReportFileName, fights.Body));
        Step();

        var header = await FetchAsync(new WarcraftLogsRequest.FightHeader(code, fight.Id), cancellationToken);
        if (header.Failure is not null)
        {
            return header.Failure;
        }

        files.Add(new LogFile(WarcraftLogsLogParser.FightFileName, header.Body));
        Step();

        var abilities = await FetchAsync(new WarcraftLogsRequest.Abilities(code), cancellationToken);
        if (abilities.Failure is not null)
        {
            return abilities.Failure;
        }

        files.Add(new LogFile(WarcraftLogsLogParser.AbilitiesFileName, abilities.Body));
        Step();

        foreach (var stream in Streams)
        {
            var from = fight.Start;
            for (var page = 1; ; page++)
            {
                var events = await FetchAsync(new WarcraftLogsRequest.Events(code, fight.Id, stream, from, fight.End), cancellationToken);
                if (events.Failure is not null)
                {
                    return events.Failure;
                }

                files.Add(new LogFile($"events-{StreamName(stream)}-{page}", events.Body));

                long? next;
                try
                {
                    next = WarcraftLogsReportParser.ReadNextPage(events.Body);
                }
                catch (JsonException ex)
                {
                    return new LogDownloadResult.Unreadable($"The {StreamName(stream)} events are not valid JSON: {ex.Message}");
                }

                if (next is not { } nextFrom || nextFrom >= fight.End)
                {
                    break;
                }

                if (nextFrom <= from || page >= MaxPagesPerStream)
                {
                    return new LogDownloadResult.Unreadable($"The {StreamName(stream)} events don't page forward");
                }

                from = nextFrom;
            }

            Step();
        }

        var points = budget.Points;
        logger.LogInformation(
            "Downloaded fight {Fight} of report {ReportCode}: {FileCount} responses, {PointsSpent} of {PointsLimit} points spent this hour",
            fight.Id, code, files.Count, points?.Spent, points?.Limit);
        return new LogDownloadResult.Downloaded(new LogLocator.WarcraftLogs(code, fight.Id), files);

        async Task<Answer> FetchAsync(WarcraftLogsRequest request, CancellationToken token)
        {
            for (var waits = 0; ; waits++)
            {
                var response = await source.FetchAsync(request, token);
                switch (response)
                {
                    case LogResponse.Fetched fetched:
                        if (fetched.Budget is { } reading)
                        {
                            budget.Record(reading);
                        }

                        if (WarcraftLogsReportParser.ReadFailure(fetched.Body) is { } failure)
                        {
                            return new Answer(fetched.Body, failure switch
                            {
                                ReportRead.Private => new LogDownloadResult.Private(),
                                ReportRead.NotFound => new LogDownloadResult.NotFound(),
                                ReportRead.Unreadable unreadable => new LogDownloadResult.Unreadable(unreadable.Reason),
                                _ => throw new InvalidOperationException($"Unhandled failure {failure.GetType().Name}"),
                            });
                        }

                        return new Answer(fetched.Body, null);
                    case LogResponse.RateLimited limited:
                        if (waits >= MaxWaitsPerRequest)
                        {
                            logger.LogWarning("Warcraft Logs is still limiting requests after {Waits} waits, giving up", waits);
                            return new Answer([], new LogDownloadResult.RateLimited(limited.ResetsIn));
                        }

                        await WaitForPointsAsync(limited, done, progress, token);
                        continue;
                    case LogResponse.CredentialsRejected:
                        return new Answer([], new LogDownloadResult.CredentialsRejected());
                    case LogResponse.Unavailable unavailable:
                        return new Answer([], new LogDownloadResult.Unavailable(unavailable.Reason));
                    default:
                        throw new InvalidOperationException($"Unhandled log response {response.GetType().Name}");
                }
            }
        }
    }

    // The points are used up: say so, sit out the wait, then carry on where the download was.
    private async Task WaitForPointsAsync(LogResponse.RateLimited limited, int done, IProgress<LogProgress>? progress, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var wait = limited.ResetsIn ?? (budget.Points?.ResetsAt - now) ?? UnknownReset;
        if (wait < MinimumWait)
        {
            wait = MinimumWait;
        }

        var resumesAt = now + wait;
        logger.LogWarning("Warcraft Logs points used up, waiting {Wait} and resuming at {ResumesAt}", wait, resumesAt);
        progress?.Report(new LogProgress(done, Steps, resumesAt));
        using (budget.Wait(resumesAt))
        {
            await Task.Delay(wait, timeProvider, cancellationToken);
        }

        logger.LogInformation("Warcraft Logs points are back, resuming the download at request {Done} of {Total}", done + 1, Steps);
        progress?.Report(new LogProgress(done, Steps));
    }

    private static string StreamName(LogStream stream) => stream switch
    {
        LogStream.PlayerCasts => "player-casts",
        LogStream.Buffs => "buffs",
        LogStream.Debuffs => "debuffs",
        LogStream.DamageTaken => "damage-taken",
        LogStream.Deaths => "deaths",
        LogStream.Interrupts => "interrupts",
        LogStream.Dispels => "dispels",
        LogStream.EnemyCasts => "enemy-casts",
        _ => throw new InvalidOperationException($"Unhandled stream {stream}"),
    };

    private sealed record Answer(byte[] Body, LogDownloadResult? Failure);
}
