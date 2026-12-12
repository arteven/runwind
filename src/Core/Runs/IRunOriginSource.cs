namespace Runwind.Core.Runs;

/// <summary>
/// Fetches the raw response that describes a Run from one kind of origin. Returns bytes only:
/// <see cref="RunOriginRegistry"/> and Core's parsers read them.
/// </summary>
public interface IRunOriginSource
{
    /// <summary>True when this adapter fetches Runs of <paramref name="origin"/>'s kind.</summary>
    bool Handles(RunOrigin origin);

    Task<RunOriginResponse> FetchAsync(RunOrigin origin, CancellationToken cancellationToken);
}

/// <summary>What an origin answered.</summary>
public abstract record RunOriginResponse
{
    private RunOriginResponse() { }

    public sealed record Fetched(byte[] Body) : RunOriginResponse;

    /// <summary>The origin knows no such Run.</summary>
    public sealed record NotFound : RunOriginResponse;

    /// <summary>The origin is limiting requests. <paramref name="RetryAfter"/> is how long it asked us to wait, when it said.</summary>
    public sealed record RateLimited(TimeSpan? RetryAfter) : RunOriginResponse;

    /// <summary>No usable answer: offline, a timeout or a server error.</summary>
    public sealed record Unavailable(string Reason) : RunOriginResponse;
}
