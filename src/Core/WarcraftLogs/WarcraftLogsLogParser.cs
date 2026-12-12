using System.Collections.Immutable;
using System.Text.Json;
using Runwind.Core.Logs;
using Runwind.Core.Replay;
using Runwind.Core.Time;

namespace Runwind.Core.WarcraftLogs;

/// <summary>
/// Reads the responses kept for a Warcraft Logs report and fight into <see cref="CombatEvents"/>.
/// The Pulls come from the fight header's <c>dungeonPulls</c> (an <c>encounterID</c> of 0 is trash),
/// and every time is taken from the fight's own start, so the report's clock never leaks out. The
/// only place that knows these field names; each answer's other fields are read by later tickets.
/// </summary>
public sealed class WarcraftLogsLogParser : ILogParser
{
    /// <summary>The name of the stored response that holds the fight header.</summary>
    public const string FightFileName = "fight";

    public bool Handles(LogLocator locator) => locator is LogLocator.WarcraftLogs;

    public LogParseResult Parse(IReadOnlyList<LogFile> files)
    {
        var header = files.FirstOrDefault(file => file.Name == FightFileName);
        if (header is null)
        {
            return new LogParseResult.Unreadable("The Log has no fight header");
        }

        try
        {
            using var document = JsonDocument.Parse(header.Body);
            if (WarcraftLogsReportParser.ReadFailure(header.Body) is { } failure)
            {
                return new LogParseResult.Unreadable($"The fight header is an error answer ({failure.GetType().Name})");
            }

            if (!TryGet(document.RootElement, out var fights, "data", "reportData", "report", "fights")
                || fights.ValueKind != JsonValueKind.Array
                || fights.GetArrayLength() != 1)
            {
                return new LogParseResult.Unreadable("The fight header does not hold exactly one fight");
            }

            var fight = fights[0];
            if (Number(fight, "startTime") is not { } start || Number(fight, "endTime") is not { } end || end < start)
            {
                return new LogParseResult.Unreadable("The fight has no usable start and end");
            }

            var pulls = ImmutableArray.CreateBuilder<CombatPull>();
            if (TryGet(fight, out var dungeonPulls, "dungeonPulls") && dungeonPulls.ValueKind == JsonValueKind.Array)
            {
                foreach (var pull in dungeonPulls.EnumerateArray())
                {
                    if (Number(pull, "startTime") is not { } pullStart || Number(pull, "endTime") is not { } pullEnd)
                    {
                        continue;
                    }

                    pulls.Add(new CombatPull(
                        Text(pull, "name") ?? string.Empty,
                        (Number(pull, "encounterID") ?? 0) != 0,
                        new LogTime(pullStart - start),
                        new LogTime(pullEnd - start),
                        Actors(pull)));
                }
            }

            return new LogParseResult.Parsed(new CombatEvents(new LogTime(end - start), pulls.ToImmutable()));
        }
        catch (JsonException ex)
        {
            return new LogParseResult.Unreadable($"The fight header is not valid JSON: {ex.Message}");
        }
    }

    // The enemies a Pull lists (`enemyNPCs`): the Log's actor id and the game's id for each.
    private static ImmutableArray<EnemyActor> Actors(JsonElement pull)
    {
        if (!TryGet(pull, out var enemies, "enemyNPCs") || enemies.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var actors = ImmutableArray.CreateBuilder<EnemyActor>();
        foreach (var enemy in enemies.EnumerateArray())
        {
            if (Number(enemy, "id") is { } id && Number(enemy, "gameID") is { } gameId)
            {
                actors.Add(new EnemyActor((int)id, (int)gameId));
            }
        }

        return actors.ToImmutable();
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

    private static string? Text(JsonElement element, string name) =>
        TryGet(element, out var found, name) && found.ValueKind == JsonValueKind.String ? found.GetString() : null;

    private static long? Number(JsonElement element, string name) =>
        TryGet(element, out var found, name) && found.ValueKind == JsonValueKind.Number && found.TryGetDouble(out var number) ? (long)number : null;
}
