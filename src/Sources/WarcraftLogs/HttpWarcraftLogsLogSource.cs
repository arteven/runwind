using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Runwind.Core.Logs;
using Runwind.Core.WarcraftLogs;

namespace Runwind.Sources.WarcraftLogs;

/// <summary>
/// Fetches the raw responses of a Log from the Warcraft Logs API: one GraphQL POST per
/// <see cref="WarcraftLogsRequest"/>, authorised with the session's access token. A 401/403 fetches a new
/// token and asks once more. Returns the raw body only; Core reads it.
/// </summary>
/// <remarks>
/// Logs, at Debug, source, endpoint, status, duration and, where the API reports it, the running
/// total of points spent this hour against the hourly limit, for every request. Never logs the
/// token or the client. (A Log's code is public and the workflow logs it, but this adapter doesn't need to.)
/// </remarks>
public sealed class HttpWarcraftLogsLogSource(HttpClient httpClient, WarcraftLogsSession session, TimeProvider timeProvider, string userAgent, ILogger<HttpWarcraftLogsLogSource> logger)
    : IWarcraftLogsLogSource
{
    private static readonly Uri ApiUri = new("https://www.warcraftlogs.com/api/v2/client");
    private const string Source = "WarcraftLogs";
    private const string Endpoint = "api/v2/client";

    // Every query also asks for the budget, so each request can log the hour's running total.
    private const string Budget = "rateLimitData { pointsSpentThisHour limitPerHour pointsResetIn }";

    // The most events a page may hold.
    private const int PageSize = 10000;

    public bool Handles(LogLocator locator) => locator is LogLocator.WarcraftLogs;

    public async Task<LogResponse> FetchAsync(WarcraftLogsRequest request, CancellationToken cancellationToken)
    {
        var payload = Encoding.UTF8.GetBytes(Payload(request));
        var label = Label(request);

        for (var attempt = 1; ; attempt++)
        {
            var token = await session.GetAccessTokenAsync(cancellationToken);
            if (token is null)
            {
                logger.LogWarning("{Source} {Endpoint} {Request}: no access token, the client is missing or refused", Source, Endpoint, label);
                return new LogResponse.CredentialsRejected();
            }

            var result = await SendAsync(payload, token, label, cancellationToken);
            if (result is LogResponse.CredentialsRejected && attempt == 1)
            {
                session.AccessTokenRejected();
                continue;
            }

            return result;
        }
    }

    private async Task<LogResponse> SendAsync(byte[] payload, AccessToken token, string label, CancellationToken cancellationToken)
    {
        using var message = new HttpRequestMessage(HttpMethod.Post, ApiUri) { Content = new ByteArrayContent(payload) };
        message.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Value);
        message.Headers.TryAddWithoutValidation("User-Agent", userAgent);

        var started = timeProvider.GetTimestamp();
        try
        {
            using var response = await httpClient.SendAsync(message, cancellationToken);
            var body = await response.Content.ReadAsByteArrayAsync(cancellationToken);
            var budget = response.IsSuccessStatusCode ? WarcraftLogsReportParser.ReadRateLimit(body) : null;
            if (budget is null)
            {
                logger.LogDebug("{Source} {Endpoint} {Request} answered {Status} in {ElapsedMs} ms", Source, Endpoint, label, (int)response.StatusCode, ElapsedMs(started));
            }
            else
            {
                logger.LogDebug(
                    "{Source} {Endpoint} {Request} answered {Status} in {ElapsedMs} ms, {PointsSpent} of {PointsLimit} points spent this hour",
                    Source, Endpoint, label, (int)response.StatusCode, ElapsedMs(started), budget.PointsSpentThisHour, budget.LimitPerHour);
            }

            if (response.IsSuccessStatusCode)
            {
                return new LogResponse.Fetched(body, budget);
            }

            return response.StatusCode switch
            {
                HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => new LogResponse.CredentialsRejected(),
                HttpStatusCode.TooManyRequests => new LogResponse.RateLimited(RetryAfter(response)),
                _ => new LogResponse.Unavailable($"Warcraft Logs answered {(int)response.StatusCode}"),
            };
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            // Offline, DNS, TLS or a timeout. A cancel by the caller is not caught here.
            logger.LogWarning(ex, "{Source} {Endpoint} {Request} failed after {ElapsedMs} ms", Source, Endpoint, label, ElapsedMs(started));
            return new LogResponse.Unavailable(ex is TaskCanceledException ? "Warcraft Logs timed out" : "Can't reach Warcraft Logs");
        }
    }

    // The GraphQL request. Values go in as variables; only fixed words (the data type, hostility) are written into the query.
    private static string Payload(WarcraftLogsRequest request)
    {
        var (query, variables) = request switch
        {
            WarcraftLogsRequest.ReportFights fights => (
                $$"""query($code: String!) { {{Budget}} reportData { report(code: $code) { fights { id name difficulty keystoneLevel keystoneTime startTime endTime gameZone { id name } } } } }""",
                new Dictionary<string, object> { ["code"] = fights.ReportCode }),
            WarcraftLogsRequest.FightHeader header => (
                $$"""query($code: String!, $fight: Int!) { {{Budget}} reportData { report(code: $code) { code title startTime endTime fights(fightIDs: [$fight]) { id name difficulty keystoneLevel keystoneTime keystoneBonus startTime endTime gameZone { id name } dungeonPulls { id name encounterID startTime endTime x y boundingBox { minX maxX minY maxY } maps { id } enemyNPCs { id gameID minimumInstanceID maximumInstanceID } } } } } }""",
                new Dictionary<string, object> { ["code"] = header.ReportCode, ["fight"] = header.Fight }),
            WarcraftLogsRequest.Abilities abilities => (
                $$"""query($code: String!) { {{Budget}} reportData { report(code: $code) { masterData { abilities { gameID name icon type } actors { id name type subType petOwner } } } } }""",
                new Dictionary<string, object> { ["code"] = abilities.ReportCode }),
            WarcraftLogsRequest.Events events => (
                $$"""query($code: String!, $fight: Int!, $from: Float!, $to: Float!) { {{Budget}} reportData { report(code: $code) { events(fightIDs: [$fight], startTime: $from, endTime: $to, limit: {{PageSize}}, {{EventArguments(events.Stream)}}) { data nextPageTimestamp } } } }""",
                new Dictionary<string, object> { ["code"] = events.ReportCode, ["fight"] = events.Fight, ["from"] = events.From, ["to"] = events.To }),
            _ => throw new InvalidOperationException($"Unhandled log request {request.GetType().Name}"),
        };

        return JsonSerializer.Serialize(new Dictionary<string, object> { ["query"] = query, ["variables"] = variables });
    }

    private static string EventArguments(LogStream stream) => stream switch
    {
        LogStream.PlayerCasts => "dataType: Casts, hostilityType: Friendlies, includeResources: true",
        LogStream.Buffs => "dataType: Buffs, hostilityType: Friendlies",
        LogStream.Debuffs => "dataType: Debuffs, hostilityType: Friendlies",
        LogStream.DamageTaken => "dataType: DamageTaken, hostilityType: Friendlies, includeResources: true",
        LogStream.Deaths => "dataType: Deaths, hostilityType: Friendlies",
        LogStream.Interrupts => "dataType: Interrupts, hostilityType: Friendlies",
        LogStream.Dispels => "dataType: Dispels, hostilityType: Friendlies",

        // Casts include the begincast events. Ability 1 is the melee swing.
        LogStream.EnemyCasts => "dataType: Casts, hostilityType: Enemies, filterExpression: \"ability.id != 1\"",
        _ => throw new InvalidOperationException($"Unhandled stream {stream}"),
    };

    // What the log says about a request: its kind and stream, never the report.
    private static string Label(WarcraftLogsRequest request) => request switch
    {
        WarcraftLogsRequest.ReportFights => "fights",
        WarcraftLogsRequest.FightHeader => "fight header",
        WarcraftLogsRequest.Abilities => "abilities",
        WarcraftLogsRequest.Events events => $"events {events.Stream} from {events.From.ToString(CultureInfo.InvariantCulture)}",
        _ => throw new InvalidOperationException($"Unhandled log request {request.GetType().Name}"),
    };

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
