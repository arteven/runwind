using System.Net;
using Microsoft.Extensions.Logging;
using Runwind.Core.Runs;

namespace Runwind.Sources.RaiderIo;

/// <summary>
/// Fetches a Raider.IO run's details: one unauthenticated GET that sends Runwind's own
/// User-Agent. Answers 429 by waiting as long as <c>Retry-After</c> says (up to
/// <see cref="MaxBackoff"/>) and asking once more. Returns the raw body only; Core parses it.
/// </summary>
/// <remarks>Logs source, endpoint, status and duration of every request.</remarks>
public sealed class HttpRaiderIoRunOriginSource(HttpClient httpClient, TimeProvider timeProvider, string userAgent, ILogger<HttpRaiderIoRunOriginSource> logger)
    : IRunOriginSource
{
    /// <summary>The longest a <c>Retry-After</c> is waited out. A longer one is handed to the user as a rate limit instead.</summary>
    public static readonly TimeSpan MaxBackoff = TimeSpan.FromSeconds(30);

    private const string Source = "RaiderIo";
    private const string Endpoint = "api/v1/mythic-plus/run-details";

    public bool Handles(RunOrigin origin) => origin is RunOrigin.RaiderIo;

    public async Task<RunOriginResponse> FetchAsync(RunOrigin origin, CancellationToken cancellationToken)
    {
        var raiderIo = (RunOrigin.RaiderIo)origin;
        var uri = new Uri($"https://raider.io/{Endpoint}?season={Uri.EscapeDataString(raiderIo.Season)}&id={raiderIo.Id}");

        var response = await RequestAsync(uri, cancellationToken);
        if (response is RunOriginResponse.RateLimited { RetryAfter: { } wait } && wait <= MaxBackoff)
        {
            logger.LogInformation("{Source} {Endpoint} is rate limited, waiting {WaitSeconds} s before asking again", Source, Endpoint, wait.TotalSeconds);
            await Task.Delay(wait, timeProvider, cancellationToken);
            response = await RequestAsync(uri, cancellationToken);
        }

        return response;
    }

    private async Task<RunOriginResponse> RequestAsync(Uri uri, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.TryAddWithoutValidation("User-Agent", userAgent);
        request.Headers.TryAddWithoutValidation("Accept", "application/json");

        var started = timeProvider.GetTimestamp();
        try
        {
            using var response = await httpClient.SendAsync(request, cancellationToken);
            var body = await response.Content.ReadAsByteArrayAsync(cancellationToken);
            logger.LogInformation("{Source} {Endpoint} answered {Status} in {ElapsedMs} ms", Source, Endpoint, (int)response.StatusCode, ElapsedMs(started));

            if (response.IsSuccessStatusCode)
            {
                return new RunOriginResponse.Fetched(body);
            }

            return response.StatusCode switch
            {
                HttpStatusCode.TooManyRequests => new RunOriginResponse.RateLimited(RetryAfter(response)),
                HttpStatusCode.NotFound => new RunOriginResponse.NotFound(),
                _ => new RunOriginResponse.Unavailable($"Raider.IO answered {(int)response.StatusCode}"),
            };
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            // Offline, DNS, TLS or a timeout. A cancel by the caller is not caught here.
            logger.LogWarning(ex, "{Source} {Endpoint} failed after {ElapsedMs} ms", Source, Endpoint, ElapsedMs(started));
            return new RunOriginResponse.Unavailable(ex is TaskCanceledException ? "Raider.IO timed out" : "Can't reach Raider.IO");
        }
    }

    private TimeSpan? RetryAfter(HttpResponseMessage response)
    {
        var header = response.Headers.RetryAfter;
        if (header?.Delta is { } delta)
        {
            return delta < TimeSpan.Zero ? TimeSpan.Zero : delta;
        }

        if (header?.Date is { } date)
        {
            var wait = date - timeProvider.GetUtcNow();
            return wait < TimeSpan.Zero ? TimeSpan.Zero : wait;
        }

        return null;
    }

    private long ElapsedMs(long started) => (long)timeProvider.GetElapsedTime(started).TotalMilliseconds;
}
