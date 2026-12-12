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
internal sealed class WarcraftLogsDownload(ILogger<WarcraftLogsDownload> logger)
{
    // A page that doesn't move on would loop forever; no real fight has this many.
    private const int MaxPagesPerStream = 200;

    private static readonly LogStream[] Streams = Enum.GetValues<LogStream>();

    /// <summary>Report fights, fight header, abilities and one request per stream, as the progress counts them.</summary>
    private static readonly int Steps = 3 + Streams.Length;

    public async Task<LogDownloadResult> RunAsync(
        LogLocator.WarcraftLogs locator,
        LogRunKey run,
        ILogSource source,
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

        var fights = await FetchAsync(new LogRequest.ReportFights(code), cancellationToken);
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
        files.Add(new LogFile("report", fights.Body));
        Step();

        var header = await FetchAsync(new LogRequest.FightHeader(code, fight.Id), cancellationToken);
        if (header.Failure is not null)
        {
            return header.Failure;
        }

        files.Add(new LogFile("fight", header.Body));
        Step();

        var abilities = await FetchAsync(new LogRequest.Abilities(code), cancellationToken);
        if (abilities.Failure is not null)
        {
            return abilities.Failure;
        }

        files.Add(new LogFile("abilities", abilities.Body));
        Step();

        foreach (var stream in Streams)
        {
            var from = fight.Start;
            for (var page = 1; ; page++)
            {
                var events = await FetchAsync(new LogRequest.Events(code, fight.Id, stream, from, fight.End), cancellationToken);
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

        return new LogDownloadResult.Downloaded(new LogLocator.WarcraftLogs(code, fight.Id), files);

        async Task<Answer> FetchAsync(LogRequest request, CancellationToken token)
        {
            var response = await source.FetchAsync(request, token);
            switch (response)
            {
                case LogResponse.Fetched fetched:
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
                    return new Answer([], new LogDownloadResult.RateLimited(limited.ResetsIn));
                case LogResponse.CredentialsRejected:
                    return new Answer([], new LogDownloadResult.CredentialsRejected());
                case LogResponse.Unavailable unavailable:
                    return new Answer([], new LogDownloadResult.Unavailable(unavailable.Reason));
                default:
                    throw new InvalidOperationException($"Unhandled log response {response.GetType().Name}");
            }
        }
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
