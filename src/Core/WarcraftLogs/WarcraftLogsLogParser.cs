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

    /// <inheritdoc cref="DamageTakenFilePrefix"/>
    public const string EnemyCastsFilePrefix = "events-enemy-casts-";

    /// <inheritdoc cref="DamageTakenFilePrefix"/>
    public const string InterruptsFilePrefix = "events-interrupts-";

    // Warcraft Logs' ability id for a plain melee swing.
    private const int MeleeAbilityId = 1;

    // The longest a `begincast` waits for its `cast`, or for the interrupt that stopped it.
    private const long LongestCastMs = 15_000;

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
            var taken = ReadDamageTaken(files, start, names);
            var events = new CombatEvents(new LogTime(end - start), pulls.ToImmutable())
            {
                Players = [.. names.Players.Select(player => taken.MaxHealth.TryGetValue(player.Id, out var health) ? player with { MaxHitPoints = health } : player)],
                Hits = taken.Hits,
                Damage = taken.Damage,
                Deaths = ReadDeaths(files, start, names),
                EnemyCasts = ReadEnemyCasts(files, start, names),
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
        var enemies = new HashSet<int>();
        var bosses = new HashSet<int>();
        if (files.FirstOrDefault(file => file.Name == AbilitiesFileName) is not { } file)
        {
            return new Names(players.ToImmutable(), actors, abilities, enemies, bosses);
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
                switch (Text(actor, "type"))
                {
                    case "Player":
                        players.Add(new LogPlayer((int)id, name));
                        break;
                    case "NPC":
                        enemies.Add((int)id);
                        if (Text(actor, "subType") == "Boss")
                        {
                            bosses.Add((int)id);
                        }

                        break;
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

        return new Names(players.ToImmutable(), actors, abilities, enemies, bosses);
    }

    // The damage players took, read two ways. Every event that says how much health the target had left is a hit, for
    // Near-deaths: an event's health values belong to one of its two actors (`resourceActor`: 1 the source, 2 the
    // target), and only the target's count. Every event where an enemy took health or shield off a player is damage,
    // for Spikes, with or without health values. The target's health values also say how much health a player has.
    private static DamageRead ReadDamageTaken(IReadOnlyList<LogFile> files, long fightStart, Names names)
    {
        var hits = ImmutableArray.CreateBuilder<PlayerHit>();
        var damage = ImmutableArray.CreateBuilder<PlayerDamage>();
        var samples = new Dictionary<int, List<long>>();
        ForEachEvent(files, DamageTakenFilePrefix, item =>
        {
            if (Text(item, "type") != "damage"
                || Number(item, "timestamp") is not { } at
                || Number(item, "targetID") is not { } target
                || !names.IsPlayer((int)target))
            {
                return;
            }

            var time = new LogTime(at - fightStart);
            var source = Number(item, "sourceID");
            var ability = Number(item, "abilityGameID");
            var targets = Number(item, "resourceActor") != 1;
            if (targets && Number(item, "maxHitPoints") is { } sampled and > 0)
            {
                if (!samples.TryGetValue((int)target, out var list))
                {
                    samples[(int)target] = list = [];
                }

                list.Add(sampled);
            }

            if (source is { } by && names.IsEnemy((int)by) && (Number(item, "amount") ?? 0) + (Number(item, "absorbed") ?? 0) is > 0 and var taken)
            {
                damage.Add(new PlayerDamage(time, (int)target, names.Ability(ability), taken)
                {
                    AbilityId = Id(ability),
                    SourceId = Id(source),
                    IsAutoAttack = ability == MeleeAbilityId,
                });
            }

            if (targets && Number(item, "hitPoints") is { } hitPoints && Number(item, "maxHitPoints") is { } maxHitPoints)
            {
                hits.Add(new PlayerHit(time, (int)target, names.Actor(source), names.Ability(ability), hitPoints, maxHitPoints) { AbilityId = Id(ability), SourceId = Id(source) });
            }
        });

        return new DamageRead(hits.ToImmutable(), damage.ToImmutable(), samples.ToDictionary(pair => pair.Key, pair => MiddleOf(pair.Value)));
    }

    // The middle of the samples, the mean of the two in the middle when there is an even number.
    private static long MiddleOf(List<long> samples)
    {
        samples.Sort();
        var middle = samples.Count / 2;
        return samples.Count % 2 == 1 ? samples[middle] : (samples[middle - 1] + samples[middle]) / 2;
    }

    private sealed record DamageRead(ImmutableArray<PlayerHit> Hits, ImmutableArray<PlayerDamage> Damage, Dictionary<int, long> MaxHealth);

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

            var killer = Number(item, "killerID") ?? Number(item, "sourceID");
            var ability = Number(item, "killingAbilityGameID") ?? Number(item, "abilityGameID");
            deaths.Add(new PlayerDeath(new LogTime(at - fightStart), (int)target, names.Actor(killer), names.Ability(ability))
            {
                AbilityId = Id(ability),
                SourceId = Id(killer),
            });
        });

        return deaths.ToImmutable();
    }

    // What the enemies cast. A cast with a cast time is a `begincast` and then, if it finishes, a `cast`; an instant one is
    // a `cast` alone. The two are matched by the copy of the enemy (`sourceInstance`) and the ability. A `begincast` with no
    // `cast` was cut short: by a player's interrupt if an `interrupt` event names it, else for a reason the Log doesn't
    // give (a stun, a death), which is not drawn as an interrupt.
    private static ImmutableArray<EnemyCast> ReadEnemyCasts(IReadOnlyList<LogFile> files, long fightStart, Names names)
    {
        var events = new List<CastEvent>();
        ForEachEvent(files, EnemyCastsFilePrefix, item =>
        {
            var type = Text(item, "type");
            if (type is not ("begincast" or "cast")
                || Number(item, "timestamp") is not { } at
                || Number(item, "sourceID") is not { } source
                || Number(item, "abilityGameID") is not { } ability
                || ability == MeleeAbilityId)
            {
                return;
            }

            var key = new CasterKey((int)source, Id(Number(item, "sourceInstance")), (int)ability);
            events.Add(new CastEvent(at, key, type == "begincast", names.Actor(Number(item, "targetID"))));
        });

        var casts = new List<EnemyCast>();
        var begun = new Dictionary<CasterKey, (long At, int Index)>();
        var latest = new Dictionary<CasterKey, List<(long At, int Index)>>();
        foreach (var item in events.OrderBy(item => item.At))
        {
            if (!item.Begins
                && begun.Remove(item.Key, out var start)
                && item.At - start.At <= LongestCastMs)
            {
                // The finished cast knows who it was on; the `begincast` names nobody.
                var finished = casts[start.Index];
                casts[start.Index] = finished with { End = new LogTime(item.At - fightStart), Target = item.Target.Length > 0 ? item.Target : finished.Target };
                continue;
            }

            if (!latest.TryGetValue(item.Key, out var list))
            {
                latest[item.Key] = list = [];
            }

            list.Add((item.At, casts.Count));
            if (item.Begins)
            {
                begun[item.Key] = (item.At, casts.Count);
            }

            casts.Add(new EnemyCast(new LogTime(item.At - fightStart), item.Key.Source, names.Actor(item.Key.Source), item.Key.Ability, names.Ability(item.Key.Ability))
            {
                ByBoss = names.IsBoss(item.Key.Source),
                Target = item.Target,
            });
        }

        // The stream also carries crowd control (`applydebuff`), which names no interrupted ability.
        ForEachEvent(files, InterruptsFilePrefix, item =>
        {
            if (Text(item, "type") != "interrupt"
                || Number(item, "timestamp") is not { } at
                || Number(item, "targetID") is not { } target
                || Number(item, "extraAbilityGameID") is not { } ability
                || !latest.TryGetValue(new CasterKey((int)target, Id(Number(item, "targetInstance")), (int)ability), out var list))
            {
                return;
            }

            // The last cast of it that had begun by then.
            var index = list.FindLastIndex(cast => cast.At <= at);
            if (index >= 0 && at - list[index].At <= LongestCastMs)
            {
                var time = new LogTime(at - fightStart);
                casts[list[index].Index] = casts[list[index].Index] with { End = time, InterruptedAt = time };
            }
        });

        return [.. casts];
    }

    // One enemy, copy and ability.
    private readonly record struct CasterKey(int Source, int Instance, int Ability);

    private readonly record struct CastEvent(long At, CasterKey Key, bool Begins, string Target);

    // An id an event may leave out, as 0.
    private static int Id(long? id) => (int)(id ?? 0);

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
    private sealed record Names(ImmutableArray<LogPlayer> Players, Dictionary<int, string> Actors, Dictionary<int, string> Abilities, HashSet<int> Enemies, HashSet<int> Bosses)
    {
        private readonly HashSet<int> _playerIds = [.. Players.Select(player => player.Id)];

        public bool IsPlayer(int id) => _playerIds.Contains(id);

        // An enemy is an NPC of the Log; a player's pets and guardians are not.
        public bool IsEnemy(int id) => Enemies.Contains(id);

        public bool IsBoss(int id) => Bosses.Contains(id);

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
