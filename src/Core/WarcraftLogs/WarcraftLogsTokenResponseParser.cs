using System.Text.Json;

namespace Runwind.Core.WarcraftLogs;

/// <summary>Reads Warcraft Logs' answer to a client-credentials token request. Sources hand it raw bytes.</summary>
public static class WarcraftLogsTokenResponseParser
{
    // Without an expires_in the token is treated as short-lived, so it is fetched again soon.
    private static readonly TimeSpan DefaultLifetime = TimeSpan.FromMinutes(5);

    /// <param name="statusCode">The HTTP status code.</param>
    /// <param name="body">The raw response body.</param>
    /// <param name="now">When the response arrived, to date the token's expiry.</param>
    public static WarcraftLogsAuthResult Parse(int statusCode, ReadOnlySpan<byte> body, DateTimeOffset now)
    {
        var json = TryReadObject(body);

        if (statusCode is >= 200 and < 300)
        {
            var token = json is { } ok && ok.TryGetProperty("access_token", out var value) && value.ValueKind == JsonValueKind.String
                ? value.GetString()
                : null;
            if (string.IsNullOrEmpty(token))
            {
                return new WarcraftLogsAuthResult.Unavailable("Warcraft Logs sent no access token");
            }

            var lifetime = json is { } timed && timed.TryGetProperty("expires_in", out var seconds) && seconds.TryGetDouble(out var s) && s > 0
                ? TimeSpan.FromSeconds(s)
                : DefaultLifetime;
            return new WarcraftLogsAuthResult.Granted(new AccessToken(token), now + lifetime);
        }

        // 400, 401 and 403 mean the client itself was refused. Anything else (429, 5xx) is Warcraft Logs, not the client.
        if (statusCode is 400 or 401 or 403)
        {
            return new WarcraftLogsAuthResult.Rejected(ReadReason(json) ?? $"HTTP {statusCode}");
        }

        return new WarcraftLogsAuthResult.Unavailable(statusCode == 429
            ? "Warcraft Logs rate limit reached"
            : $"Warcraft Logs answered HTTP {statusCode}");
    }

    private static JsonElement? TryReadObject(ReadOnlySpan<byte> body)
    {
        try
        {
            var element = JsonSerializer.Deserialize<JsonElement>(body);
            return element.ValueKind == JsonValueKind.Object ? element : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? ReadReason(JsonElement? json)
    {
        if (json is not { } element)
        {
            return null;
        }

        foreach (var name in new[] { "error_description", "message", "error" })
        {
            if (element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } text)
            {
                return text;
            }
        }

        return null;
    }
}
