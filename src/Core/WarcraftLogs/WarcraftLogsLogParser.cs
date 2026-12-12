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

    /// <summary>The name of the stored response that holds the report's actors and abilities.</summary>
    public const string AbilitiesFileName = "abilities";

    /// <summary>The names the stored pages of an event stream start with (<c>events-damage-taken-1</c>, …).</summary>
    public const string DamageTakenFilePrefix = "events-damage-taken-";

    /// <inheritdoc cref="DamageTakenFilePrefix"/>
    public const string DeathsFilePrefix = "events-deaths-";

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

            var names = ReadNames(files);
            var events = new CombatEvents(new LogTime(end - start), pulls.ToImmutable())
            {
                Players = names.Players,
                Hits = ReadHits(files, start, names),
                Deaths = ReadDeaths(files, start, names),
            };
            return new LogParseResult.Parsed(events);
        }
        catch (JsonException ex)
        {
            return new LogParseResult.Unreadable($"A stored response is not valid JSON: {ex.Message}");
        }
    }

    // The report's actors and abilities, to say who and what an event's ids are. A Log stored before they were fetched has none.
    private static Names ReadNames(IReadOnlyList<LogFile> files)
    {
        var players = ImmutableArray.CreateBuilder<LogPlayer>();
        var actors = new Dictionary<int, string>();
        var abilities = new Dictionary<int, string>();
        if (files.FirstOrDefault(file => file.Name == AbilitiesFileName) is not { } file)
        {
            return new Names(players.ToImmutable(), actors, abilities);
        }

        using var document = JsonDocument.Parse(file.Body);
        if (TryGet(document.RootElement, out var list, "data", "reportData", "report", "masterData", "actors") && list.ValueKind == JsonValueKind.Array)
        {
            foreach (var actor in list.EnumerateArray())
            {
                if (Number(actor, "id") is not { } id || Text(actor, "name") is not { } name)
                {
                    continue;
                }

                actors[(int)id] = name;
                if (Text(actor, "type") == "Player")
                {
                    players.Add(new LogPlayer((int)id, name));
                }
            }
        }

        if (TryGet(document.RootElement, out var known, "data", "reportData", "report", "masterData", "abilities") && known.ValueKind == JsonValueKind.Array)
        {
            foreach (var ability in known.EnumerateArray())
            {
                if (Number(ability, "gameID") is { } id && Text(ability, "name") is { } name)
                {
                    abilities[(int)id] = name;
                }
            }
        }

        return new Names(players.ToImmutable(), actors, abilities);
    }

    // Every damage event that says how much health the target had left. An event's health values belong to
    // one of its two actors (`resourceActor`: 1 the source, 2 the target), and only the target's count.
    private static ImmutableArray<PlayerHit> ReadHits(IReadOnlyList<LogFile> files, long fightStart, Names names)
    {
        var hits = ImmutableArray.CreateBuilder<PlayerHit>();
        ForEachEvent(files, DamageTakenFilePrefix, item =>
        {
            if (Text(item, "type") != "damage"
                || Number(item, "timestamp") is not { } at
                || Number(item, "targetID") is not { } target
                || Number(item, "hitPoints") is not { } hitPoints
                || Number(item, "maxHitPoints") is not { } maxHitPoints
                || Number(item, "resourceActor") == 1
                || !names.IsPlayer((int)target))
            {
                return;
            }

            hits.Add(new PlayerHit(
                new LogTime(at - fightStart),
                (int)target,
                names.Actor(Number(item, "sourceID")),
                names.Ability(Number(item, "abilityGameID")),
                hitPoints,
                maxHitPoints));
        });

        return hits.ToImmutable();
    }

    private static ImmutableArray<PlayerDeath> ReadDeaths(IReadOnlyList<LogFile> files, long fightStart, Names names)
    {
        var deaths = ImmutableArray.CreateBuilder<PlayerDeath>();
        ForEachEvent(files, DeathsFilePrefix, item =>
        {
            if (Text(item, "type") != "death"
                || Number(item, "timestamp") is not { } at
                || Number(item, "targetID") is not { } target
                || !names.IsPlayer((int)target))
            {
                return;
            }

            deaths.Add(new PlayerDeath(
                new LogTime(at - fightStart),
                (int)target,
                names.Actor(Number(item, "killerID") ?? Number(item, "sourceID")),
                names.Ability(Number(item, "killingAbilityGameID") ?? Number(item, "abilityGameID"))));
        });

        return deaths.ToImmutable();
    }

    // Hands each event of each stored page of one stream to the reader. A stream with no page is empty, not an error.
    private static void ForEachEvent(IReadOnlyList<LogFile> files, string prefix, Action<JsonElement> read)
    {
        foreach (var file in files.Where(file => file.Name.StartsWith(prefix, StringComparison.Ordinal)))
        {
            using var document = JsonDocument.Parse(file.Body);
            if (TryGet(document.RootElement, out var data, "data", "reportData", "report", "events", "data") && data.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in data.EnumerateArray())
                {
                    read(item);
                }
            }
        }
    }

    // What the report calls its actors and abilities, by id. An id it doesn't know reads as an empty name.
    private sealed record Names(ImmutableArray<LogPlayer> Players, Dictionary<int, string> Actors, Dictionary<int, string> Abilities)
    {
        private readonly HashSet<int> _playerIds = [.. Players.Select(player => player.Id)];

        public bool IsPlayer(int id) => _playerIds.Contains(id);

        public string Actor(long? id) => id is { } known && Actors.TryGetValue((int)known, out var name) ? name : string.Empty;

        public string Ability(long? id) => id is { } known && Abilities.TryGetValue((int)known, out var name) ? name : string.Empty;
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
