using System.Text.Json;

namespace Runwind.Core.WarcraftLogs;

/// <summary>
/// Reads the pieces of Warcraft Logs' GraphQL answers that Runwind acts on: the fights of a
/// report, the next page of an event stream, the points spent, and the errors it answers with
/// inside a 200. The only place that knows these field names. Everything else in an answer is kept
/// raw and read later.
/// </summary>
public static class WarcraftLogsReportParser
{
    /// <summary>Warcraft Logs' difficulty number for a Mythic+ (keystone) fight.</summary>
    public const int MythicPlusDifficulty = 10;

    /// <summary>Reads the answer to <c>WarcraftLogsRequest.ReportFights</c>.</summary>
    public static ReportRead ReadFights(ReadOnlyMemory<byte> body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            if (ReadErrors(root) is { } failure)
            {
                return failure;
            }

            if (!TryGet(root, out var fights, "data", "reportData", "report", "fights") || fights.ValueKind != JsonValueKind.Array)
            {
                return new ReportRead.Unreadable("The answer has no fights");
            }

            var read = new List<ReportFight>();
            foreach (var fight in fights.EnumerateArray())
            {
                if (Number(fight, "id") is not { } id || Number(fight, "startTime") is not { } start || Number(fight, "endTime") is not { } end)
                {
                    continue;
                }

                read.Add(new ReportFight(
                    (int)id,
                    (int?)Number(fight, "difficulty"),
                    (int?)Number(fight, "keystoneLevel"),
                    Number(fight, "keystoneTime"),
                    Text(fight, "gameZone", "name") ?? Text(fight, "name"),
                    start,
                    end));
            }

            return new ReportRead.Fights(read);
        }
        catch (JsonException ex)
        {
            return new ReportRead.Unreadable($"The answer is not valid JSON: {ex.Message}");
        }
    }

    /// <summary>
    /// Whether an answer is an error Warcraft Logs sent inside a 200: a private or unknown report,
    /// or anything else. Null when the answer holds no errors.
    /// </summary>
    public static ReportRead? ReadFailure(ReadOnlyMemory<byte> body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            return ReadErrors(document.RootElement);
        }
        catch (JsonException ex)
        {
            return new ReportRead.Unreadable($"The answer is not valid JSON: {ex.Message}");
        }
    }

    /// <summary>The <c>nextPageTimestamp</c> of an events answer: where the next page starts, or null on the last page.</summary>
    public static long? ReadNextPage(ReadOnlyMemory<byte> body)
    {
        using var document = JsonDocument.Parse(body);
        return TryGet(document.RootElement, out var next, "data", "reportData", "report", "events", "nextPageTimestamp") && next.ValueKind == JsonValueKind.Number && next.TryGetInt64(out var timestamp)
            ? timestamp
            : null;
    }

    /// <summary>The points budget an answer reports (<c>rateLimitData</c>), or null when it doesn't.</summary>
    public static RateLimit? ReadRateLimit(ReadOnlyMemory<byte> body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            if (!TryGet(document.RootElement, out var data, "data", "rateLimitData") || data.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            return Decimal(data, "pointsSpentThisHour") is { } spent && Decimal(data, "limitPerHour") is { } limit
                ? new RateLimit(spent, limit, Decimal(data, "pointsResetIn") is { } reset ? TimeSpan.FromSeconds(reset) : null)
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static ReportRead? ReadErrors(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            return new ReportRead.Unreadable("The answer is not a JSON object");
        }

        if (!root.TryGetProperty("errors", out var errors) || errors.ValueKind != JsonValueKind.Array || errors.GetArrayLength() == 0)
        {
            return null;
        }

        var messages = errors.EnumerateArray().Select(error => Text(error, "message") ?? string.Empty).ToList();
        if (messages.Any(message => message.Contains("permission", StringComparison.OrdinalIgnoreCase) || message.Contains("private", StringComparison.OrdinalIgnoreCase)))
        {
            return new ReportRead.Private();
        }

        if (messages.Any(message => message.Contains("does not exist", StringComparison.OrdinalIgnoreCase) || message.Contains("not found", StringComparison.OrdinalIgnoreCase)))
        {
            return new ReportRead.NotFound();
        }

        return new ReportRead.Unreadable(string.Join("; ", messages.Where(message => message.Length > 0).DefaultIfEmpty("Warcraft Logs answered with an error")));
    }

    private static bool TryGet(JsonElement element, out JsonElement found, params string[] path)
    {
        found = element;
        foreach (var name in path)
        {
            if (found.ValueKind != JsonValueKind.Object || !found.TryGetProperty(name, out found))
            {
                return false;
            }
        }

        return true;
    }

    private static string? Text(JsonElement element, params string[] path) =>
        TryGet(element, out var found, path) && found.ValueKind == JsonValueKind.String ? found.GetString() : null;

    private static long? Number(JsonElement element, string name) =>
        TryGet(element, out var found, name) && found.ValueKind == JsonValueKind.Number && found.TryGetDouble(out var number) ? (long)number : null;

    private static double? Decimal(JsonElement element, string name) =>
        TryGet(element, out var found, name) && found.ValueKind == JsonValueKind.Number && found.TryGetDouble(out var number) ? number : null;
}

/// <summary>
/// One fight of a report, as Warcraft Logs lists it. <paramref name="Start"/> and <paramref name="End"/>
/// are milliseconds from the start of the report, the clock its event requests use.
/// </summary>
public sealed record ReportFight(int Id, int? Difficulty, int? KeystoneLevel, long? KeystoneTime, string? Zone, long Start, long End);

/// <summary>The points budget Warcraft Logs reports on an answer.</summary>
public sealed record RateLimit(double PointsSpentThisHour, double LimitPerHour, TimeSpan? ResetsIn);

/// <summary>What reading a report answer gave.</summary>
public abstract record ReportRead
{
    private ReportRead() { }

    public sealed record Fights(IReadOnlyList<ReportFight> Items) : ReportRead;

    /// <summary>The report is private: only its owner can read it.</summary>
    public sealed record Private : ReportRead;

    /// <summary>Warcraft Logs knows no such report.</summary>
    public sealed record NotFound : ReportRead;

    /// <summary>The answer is not what Warcraft Logs is meant to send.</summary>
    public sealed record Unreadable(string Reason) : ReportRead;
}
