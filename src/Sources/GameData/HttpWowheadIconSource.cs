using System.Net;
using Microsoft.Extensions.Logging;
using Runwind.Core.GameData;

namespace Runwind.Sources.GameData;

/// <summary>
/// Spell icons from Wowhead's icon CDN: Blizzard's icon art at 56×56, one JPEG for each name, with no account and no
/// key. Every icon asked for is one the cache didn't have.
/// </summary>
public sealed class HttpWowheadIconSource(
    HttpClient httpClient,
    TimeProvider timeProvider,
    string userAgent,
    ILogger<HttpWowheadIconSource> logger) : IIconSource
{
    private const string Root = "https://wow.zamimg.com";

    public string Name => "Wowhead";

    public string Host => "wow.zamimg.com";

    public async Task<IconDownload> DownloadAsync(IconName name, CancellationToken cancellationToken)
    {
        var endpoint = $"images/wow/icons/large/{Uri.EscapeDataString(name.FileName)}";
        var started = timeProvider.GetTimestamp();
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"{Root}/{endpoint}");
            request.Headers.UserAgent.ParseAdd(userAgent);
            using var response = await httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
            logger.LogInformation(
                "{Source} {Endpoint} answered {Status} in {ElapsedMs} ms, cache {Cache}",
                Host,
                endpoint,
                (int)response.StatusCode,
                ElapsedMs(started),
                "miss");
            return response.StatusCode == HttpStatusCode.OK
                ? new IconDownload.Downloaded(await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false))
                : new IconDownload.Unavailable($"HTTP {(int)response.StatusCode}");
        }
        catch (Exception ex) when (NetworkFailure.ReasonOf(ex, cancellationToken) is { } reason)
        {
            logger.LogWarning(ex, "{Source} {Endpoint} failed after {ElapsedMs} ms, cache {Cache}", Host, endpoint, ElapsedMs(started), "miss");
            return new IconDownload.Unavailable(reason);
        }
    }

    private long ElapsedMs(long started) => (long)timeProvider.GetElapsedTime(started).TotalMilliseconds;
}
