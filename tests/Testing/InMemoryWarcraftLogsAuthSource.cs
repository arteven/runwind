using Runwind.Core.WarcraftLogs;

namespace Runwind.Testing;

/// <summary>
/// A Warcraft Logs auth source that lives in memory. Only the clients added with
/// <see cref="AddClient"/> are valid. Each grant is a new token, so a test can tell a re-fetch from a reuse.
/// </summary>
public sealed class InMemoryWarcraftLogsAuthSource(TimeProvider timeProvider) : IWarcraftLogsAuthSource
{
    private readonly Dictionary<string, string> _clients = [];

    /// <summary>How long a granted token lasts.</summary>
    public TimeSpan TokenLifetime { get; set; } = TimeSpan.FromHours(1);

    /// <summary>While set, every request is unavailable with this reason (offline, rate-limited, …).</summary>
    public string? UnavailableReason { get; set; }

    /// <summary>How many token requests were made.</summary>
    public int RequestCount { get; private set; }

    /// <summary>The credentials of the last request.</summary>
    public WarcraftLogsCredentials? LastRequest { get; private set; }

    /// <summary>Thrown by every request while set, to test what happens when something unexpected breaks.</summary>
    public Exception? Failure { get; set; }

    /// <summary>While set, a request waits for this task before it answers, so a test can look at the app mid-request.</summary>
    public Task? Gate { get; set; }

    public void AddClient(string clientId, string clientSecret) => _clients[clientId] = clientSecret;

    public void RemoveClient(string clientId) => _clients.Remove(clientId);

    public async Task<WarcraftLogsAuthResult> RequestAccessTokenAsync(WarcraftLogsCredentials credentials, CancellationToken cancellationToken)
    {
        RequestCount++;
        LastRequest = credentials;
        if (Gate is not null)
        {
            await Gate;
        }

        if (Failure is not null)
        {
            throw Failure;
        }

        WarcraftLogsAuthResult result = UnavailableReason is not null
            ? new WarcraftLogsAuthResult.Unavailable(UnavailableReason)
            : _clients.TryGetValue(credentials.ClientId, out var secret) && secret == credentials.ClientSecret
                ? new WarcraftLogsAuthResult.Granted(new AccessToken($"token-{RequestCount}"), timeProvider.GetUtcNow() + TokenLifetime)
                : new WarcraftLogsAuthResult.Rejected("invalid_client");

        return result;
    }
}
