using System.Text.Json.Nodes;
using Runwind.Core.Logs;
using Runwind.Core.WarcraftLogs;

namespace Runwind.Testing;

/// <summary>
/// A Warcraft Logs Log source that lives in memory: it answers for the reports added with <see cref="Add"/> and
/// says a report it doesn't know doesn't exist. Set <see cref="Forced"/> to make every request
/// answer the same.
/// </summary>
public sealed class InMemoryWarcraftLogsLogSource : IWarcraftLogsLogSource
{
    private readonly Dictionary<string, WarcraftLogsReportJson> _reports = [];
    private readonly HashSet<string> _private = [];
    private readonly List<(int Answered, TimeSpan? ResetsIn)> _limits = [];
    private int _answered;

    /// <summary>While set, every request answers this (rate limited, unavailable, …).</summary>
    public LogResponse? Forced { get; set; }

    /// <summary>Thrown by every request while set, to test what happens when something unexpected breaks.</summary>
    public Exception? Failure { get; set; }

    /// <summary>While set, a request waits for this task before it answers, so a test can look at the app mid-download.</summary>
    public Task? Gate { get; set; }

    /// <summary>How many requests are answered before <see cref="Gate"/> holds the next, so a state can stop part-way.</summary>
    public int RequestsBeforeGate { get; set; }

    /// <summary>How many pages each event stream is answered in: all but the last point to the next.</summary>
    public int PagesPerStream { get; set; } = 1;

    /// <summary>Points one answered request costs, as the budget it reports counts them.</summary>
    public double PointsPerRequest { get; set; } = 1;

    /// <summary>The hourly points limit the answers report.</summary>
    public double PointsLimit { get; set; } = 3600;

    /// <summary>The requests asked, in order, including the ones refused for points.</summary>
    public List<WarcraftLogsRequest> Requests { get; } = [];

    /// <summary>
    /// Uses the hour's points up once <paramref name="answered"/> requests have been answered: the next request is
    /// refused (Warcraft Logs' "points used up"), and the one after it answers again. Call more than once for more waits.
    /// </summary>
    public void UsePointsUpAfter(int answered, TimeSpan? resetsIn) => _limits.Add((answered, resetsIn));

    public void Add(WarcraftLogsReportJson report) => _reports[report.Code] = report;

    /// <summary>Makes a report private: Warcraft Logs answers it with a permission error.</summary>
    public void MakePrivate(string reportCode) => _private.Add(reportCode);

    /// <summary>Makes a private report readable again.</summary>
    public void MakePublic(string reportCode) => _private.Remove(reportCode);

    public bool Handles(LogLocator locator) => locator is LogLocator.WarcraftLogs;

    public async Task<LogResponse> FetchAsync(WarcraftLogsRequest request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        if (Gate is not null && Requests.Count > RequestsBeforeGate)
        {
            await Gate.WaitAsync(cancellationToken);
        }

        if (Failure is not null)
        {
            throw Failure;
        }

        if (Forced is not null)
        {
            return Forced;
        }

        if (_limits.FindIndex(limit => limit.Answered == _answered) is var due and >= 0)
        {
            var resetsIn = _limits[due].ResetsIn;
            _limits.RemoveAt(due);
            return new LogResponse.RateLimited(resetsIn);
        }

        var code = request switch
        {
            WarcraftLogsRequest.ReportFights fights => fights.ReportCode,
            WarcraftLogsRequest.FightHeader header => header.ReportCode,
            WarcraftLogsRequest.Abilities abilities => abilities.ReportCode,
            WarcraftLogsRequest.Events events => events.ReportCode,
            _ => throw new InvalidOperationException($"Unhandled log request {request.GetType().Name}"),
        };

        if (_private.Contains(code))
        {
            return new LogResponse.Fetched(WarcraftLogsReportJson.Bytes(WarcraftLogsReportJson.PrivateAnswer()));
        }

        if (!_reports.TryGetValue(code, out var report))
        {
            return new LogResponse.Fetched(WarcraftLogsReportJson.Bytes(WarcraftLogsReportJson.NotFoundAnswer()));
        }

        var body = request switch
        {
            WarcraftLogsRequest.ReportFights => report.FightsAnswer(),
            WarcraftLogsRequest.FightHeader header => report.FightHeaderAnswer(header.Fight),
            WarcraftLogsRequest.Abilities => report.AbilitiesAnswer(),
            WarcraftLogsRequest.Events events => EventsPage(report, events),
            _ => throw new InvalidOperationException($"Unhandled log request {request.GetType().Name}"),
        };
        _answered++;
        return new LogResponse.Fetched(WarcraftLogsReportJson.Bytes(body), new RateLimit(_answered * PointsPerRequest, PointsLimit, ResetsIn: TimeSpan.FromHours(1)));
    }

    // One page of a stream: what the report holds of it, and nothing for the streams no test needs yet.
    private JsonObject EventsPage(WarcraftLogsReportJson report, WarcraftLogsRequest.Events request)
    {
        var fight = report.Fights.First(candidate => candidate.Id == request.Fight);
        var next = NextPage(request);
        var all = request.Stream switch
        {
            LogStream.DamageTaken => report.DamageEvents(fight),
            LogStream.Deaths => report.DeathEvents(fight),
            LogStream.EnemyCasts => report.EnemyCastEvents(fight),
            LogStream.Interrupts => report.InterruptEvents(fight),
            LogStream.PlayerCasts => report.PlayerCastEvents(fight),
            LogStream.Dispels => report.DispelEvents(fight),
            LogStream.Debuffs => report.DebuffEvents(fight),
            LogStream.Buffs => report.BuffEvents(fight),
            _ => [],
        };

        // A paged stream holds a minute in each page; an unpaged one holds everything.
        var page = all.Where(item => item["timestamp"]!.GetValue<long>() >= request.From
            && (next is null || item["timestamp"]!.GetValue<long>() < request.From + 60000));
        return WarcraftLogsReportJson.EventsAnswer(next, page);
    }

    // Pages are a minute of the fight long, so the page a request is on is how far it is from the fight's start.
    private long? NextPage(WarcraftLogsRequest.Events events)
    {
        var page = (events.From - _reports[events.ReportCode].Fights.First(fight => fight.Id == events.Fight).Start) / 60000 + 1;
        return page < PagesPerStream ? events.From + 60000 : null;
    }
}
