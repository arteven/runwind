using System.Collections.Immutable;
using System.Text.Json;
using Runwind.Core.GameData;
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

    /// <inheritdoc cref="DamageTakenFilePrefix"/>
    public const string PlayerCastsFilePrefix = "events-player-casts-";

    /// <inheritdoc cref="DamageTakenFilePrefix"/>
    public const string DispelsFilePrefix = "events-dispels-";

    /// <inheritdoc cref="DamageTakenFilePrefix"/>
    public const string DebuffsFilePrefix = "events-debuffs-";

    /// <inheritdoc cref="DamageTakenFilePrefix"/>
    public const string BuffsFilePrefix = "events-buffs-";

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

                    var encounter = Id(Number(pull, "encounterID"));
                    pulls.Add(new CombatPull(
                        Text(pull, "name") ?? string.Empty,
                        encounter != 0,
                        new LogTime(pullStart - start),
                        new LogTime(pullEnd - start),
                        Actors(pull))
                    {
                        EncounterId = encounter,
                    });
                }
            }

            var names = ReadNames(files);
            var taken = ReadDamageTaken(files, start, names);
            var pressed = ReadPlayerCasts(files, start, names);
            var events = new CombatEvents(new LogTime(end - start), pulls.ToImmutable())
            {
                Zone = TryGet(fight, out var zone, "gameZone") ? Id(Number(zone, "id")) : 0,
                Icons = names.Icons,
                Players = [.. names.Players.Select(player => taken.MaxHealth.TryGetValue(player.Id, out var health) ? player with { MaxHitPoints = health } : player)],
                Hits = taken.Hits,
                Damage = taken.Damage,
                Deaths = ReadDeaths(files, start, names),
                EnemyCasts = ReadEnemyCasts(files, start, names),
                PlayerCasts = pressed.Casts,
                Resources = pressed.Resources,
                InterruptsAndDispels = ReadInterruptsAndDispels(files, start, names),
                Buffs = ReadBuffs(files, start, end, names),
                Debuffs = ReadDebuffs(files, start, end, names),
                DebuffApplications = ReadDebuffApplications(files, start, names),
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
        var owners = new Dictionary<int, int>();
        if (files.FirstOrDefault(file => file.Name == AbilitiesFileName) is not { } file)
        {
            return new Names(players.ToImmutable(), actors, abilities, enemies, bosses, owners);
        }

        var icons = ImmutableDictionary.CreateBuilder<int, IconName>();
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
                if (Number(actor, "petOwner") is { } owner)
                {
                    owners[(int)id] = (int)owner;
                }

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
                if (Number(ability, "gameID") is not { } id)
                {
                    continue;
                }

                if (Text(ability, "name") is { } name)
                {
                    abilities[(int)id] = name;
                }

                if (IconName.Of(Text(ability, "icon")) is { } icon)
                {
                    icons[(int)id] = icon;
                }
            }
        }

        return new Names(players.ToImmutable(), actors, abilities, enemies, bosses, owners) { Icons = icons.ToImmutable() };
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

    // What the players themselves cast, paired like the enemies' casts: a `begincast` dates the `cast` that finishes it,
    // and one that never finishes was no press that did anything. A `fake` cast is the host's second record of a press
    // under another id. Pets' and totems' casts are not the player's presses. A `cast` also says what the player's
    // resources were (`classResources`, type 0 is mana).
    private static PressedRead ReadPlayerCasts(IReadOnlyList<LogFile> files, long fightStart, Names names)
    {
        var events = new List<(long At, CasterKey Key, bool Begins, string Target)>();
        var resources = new List<ResourceReading>();
        ForEachEvent(files, PlayerCastsFilePrefix, item =>
        {
            var type = Text(item, "type");
            if (type is not ("begincast" or "cast")
                || Number(item, "timestamp") is not { } at
                || Number(item, "sourceID") is not { } source
                || !names.IsPlayer((int)source))
            {
                return;
            }

            // Whose resources the event carries: 1 the source's.
            if (Number(item, "resourceActor") != 2 && TryGet(item, out var held, "classResources") && held.ValueKind == JsonValueKind.Array)
            {
                resources.Add(new ResourceReading(new LogTime(at - fightStart), (int)source, ManaOf(held)));
            }

            if (Number(item, "abilityGameID") is not { } ability || ability == MeleeAbilityId || IsTrue(item, "fake"))
            {
                return;
            }

            var target = names.Actor(Number(item, "targetID"));
            events.Add((at, new CasterKey((int)source, 0, (int)ability), type == "begincast", target));
        });

        var casts = new List<PlayerCast>();
        var begun = new Dictionary<CasterKey, long>();
        foreach (var item in events.OrderBy(item => item.At))
        {
            if (item.Begins)
            {
                begun[item.Key] = item.At;
                continue;
            }

            var at = begun.Remove(item.Key, out var start) && item.At - start <= LongestCastMs ? start : item.At;
            casts.Add(new PlayerCast(new LogTime(at - fightStart), item.Key.Source, item.Key.Ability, names.Ability(item.Key.Ability))
            {
                Target = item.Target,
                CastTime = TimeSpan.FromMilliseconds(item.At - at),
            });
        }

        return new PressedRead([.. casts.OrderBy(cast => cast.Time)], [.. resources.OrderBy(reading => reading.Time)]);
    }

    private sealed record PressedRead(ImmutableArray<PlayerCast> Casts, ImmutableArray<ResourceReading> Resources);

    // How full the mana among a player's resources is, or null when mana is not among them.
    private static double? ManaOf(JsonElement resources)
    {
        foreach (var resource in resources.EnumerateArray())
        {
            if (Number(resource, "type") == 0 && Number(resource, "amount") is { } amount && Number(resource, "max") is { } max and > 0)
            {
                return Math.Clamp((double)amount / max, 0, 1);
            }
        }

        return null;
    }

    // The interrupts and dispels that landed, by a player or a pet or totem of theirs. The interrupt stream also
    // carries crowd control (`applydebuff`), which stops no named cast.
    private static ImmutableArray<InterruptOrDispel> ReadInterruptsAndDispels(IReadOnlyList<LogFile> files, long fightStart, Names names)
    {
        var done = ImmutableArray.CreateBuilder<InterruptOrDispel>();
        void Read(string prefix, string type, InterruptOrDispelKind kind) => ForEachEvent(files, prefix, item =>
        {
            if (Text(item, "type") != type
                || Number(item, "timestamp") is not { } at
                || Number(item, "sourceID") is not { } source
                || names.PlayerBehind((int)source) is not { } player)
            {
                return;
            }

            var ability = Number(item, "abilityGameID");
            var removed = Number(item, "extraAbilityGameID");
            var from = Number(item, "targetID");
            done.Add(new InterruptOrDispel(new LogTime(at - fightStart), player, kind, names.Ability(ability), names.Ability(removed), names.Actor(from))
            {
                AbilityId = Id(ability),
                FromId = Id(from),
                RemovedId = Id(removed),
                Pet = names.IsPlayer((int)source) ? string.Empty : names.Actor(source),
            });
        });

        Read(InterruptsFilePrefix, "interrupt", InterruptOrDispelKind.Interrupt);
        Read(DispelsFilePrefix, "dispel", InterruptOrDispelKind.Dispel);
        return done.ToImmutable();
    }

    // The debuffs on players that no player or pet put there, each from when it went on (`applydebuff`, or a first
    // `applydebuffstack`) to when it came off (`removedebuff`), or to the end of the fight. A refresh changes nothing.
    private static ImmutableArray<PlayerDebuff> ReadDebuffs(IReadOnlyList<LogFile> files, long fightStart, long fightEnd, Names names)
    {
        var events = new List<(long At, string Type, DebuffKey Key, int Stacks)>();
        ForEachEvent(files, DebuffsFilePrefix, item =>
        {
            var type = Text(item, "type");
            if (type is not ("applydebuff" or "applydebuffstack" or "removedebuff")
                || Number(item, "timestamp") is not { } at
                || Number(item, "targetID") is not { } target
                || !names.IsPlayer((int)target)
                || Number(item, "abilityGameID") is not { } ability)
            {
                return;
            }

            var source = Id(Number(item, "sourceID"));
            if (names.PlayerBehind(source) is not null)
            {
                return;
            }

            var key = new DebuffKey((int)target, source, Id(Number(item, "sourceInstance")), (int)ability);
            events.Add((at, type, key, Id(Number(item, "stack"))));
        });

        var debuffs = new List<PlayerDebuff>();
        var on = new Dictionary<DebuffKey, (long At, int Stacks)>();
        void Close(DebuffKey key, (long At, int Stacks) since, long at) => debuffs.Add(
            new PlayerDebuff(new LogTime(since.At - fightStart), new LogTime(at - fightStart), key.Target, key.Source, names.Actor(key.Source), key.Ability, names.Ability(key.Ability))
            {
                Stacks = since.Stacks,
            });

        foreach (var item in events.OrderBy(item => item.At))
        {
            if (item.Type == "removedebuff")
            {
                if (on.Remove(item.Key, out var since))
                {
                    Close(item.Key, since, item.At);
                }

                continue;
            }

            var stacks = Math.Max(item.Stacks, 1);
            on[item.Key] = on.TryGetValue(item.Key, out var held) ? (held.At, Math.Max(held.Stacks, stacks)) : (item.At, stacks);
        }

        foreach (var (key, since) in on)
        {
            Close(key, since, fightEnd);
        }

        return [.. debuffs.OrderBy(debuff => debuff.Start).ThenBy(debuff => debuff.AbilityId)];
    }

    // The buffs on players that a player or one of their pets or totems put there, each from when it went on
    // (`applybuff`) to when it came off (`removebuff`), or to the end of the fight. A refresh or a stack changes nothing.
    // What other actors put on the party (a dungeon's own buffs) says nothing of the party's cooldowns.
    private static ImmutableArray<PlayerBuff> ReadBuffs(IReadOnlyList<LogFile> files, long fightStart, long fightEnd, Names names)
    {
        var events = new List<(long At, bool Applies, BuffKey Key)>();
        ForEachEvent(files, BuffsFilePrefix, item =>
        {
            var type = Text(item, "type");
            if (type is not ("applybuff" or "removebuff")
                || Number(item, "timestamp") is not { } at
                || Number(item, "targetID") is not { } target
                || !names.IsPlayer((int)target)
                || Number(item, "abilityGameID") is not { } ability
                || names.PlayerBehind(Id(Number(item, "sourceID"))) is not { } source)
            {
                return;
            }

            events.Add((at, type == "applybuff", new BuffKey((int)target, source, (int)ability)));
        });

        var buffs = new List<PlayerBuff>();
        var on = new Dictionary<BuffKey, long>();
        void Close(BuffKey key, long since, long at) => buffs.Add(
            new PlayerBuff(new LogTime(since - fightStart), new LogTime(at - fightStart), key.Target, key.Source, key.Ability, names.Ability(key.Ability)));

        foreach (var item in events.OrderBy(item => item.At))
        {
            if (!item.Applies)
            {
                if (on.Remove(item.Key, out var since))
                {
                    Close(item.Key, since, item.At);
                }

                continue;
            }

            on.TryAdd(item.Key, item.At);
        }

        foreach (var (key, since) in on)
        {
            Close(key, since, fightEnd);
        }

        return [.. buffs.OrderBy(buff => buff.Start).ThenBy(buff => buff.AbilityId)];
    }

    // Each `applydebuff` on a player, whatever put it there.
    private static ImmutableArray<DebuffApplication> ReadDebuffApplications(IReadOnlyList<LogFile> files, long fightStart, Names names)
    {
        var applications = new List<DebuffApplication>();
        ForEachEvent(files, DebuffsFilePrefix, item =>
        {
            if (Text(item, "type") == "applydebuff"
                && Number(item, "timestamp") is { } at
                && Number(item, "targetID") is { } target
                && names.IsPlayer((int)target)
                && Number(item, "abilityGameID") is { } ability)
            {
                applications.Add(new DebuffApplication(new LogTime(at - fightStart), (int)target, (int)ability));
            }
        });

        return [.. applications.OrderBy(application => application.Time)];
    }

    private readonly record struct BuffKey(int Target, int Source, int Ability);

    private readonly record struct DebuffKey(int Target, int Source, int Instance, int Ability);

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
    private sealed record Names(ImmutableArray<LogPlayer> Players, Dictionary<int, string> Actors, Dictionary<int, string> Abilities, HashSet<int> Enemies, HashSet<int> Bosses, Dictionary<int, int> Owners)
    {
        private readonly HashSet<int> _playerIds = [.. Players.Select(player => player.Id)];

        public ImmutableDictionary<int, IconName> Icons { get; init; } = ImmutableDictionary<int, IconName>.Empty;

        public bool IsPlayer(int id) => _playerIds.Contains(id);

        // The player an actor is, or whose pet or totem it is; null for anyone else.
        public int? PlayerBehind(int id) =>
            IsPlayer(id) ? id : Owners.TryGetValue(id, out var owner) && IsPlayer(owner) ? owner : null;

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

    private static bool IsTrue(JsonElement element, string name) =>
        TryGet(element, out var found, name) && found.ValueKind == JsonValueKind.True;

    private static long? Number(JsonElement element, string name) =>
        TryGet(element, out var found, name) && found.ValueKind == JsonValueKind.Number && found.TryGetDouble(out var number) ? (long)number : null;
}
