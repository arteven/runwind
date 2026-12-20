using System.Collections.Immutable;
using System.Globalization;
using Runwind.Core.Replay;
using Runwind.Core.Time;

namespace Runwind.Core.CombatLog;

/// <summary>Reads the lines of one key, from its start line, into what the Replay uses. Pure: lines in, a <see cref="LocalKey"/> out.</summary>
internal sealed class KeyReader
{
    /// <summary>How long a cast bar may run, the limit for pairing a cast's start with its end.</summary>
    private static readonly TimeSpan LongestCast = TimeSpan.FromSeconds(15);

    /// <summary>How far before a death its lethal hit may be, and how far after (a line can be written just late).</summary>
    private static readonly TimeSpan KillerWindowBefore = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan KillerWindowAfter = TimeSpan.FromMilliseconds(500);

    private readonly UnitRegistry _units = new();
    private readonly AuraTracker _auras;
    private readonly TrashTracker _trash;
    private readonly DateTimeOffset _start;
    private readonly string _dungeon;
    private readonly int _instanceId;
    private readonly int _challengeMapId;
    private readonly int _level;
    private readonly ImmutableArray<int> _affixes;

    private readonly Dictionary<string, int> _specs = [];
    private readonly Dictionary<string, List<long>> _maxHealth = [];
    private readonly List<LocalZoneChange> _zoneChanges = [];

    private readonly List<PlayerHit> _hits = [];
    private readonly List<PlayerDamage> _damage = [];
    private readonly List<(LogTime Time, string Guid)> _deaths = [];
    private readonly List<Lethal> _lethal = [];
    private readonly List<PlayerCast> _playerCasts = [];
    private readonly List<ResourceReading> _resources = [];
    private readonly List<InterruptOrDispel> _removals = [];
    private readonly List<EnemyCastBuilder> _enemyCasts = [];
    private readonly Dictionary<(string Source, int Spell), (LogTime Time, EnemyCastBuilder? Cast)> _pendingCasts = [];
    private readonly List<CombatPull> _pulls = [];

    private OpenEncounter? _encounter;
    private LogTime _last = LogTime.Zero;
    private DateTimeOffset _lastWritten;
    private LocalKeyEnd? _end;
    private DateTimeOffset? _resetAt;

    public KeyReader(CombatLogLine start, string dungeon, int instanceId, int challengeMapId, int level, ImmutableArray<int> affixes)
    {
        _start = start.Time;
        _lastWritten = start.Time;
        _dungeon = dungeon;
        _instanceId = instanceId;
        _challengeMapId = challengeMapId;
        _level = level;
        _affixes = affixes;
        _auras = new AuraTracker(_units);
        _trash = new TrashTracker(_units);
    }

    /// <summary>Whether the key has ended, in the log or by a reset: lines after that are not its own.</summary>
    public bool IsClosed => _end is not null || _resetAt is not null;

    public bool IsSameKey(string dungeon, int instanceId, int level) =>
        _dungeon == dungeon && _instanceId == instanceId && _level == level;

    public void Reset(DateTimeOffset at) => _resetAt ??= at;

    public void End(LocalKeyEnd end)
    {
        Touch(end.At);
        _end = end;
    }

    /// <summary>Reads one line of the key. A line the reader has no use for is ignored.</summary>
    public void Add(CombatLogLine line)
    {
        var time = Touch(line.Time);
        var fields = line.Fields;
        switch (line.Event)
        {
            case "COMBATANT_INFO":
                ReadCombatant(fields);
                break;
            case "ZONE_CHANGE":
                if (fields.Count >= 2 && int.TryParse(fields[0], NumberStyles.None, CultureInfo.InvariantCulture, out var zone))
                {
                    _zoneChanges.Add(new LocalZoneChange(line.Time, zone, fields[1]));
                }

                break;
            case "ENCOUNTER_START":
                StartEncounter(time, fields);
                break;
            case "ENCOUNTER_END":
                EndEncounter(time, fields);
                break;
            case "SPELL_DAMAGE" or "SPELL_PERIODIC_DAMAGE" or "RANGE_DAMAGE" or "SWING_DAMAGE_LANDED" or "DAMAGE_SPLIT" or "ENVIRONMENTAL_DAMAGE":
                ReadDamage(line.Event, time, fields);
                break;
            // Not SPELL_PERIODIC_MISSED: with the damage-over-time ticks a shield took whole, the full Voidscar Arena +16 gets 19 Spikes, not the 20 every full key is specified to have.
            case "SPELL_MISSED" or "RANGE_MISSED" or "SWING_MISSED":
                ReadMissed(line.Event, time, fields);
                break;
            case "UNIT_DESTROYED" or "PARTY_KILL":
                _trash.Died(time, fields);
                break;
            case "UNIT_DIED":
                _trash.Died(time, fields);
                ReadDeath(time, fields);
                break;
            case "SPELL_CAST_START" or "SPELL_CAST_SUCCESS" or "SPELL_CAST_FAILED":
                ReadCast(line.Event, time, fields);
                break;
            case "SPELL_INTERRUPT":
                ReadInterrupt(time, fields);
                break;
            case "SPELL_DISPEL" or "SPELL_STOLEN":
                ReadDispel(time, fields);
                break;
            case "SPELL_SUMMON":
                if (fields.Count >= 8)
                {
                    _units.Observe(fields[0], fields[1], Units.Flags(fields[2]));
                    _units.SetOwner(fields[4], fields[0]);
                    _trash.Summoned(fields[0], fields[1], Units.Flags(fields[2]), fields[4]);
                }

                break;
            case "SPELL_AURA_APPLIED" or "SPELL_AURA_REMOVED" or "SPELL_AURA_APPLIED_DOSE":
                if (line.Event != "SPELL_AURA_REMOVED")
                {
                    _trash.TouchByEnemy(time, fields, _encounter is not null);
                }

                _auras.Read(line.Event, time, fields);
                break;
        }
    }

    public LocalKey Build()
    {
        var end = _end is { } finished ? Since(finished.At) : _last;
        CloseEncounter(end);
        _auras.CloseAll(end);

        var players = BuildPlayers();

        var bossStarts = _pulls.Where(pull => pull.IsBoss).Select(pull => pull.Start).ToList();
        var pulls = _pulls.Concat(TrashPullRule.Find(_trash.Fought(), bossStarts));
        var events = new CombatEvents(end, [.. pulls.OrderBy(pull => pull.Start)])
        {
            Zone = _instanceId,
            Players = players,
            Hits = [.. _hits.OrderBy(hit => hit.Time)],
            Deaths = [.. ResolveDeaths().OrderBy(death => death.Time)],
            Damage = [.. _damage.OrderBy(damage => damage.Time)],
            EnemyCasts = [.. _enemyCasts.Select(cast => cast.Build()).OrderBy(cast => cast.Time)],
            PlayerCasts = [.. _playerCasts.OrderBy(cast => cast.Time)],
            InterruptsAndDispels = [.. _removals.OrderBy(removal => removal.Time)],
            Buffs = [.. _auras.Buffs.OrderBy(buff => buff.Start)],
            Debuffs = [.. _auras.Debuffs.OrderBy(debuff => debuff.Start)],
            DebuffApplications = [.. _auras.Applications.OrderBy(application => application.Time)],
            Resources = [.. _resources.OrderBy(reading => reading.Time)],
        };

        return new LocalKey(_start, _dungeon, _instanceId, _challengeMapId, _level, _affixes, BuildCombatants(), _end, _lastWritten, events)
        {
            ZoneChanges = [.. _zoneChanges],
            ResetAt = _resetAt,
        };
    }

    private LogTime Since(DateTimeOffset time) => new((long)(time - _start).TotalMilliseconds);

    private LogTime Touch(DateTimeOffset written)
    {
        var time = Since(written);
        if (time > _last)
        {
            _last = time;
        }

        if (written > _lastWritten)
        {
            _lastWritten = written;
        }

        return time;
    }

    // ---- the party

    private void ReadCombatant(IReadOnlyList<string> fields)
    {
        if (fields.Count < 2 || !Units.IsPlayer(fields[0]))
        {
            return;
        }

        // The spec is the last bare number before the first '[': its position moves between patches.
        var spec = 0;
        for (var i = 1; i < fields.Count && !fields[i].StartsWith('['); i++)
        {
            if (int.TryParse(fields[i], NumberStyles.None, CultureInfo.InvariantCulture, out var number))
            {
                spec = number;
            }
        }

        _units.AddToParty(fields[0]);
        _specs.TryAdd(fields[0], spec);
    }

    private ImmutableArray<LogPlayer> BuildPlayers() =>
    [
        .. _units.Players
            .Select(guid => (Guid: guid, Id: _units.IdOf(guid)))
            .Where(player => _units.NameOf(player.Id).Length > 0)
            .Select(player => new LogPlayer(player.Id, _units.NameOf(player.Id)) { MaxHitPoints = Median(_maxHealth.GetValueOrDefault(player.Guid)) }),
    ];

    private ImmutableArray<LocalCombatant> BuildCombatants() =>
    [
        .. _units.Players.Where(_specs.ContainsKey).Select(guid => new LocalCombatant(
            guid, _units.NameOf(_units.IdOf(guid)), _units.RealmOf(_units.IdOf(guid)), _specs[guid], guid == _units.Mine)),
    ];

    private static long Median(List<long>? samples)
    {
        if (samples is not { Count: > 0 })
        {
            return 0;
        }

        var sorted = samples.Order().ToList();
        return sorted[sorted.Count / 2];
    }

    // ---- boss Pulls

    private void StartEncounter(LogTime time, IReadOnlyList<string> fields)
    {
        if (fields.Count < 2 || !int.TryParse(fields[0], NumberStyles.None, CultureInfo.InvariantCulture, out var id))
        {
            return;
        }

        // A start with the last attempt still open: that attempt ended where the log last spoke.
        CloseEncounter(_last);
        _encounter = new OpenEncounter(id, fields[1], time);
    }

    private void EndEncounter(LogTime time, IReadOnlyList<string> fields)
    {
        if (_encounter is { } open && fields.Count >= 1 && fields[0] == open.Id.ToString(CultureInfo.InvariantCulture))
        {
            CloseEncounter(time);
        }
    }

    private void CloseEncounter(LogTime end)
    {
        if (_encounter is not { } open)
        {
            return;
        }

        _encounter = null;
        _pulls.Add(new CombatPull(open.Name, true, open.Start, LogTime.Max(end, open.Start), [.. open.Enemies.OrderBy(enemy => enemy.Id)]) { EncounterId = open.Id });
    }

    private void TouchEncounter(string guid, uint flags)
    {
        if (_encounter is { } open && Units.IsCreature(guid) && Units.IsHostile(flags))
        {
            open.Enemies.Add(new EnemyActor(_units.IdOf(guid), Units.NpcId(guid)));
        }
    }

    // ---- hits

    private void ReadDamage(string name, LogTime time, IReadOnlyList<string> fields)
    {
        if (fields.Count < 9)
        {
            return;
        }

        var (sourceGuid, destGuid) = (fields[0], fields[4]);
        var (sourceFlags, destFlags) = (Units.Flags(fields[2]), Units.Flags(fields[6]));
        _units.Observe(sourceGuid, fields[1], sourceFlags);
        _units.Observe(destGuid, fields[5], destFlags);
        TouchEncounter(sourceGuid, sourceFlags);
        TouchEncounter(destGuid, destFlags);
        _trash.TouchEitherWay(time, fields, DamageLine.TryRead(name, fields, out var read) ? read.Amount : null, _encounter is not null);

        if (!Units.IsPlayer(destGuid) || !_units.IsParty(destGuid) || !DamageLine.TryRead(name, fields, out var line))
        {
            return;
        }

        if (line.Advanced is { } block)
        {
            _units.SetOwner(block.Info, block.Owner);
        }

        var source = Units.Name(sourceGuid, fields[1]);
        var sourceId = _units.IdOf(sourceGuid);

        // A swing's two lines are counted once, from the one that carries the target's health after the hit.
        if (line.Advanced is { } health && health.Info == destGuid)
        {
            if (health.Max > 0)
            {
                Samples(destGuid).Add(health.Max);
            }

            _hits.Add(new PlayerHit(time, _units.IdOf(destGuid), source, line.Ability, health.Health, health.Max) { AbilityId = line.AbilityId, SourceId = sourceId });
            if (line.Overkill >= 0)
            {
                _lethal.Add(new Lethal(time, destGuid, source, sourceId, line.Ability, line.AbilityId));
            }
        }

        if (IsEnemy(sourceGuid, sourceFlags))
        {
            _damage.Add(new PlayerDamage(time, _units.IdOf(destGuid), line.Ability, line.Amount + line.Absorbed) { AbilityId = line.AbilityId, SourceId = sourceId, IsAutoAttack = line.AbilityId == 1 });
        }
    }

    private void ReadMissed(string name, LogTime time, IReadOnlyList<string> fields)
    {
        if (fields.Count < 9)
        {
            return;
        }

        var (sourceGuid, destGuid) = (fields[0], fields[4]);
        var (sourceFlags, destFlags) = (Units.Flags(fields[2]), Units.Flags(fields[6]));
        _units.Observe(sourceGuid, fields[1], sourceFlags);
        _units.Observe(destGuid, fields[5], destFlags);
        TouchEncounter(sourceGuid, sourceFlags);
        TouchEncounter(destGuid, destFlags);
        _trash.TouchEitherWay(time, fields, null, _encounter is not null);

        // A hit a shield takes whole has no damage line: `SPELL_MISSED` has the type at 11 and the amount at 13, `SWING_MISSED` at 8 and 10.
        var swing = name == "SWING_MISSED";
        var (typeAt, amountAt) = swing ? (8, 10) : (11, 13);
        if (fields.Count <= amountAt
            || fields[typeAt] != "ABSORB"
            || !long.TryParse(fields[amountAt], NumberStyles.None, CultureInfo.InvariantCulture, out var amount)
            || !Units.IsPlayer(destGuid)
            || !_units.IsParty(destGuid)
            || !IsEnemy(sourceGuid, sourceFlags))
        {
            return;
        }

        var (abilityId, ability) = swing ? (1, "Melee") : (Int(fields[8]), fields[9]);
        _damage.Add(new PlayerDamage(time, _units.IdOf(destGuid), ability, amount) { AbilityId = abilityId, SourceId = _units.IdOf(sourceGuid), IsAutoAttack = abilityId == 1 });
    }

    /// <summary>Damage from an enemy, from no unit at all (the environment, a few mechanics): not from the party or another friendly unit.</summary>
    private bool IsEnemy(string sourceGuid, uint sourceFlags) =>
        Units.IsNone(sourceGuid) || (Units.IsHostile(sourceFlags) && _units.PartyPlayerBehind(sourceGuid) is null);

    private List<long> Samples(string guid)
    {
        if (!_maxHealth.TryGetValue(guid, out var samples))
        {
            _maxHealth[guid] = samples = [];
        }

        return samples;
    }

    // ---- deaths

    private void ReadDeath(LogTime time, IReadOnlyList<string> fields)
    {
        if (fields.Count < 8 || !Units.IsPlayer(fields[4]))
        {
            return;
        }

        _units.Observe(fields[4], fields[5], Units.Flags(fields[6]));

        // The last field says the player was only feigning (Feign Death). Reincarnation logs a real death: it ends in 0.
        if (!_units.IsParty(fields[4]) || fields[^1] == "1")
        {
            return;
        }

        _deaths.Add((time, fields[4]));
    }

    private IEnumerable<PlayerDeath> ResolveDeaths()
    {
        foreach (var (time, guid) in _deaths)
        {
            var killer = _lethal.LastOrDefault(hit => hit.Player == guid && hit.Time >= time - KillerWindowBefore && hit.Time <= time + KillerWindowAfter);
            yield return killer is null
                ? new PlayerDeath(time, _units.IdOf(guid), string.Empty, string.Empty)
                : new PlayerDeath(time, _units.IdOf(guid), killer.Source, killer.Ability) { AbilityId = killer.AbilityId, SourceId = killer.SourceId };
        }
    }

    // ---- casts

    private void ReadCast(string name, LogTime time, IReadOnlyList<string> fields)
    {
        if (fields.Count < 11)
        {
            return;
        }

        var (sourceGuid, sourceFlags) = (fields[0], Units.Flags(fields[2]));
        _units.Observe(sourceGuid, fields[1], sourceFlags);
        var spell = Int(fields[8]);
        var key = (sourceGuid, spell);
        (LogTime Time, EnemyCastBuilder? Cast)? pending = _pendingCasts.TryGetValue(key, out var open) && time - open.Time <= LongestCast ? open : null;

        if (name == "SPELL_CAST_FAILED")
        {
            _pendingCasts.Remove(key);
            return;
        }

        var enemy = Units.IsCreature(sourceGuid) && Units.IsHostile(sourceFlags);
        var player = Units.IsPlayer(sourceGuid) && _units.IsParty(sourceGuid);
        if (!enemy && !player)
        {
            return;
        }

        _trash.TouchByEnemy(time, fields, _encounter is not null);
        var target = Units.Name(fields[4], fields[5]);
        if (name == "SPELL_CAST_START")
        {
            _pendingCasts.Remove(key);
            EnemyCastBuilder? cast = null;
            if (enemy)
            {
                TouchEncounter(sourceGuid, sourceFlags);
                cast = new EnemyCastBuilder(time, _units.IdOf(sourceGuid), Units.Name(sourceGuid, fields[1]), spell, fields[9]);
                _enemyCasts.Add(cast);
            }

            _pendingCasts[key] = (time, cast);
            return;
        }

        _pendingCasts.Remove(key);
        if (enemy)
        {
            TouchEncounter(sourceGuid, sourceFlags);
            if (pending is { Cast: { } started })
            {
                started.Finish(time, target);
            }
            else
            {
                _enemyCasts.Add(new EnemyCastBuilder(time, _units.IdOf(sourceGuid), Units.Name(sourceGuid, fields[1]), spell, fields[9]) { Target = target });
            }

            return;
        }

        var begun = pending?.Time ?? time;
        _playerCasts.Add(new PlayerCast(begun, _units.IdOf(sourceGuid), spell, fields[9]) { Target = target, CastTime = time - begun });
        ReadPowerBlock(time, sourceGuid, fields);
    }

    /// <summary>Mana from the caster's own power block on a cast: the pool before the cost is paid.</summary>
    private void ReadPowerBlock(LogTime time, string caster, IReadOnlyList<string> fields)
    {
        if (AdvancedBlock.TryRead(fields, 11, out var block) && block.Info == caster)
        {
            _units.SetOwner(block.Info, block.Owner);
            if (block.Max > 0)
            {
                Samples(caster).Add(block.Max);
            }

            _resources.Add(new ResourceReading(time, _units.IdOf(caster), block.PowerType == 0 && block.PowerMax > 0 ? (double)block.Power / block.PowerMax : null));
        }
    }

    private void ReadInterrupt(LogTime time, IReadOnlyList<string> fields)
    {
        if (fields.Count < 13)
        {
            return;
        }

        Observe(fields);
        var (destGuid, interrupted) = (fields[4], Int(fields[11]));
        if (_pendingCasts.Remove((destGuid, interrupted), out var open) && open.Cast is { } cast)
        {
            cast.Interrupt(time);
        }

        AddRemoval(time, InterruptOrDispelKind.Interrupt, fields);
    }

    private void ReadDispel(LogTime time, IReadOnlyList<string> fields)
    {
        if (fields.Count < 13)
        {
            return;
        }

        Observe(fields);
        AddRemoval(time, InterruptOrDispelKind.Dispel, fields);
    }

    private void Observe(IReadOnlyList<string> fields)
    {
        _units.Observe(fields[0], fields[1], Units.Flags(fields[2]));
        _units.Observe(fields[4], fields[5], Units.Flags(fields[6]));
    }

    private void AddRemoval(LogTime time, InterruptOrDispelKind kind, IReadOnlyList<string> fields)
    {
        var sourceGuid = fields[0];
        if (_units.PartyPlayerBehind(sourceGuid) is not { } player)
        {
            return;
        }

        _removals.Add(new InterruptOrDispel(time, _units.IdOf(player), kind, fields[9], fields[12], Units.Name(fields[4], fields[5]))
        {
            AbilityId = Int(fields[8]),
            FromId = _units.IdOf(fields[4]),
            RemovedId = Int(fields[11]),
            Pet = sourceGuid == player ? string.Empty : Units.Name(sourceGuid, fields[1]),
        });
    }

    internal static int Int(string text) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : 0;

    private sealed record Lethal(LogTime Time, string Player, string Source, int SourceId, string Ability, int AbilityId);

    private sealed class OpenEncounter(int id, string name, LogTime start)
    {
        public int Id { get; } = id;

        public string Name { get; } = name;

        public LogTime Start { get; } = start;

        public HashSet<EnemyActor> Enemies { get; } = [];
    }
}
