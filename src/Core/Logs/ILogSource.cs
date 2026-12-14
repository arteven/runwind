using Runwind.Core.WarcraftLogs;

namespace Runwind.Core.Logs;

/// <summary>
/// Fetches the raw responses that make up a Log from one kind of host. Returns bytes only: Core's
/// parsers read them and the Library keeps them as they are.
/// </summary>
public interface ILogSource
{
    /// <summary>True when this adapter fetches Logs of <paramref name="locator"/>'s kind.</summary>
    bool Handles(LogLocator locator);

    Task<LogResponse> FetchAsync(LogRequest request, CancellationToken cancellationToken);
}

/// <summary>One request to a Warcraft Logs report. A closed type; only the adapter turns it into a query.</summary>
public abstract record LogRequest
{
    private LogRequest() { }

    /// <summary>Every fight of a report, with the fields the match rule reads.</summary>
    public sealed record ReportFights(string ReportCode) : LogRequest;

    /// <summary>One fight's header, with its <c>dungeonPulls</c>.</summary>
    public sealed record FightHeader(string ReportCode, int Fight) : LogRequest;

    /// <summary>The report's ability table: <c>gameID</c>, name, icon.</summary>
    public sealed record Abilities(string ReportCode) : LogRequest;

    /// <summary>One page of one event stream of a fight, from <paramref name="From"/> (report-relative ms) to <paramref name="To"/>.</summary>
    public sealed record Events(string ReportCode, int Fight, LogStream Stream, long From, long To) : LogRequest;
}

/// <summary>The event streams a Log is made of, each fetched for the whole party (never per player).</summary>
public enum LogStream
{
    /// <summary>Player casts, with resources.</summary>
    PlayerCasts,
    Buffs,
    Debuffs,

    /// <summary>Damage taken, with resources.</summary>
    DamageTaken,
    Deaths,
    Interrupts,
    Dispels,

    /// <summary>Enemy casts, including <c>begincast</c>, without melee.</summary>
    EnemyCasts,
}

/// <summary>What a Log host answered to one request.</summary>
public abstract record LogResponse
{
    private LogResponse() { }

    /// <summary>The raw body of a successful answer, and the points budget the answer reported, when it did.</summary>
    public sealed record Fetched(byte[] Body, RateLimit? Budget = null) : LogResponse;

    /// <summary>The host is limiting requests. <paramref name="ResetsIn"/> is how long until it lets us on, when it said.</summary>
    public sealed record RateLimited(TimeSpan? ResetsIn) : LogResponse;

    /// <summary>The host refused Runwind's API client, or there is none.</summary>
    public sealed record CredentialsRejected : LogResponse;

    /// <summary>No usable answer: offline, a timeout or a server error.</summary>
    public sealed record Unavailable(string Reason) : LogResponse;
}

/// <summary>One raw response kept with a Run: <paramref name="Name"/> becomes <c>log/&lt;report&gt;-&lt;fight&gt;/&lt;Name&gt;.json.gz</c>.</summary>
public sealed record LogFile(string Name, byte[] Body);
