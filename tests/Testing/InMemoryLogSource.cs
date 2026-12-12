using Runwind.Core.Logs;

namespace Runwind.Testing;

/// <summary>
/// A Log source that lives in memory: it answers for the reports added with <see cref="Add"/> and
/// says a report it doesn't know doesn't exist. Set <see cref="Forced"/> to make every request
/// answer the same.
/// </summary>
public sealed class InMemoryLogSource : ILogSource
{
    private readonly Dictionary<string, WarcraftLogsReportJson> _reports = [];
    private readonly HashSet<string> _private = [];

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

    /// <summary>The requests answered, in order.</summary>
    public List<LogRequest> Requests { get; } = [];

    public void Add(WarcraftLogsReportJson report) => _reports[report.Code] = report;

    /// <summary>Makes a report private: Warcraft Logs answers it with a permission error.</summary>
    public void MakePrivate(string reportCode) => _private.Add(reportCode);

    public bool Handles(LogLocator locator) => locator is LogLocator.WarcraftLogs;

    public async Task<LogResponse> FetchAsync(LogRequest request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        if (Gate is not null && Requests.Count > RequestsBeforeGate)
        {
            await Gate;
        }

        if (Failure is not null)
        {
            throw Failure;
        }

        if (Forced is not null)
        {
            return Forced;
        }

        var code = request switch
        {
            LogRequest.ReportFights fights => fights.ReportCode,
            LogRequest.FightHeader header => header.ReportCode,
            LogRequest.Abilities abilities => abilities.ReportCode,
            LogRequest.Events events => events.ReportCode,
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
            LogRequest.ReportFights => report.FightsAnswer(),
            LogRequest.FightHeader header => report.FightHeaderAnswer(header.Fight),
            LogRequest.Abilities => WarcraftLogsReportJson.AbilitiesAnswer(),
            LogRequest.Events events => WarcraftLogsReportJson.EventsAnswer(NextPage(events)),
            _ => throw new InvalidOperationException($"Unhandled log request {request.GetType().Name}"),
        };
        return new LogResponse.Fetched(WarcraftLogsReportJson.Bytes(body));
    }

    // Pages are a minute of the fight long, so the page a request is on is how far it is from the fight's start.
    private long? NextPage(LogRequest.Events events)
    {
        var page = (events.From - _reports[events.ReportCode].Fights.First(fight => fight.Id == events.Fight).Start) / 60000 + 1;
        return page < PagesPerStream ? events.From + 60000 : null;
    }
}
