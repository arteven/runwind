namespace Runwind.Core.WarcraftLogs;

/// <summary>Trades a Warcraft Logs client for an access token (the client-credentials flow).</summary>
public interface IWarcraftLogsAuthSource
{
    Task<WarcraftLogsAuthResult> RequestAccessTokenAsync(WarcraftLogsCredentials credentials, CancellationToken cancellationToken);
}

/// <summary>What Warcraft Logs answered to a token request.</summary>
public abstract record WarcraftLogsAuthResult
{
    private WarcraftLogsAuthResult() { }

    /// <summary>The client is valid.</summary>
    public sealed record Granted(AccessToken Token, DateTimeOffset ExpiresAt) : WarcraftLogsAuthResult;

    /// <summary>Warcraft Logs refused the client.</summary>
    public sealed record Rejected(string Reason) : WarcraftLogsAuthResult;

    /// <summary>No answer could be had: offline, a server error or a rate limit.</summary>
    public sealed record Unavailable(string Reason) : WarcraftLogsAuthResult;
}
