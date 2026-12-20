using Runwind.Core.WarcraftLogs;

namespace Runwind.Core.Logs;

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

/// <summary>
/// One raw response kept with a Run: <paramref name="Name"/> becomes <c>log/&lt;report&gt;-&lt;fight&gt;/&lt;Name&gt;.json.gz</c>,
/// or, for a recorded Run's slice of the combat log, <c>log/local/slice.txt.gz</c>.
/// </summary>
public sealed record LogFile(string Name, byte[] Body);
