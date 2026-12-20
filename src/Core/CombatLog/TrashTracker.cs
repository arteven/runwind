using Runwind.Core.Time;

namespace Runwind.Core.CombatLog;

/// <summary>
/// Follows the hostile units the party fights outside the boss encounters, for <see cref="TrashPullRule"/>: when each was first
/// and last touched, when it died, whether an enemy summoned it and how much damage the party did to it.
/// </summary>
/// <remarks>
/// A unit first touched during a boss encounter is the boss's (or its add) and is never trash. A trash unit still being
/// touched during an encounter keeps its times, so the rule can end its Pull where the boss starts. A unit counts as
/// fought once damage has passed between it and the party, so a creature that only casts at the party from afar is no Pull.
/// </remarks>
internal sealed class TrashTracker(UnitRegistry registry)
{
    private readonly Dictionary<string, Unit> _seen = [];
    private readonly HashSet<string> _bossSide = [];
    private readonly Dictionary<string, string> _summoned = [];

    /// <summary>Notes that a hostile unit summoned <paramref name="guid"/>.</summary>
    public void Summoned(string summoner, string summonerName, uint summonerFlags, string guid)
    {
        if (Units.IsHostileNpc(summoner, summonerFlags))
        {
            _summoned[guid] = Units.Name(summoner, summonerName);
        }
    }

    /// <summary>
    /// A damage or miss line, with a source (fields 0 to 2) and a destination (fields 4 to 6), either of which may be the enemy.
    /// <paramref name="damage"/> is what a damage line did, or null for a miss.
    /// </summary>
    public void TouchEitherWay(LogTime time, IReadOnlyList<string> fields, long? damage, bool inEncounter)
    {
        if (fields.Count < 7)
        {
            return;
        }

        var (source, sourceFlags, dest, destFlags) = (fields[0], Units.Flags(fields[2]), fields[4], Units.Flags(fields[6]));
        if (Units.IsHostileNpc(source, sourceFlags) && IsParty(dest, destFlags))
        {
            Touch(time, source, fields[1], inEncounter)?.Fought(damage is not null);
        }
        else if (Units.IsHostileNpc(dest, destFlags) && IsParty(source, sourceFlags))
        {
            Touch(time, dest, fields[5], inEncounter)?.Fought(damage is not null, damage ?? 0);
        }
    }

    /// <summary>A line an enemy does to the party: a cast at a party member, or an aura it puts on one.</summary>
    public void TouchByEnemy(LogTime time, IReadOnlyList<string> fields, bool inEncounter)
    {
        if (fields.Count >= 7 && Units.IsHostileNpc(fields[0], Units.Flags(fields[2])) && IsParty(fields[4], Units.Flags(fields[6])))
        {
            Touch(time, fields[0], fields[1], inEncounter);
        }
    }

    /// <summary>A <c>UNIT_DIED</c>, <c>UNIT_DESTROYED</c> or <c>PARTY_KILL</c> line's creature, when it is one the party has fought.</summary>
    public void Died(LogTime time, IReadOnlyList<string> fields)
    {
        if (fields.Count >= 8 && _seen.TryGetValue(fields[4], out var unit))
        {
            unit.Died = unit.Died is { } first ? LogTime.Min(first, time) : time;
        }
    }

    /// <summary>The units fought outside the encounters.</summary>
    public IEnumerable<TrashUnit> Fought() =>
        _seen
            .Where(entry => entry.Value.Exchanged)
            .Select(entry => new TrashUnit(registry.IdOf(entry.Key), Units.NpcId(entry.Key), entry.Value.Name, entry.Value.First, entry.Value.Last)
            {
                Died = entry.Value.Died,
                SummonedBy = _summoned.GetValueOrDefault(entry.Key),
                PartyDamage = entry.Value.PartyDamage,
            });

    private Unit? Touch(LogTime time, string guid, string rawName, bool inEncounter)
    {
        if (_bossSide.Contains(guid))
        {
            return null;
        }

        if (!_seen.TryGetValue(guid, out var unit))
        {
            if (inEncounter)
            {
                _bossSide.Add(guid);
                return null;
            }

            _seen[guid] = unit = new Unit(Units.Name(guid, rawName), time);
        }

        unit.Last = LogTime.Max(unit.Last, time);
        return unit;
    }

    private bool IsParty(string guid, uint flags) => Units.InParty(flags) || registry.PartyPlayerBehind(guid) is not null;

    private sealed class Unit(string name, LogTime first)
    {
        public string Name { get; } = name;

        public LogTime First { get; } = first;

        public LogTime Last { get; set; } = first;

        public LogTime? Died { get; set; }

        public long PartyDamage { get; private set; }

        /// <summary>Whether damage has passed between the unit and the party.</summary>
        public bool Exchanged { get; private set; }

        public void Fought(bool damaged, long byParty = 0)
        {
            Exchanged |= damaged;
            PartyDamage += byParty;
        }
    }
}
