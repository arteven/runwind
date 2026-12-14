using System.Net.Http.Headers;
using System.Text;
using Microsoft.Extensions.Logging;
using Runwind.Core.WarcraftLogs;

namespace Runwind.Sources.WarcraftLogs;

/// <summary>Asks Warcraft Logs for an access token with the client-credentials flow.</summary>
/// <remarks>
/// Logs source, endpoint, status and duration of the request, and nothing of the client, the
/// <c>Authorization</c> header or the token.
/// </remarks>
public sealed class HttpWarcraftLogsAuthSource(HttpClient httpClient, TimeProvider timeProvider, ILogger<HttpWarcraftLogsAuthSource> logger)
    : IWarcraftLogsAuthSource
{
    private static readonly Uri TokenUri = new("https://www.warcraftlogs.com/oauth/token");
    private const string Source = "WarcraftLogs";
    private const string Endpoint = "oauth/token";

    public async Task<WarcraftLogsAuthResult> RequestAccessTokenAsync(WarcraftLogsCredentials credentials, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, TokenUri)
        {
            Content = new FormUrlEncodedContent([new("grant_type", "client_credentials")]),
        };
        var basic = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{credentials.ClientId}:{credentials.ClientSecret}"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", basic);

        var started = timeProvider.GetTimestamp();
        try
        {
            using var response = await httpClient.SendAsync(request, cancellationToken);
            var body = await response.Content.ReadAsByteArrayAsync(cancellationToken);
            LogRequest((int)response.StatusCode, started);
            return WarcraftLogsTokenResponseParser.Parse((int)response.StatusCode, body, timeProvider.GetUtcNow());
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            // Offline, DNS, TLS or a timeout. A cancel by the caller is not caught here.
            logger.LogWarning(ex, "{Source} {Endpoint} failed after {ElapsedMs} ms", Source, Endpoint, ElapsedMs(started));
            return new WarcraftLogsAuthResult.Unavailable(ex is TaskCanceledException ? "Warcraft Logs timed out" : "Can't reach Warcraft Logs");
        }
    }

    private void LogRequest(int status, long started) =>
        logger.LogInformation("{Source} {Endpoint} answered {Status} in {ElapsedMs} ms", Source, Endpoint, status, ElapsedMs(started));

    private long ElapsedMs(long started) => (long)timeProvider.GetElapsedTime(started).TotalMilliseconds;
}
