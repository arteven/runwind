using Runwind.Core.Logs;

namespace Runwind.Core.WarcraftLogs;

/// <summary>
/// Fetches the raw responses that make up a Log from Warcraft Logs. Returns bytes only: Core's
/// parsers read them and the Library keeps them as they are. A Log that isn't downloaded has no
/// source and no request.
/// </summary>
public interface IWarcraftLogsLogSource
{
    /// <summary>True when this adapter fetches Logs of <paramref name="locator"/>'s kind.</summary>
    bool Handles(LogLocator locator);

    Task<LogResponse> FetchAsync(WarcraftLogsRequest request, CancellationToken cancellationToken);
}

/// <summary>One request to a Warcraft Logs report. A closed type; only the adapter turns it into a query.</summary>
public abstract record WarcraftLogsRequest
{
    private WarcraftLogsRequest() { }

    /// <summary>Every fight of a report, with the fields the match rule reads.</summary>
    public sealed record ReportFights(string ReportCode) : WarcraftLogsRequest;

    /// <summary>One fight's header, with its <c>dungeonPulls</c>.</summary>
    public sealed record FightHeader(string ReportCode, int Fight) : WarcraftLogsRequest;

    /// <summary>The report's ability table: <c>gameID</c>, name, icon.</summary>
    public sealed record Abilities(string ReportCode) : WarcraftLogsRequest;

    /// <summary>One page of one event stream of a fight, from <paramref name="From"/> (report-relative ms) to <paramref name="To"/>.</summary>
    public sealed record Events(string ReportCode, int Fight, LogStream Stream, long From, long To) : WarcraftLogsRequest;
}
