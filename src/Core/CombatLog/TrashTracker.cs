using Runwind.Core.Time;

namespace Runwind.Core.CombatLog;

/// <summary>
/// Follows the hostile units the party fights outside the boss encounters, for <see cref="TrashPullRule"/>: when each was first
/// and last touched, when it died, whether an enemy summoned it and how much damage the party did to it. Lines read during
/// an encounter are the boss's and are ignored.
/// </summary>
internal sealed class TrashTracker(UnitRegistry registry)
{
    private readonly Dictionary<string, Unit> _seen = [];
    private readonly HashSet<string> _summoned = [];

    /// <summary>Notes that a hostile unit summoned <paramref name="guid"/>.</summary>
    public void Summoned(string summoner, uint summonerFlags, string guid)
    {
        if (IsHostileCreature(summoner, summonerFlags))
        {
            _summoned.Add(guid);
        }
    }

    /// <summary>
    /// A line with a source (fields 0 to 2) and a destination (fields 4 to 6): damage or a miss, in which either side may be the
    /// enemy. <paramref name="damageToEnemy"/> is what the line did, counted when the party did it to an enemy.
    /// </summary>
    public void TouchEitherWay(LogTime time, IReadOnlyList<string> fields, long damageToEnemy, bool inEncounter)
    {
        if (inEncounter || fields.Count < 7)
        {
            return;
        }

        var (source, sourceFlags, dest, destFlags) = (fields[0], Units.Flags(fields[2]), fields[4], Units.Flags(fields[6]));
        if (IsHostileCreature(source, sourceFlags) && IsParty(dest, destFlags))
        {
            Touch(time, source, fields[1]);
        }
        else if (IsHostileCreature(dest, destFlags) && IsParty(source, sourceFlags))
        {
            Touch(time, dest, fields[5]).PartyDamage += damageToEnemy;
        }
    }

    /// <summary>A line an enemy does to the party: a cast at a party member, or an aura it puts on one.</summary>
    public void TouchByEnemy(LogTime time, IReadOnlyList<string> fields, bool inEncounter)
    {
        if (!inEncounter && fields.Count >= 7 && IsHostileCreature(fields[0], Units.Flags(fields[2])) && IsParty(fields[4], Units.Flags(fields[6])))
        {
            Touch(time, fields[0], fields[1]);
        }
    }

    /// <summary>A <c>UNIT_DIED</c> line's creature, when it is one the party has fought.</summary>
    public void Died(LogTime time, IReadOnlyList<string> fields, bool inEncounter)
    {
        if (!inEncounter && fields.Count >= 8 && _seen.TryGetValue(fields[4], out var unit))
        {
            unit.Died ??= time;
        }
    }

    public IEnumerable<TrashUnit> Fought() =>
        _seen.Select(entry => new TrashUnit(registry.IdOf(entry.Key), Units.NpcId(entry.Key), entry.Value.Name, entry.Value.First, entry.Value.Last)
        {
            Died = entry.Value.Died,
            Summoned = _summoned.Contains(entry.Key),
            PartyDamage = entry.Value.PartyDamage,
        });

    private Unit Touch(LogTime time, string guid, string rawName)
    {
        if (!_seen.TryGetValue(guid, out var unit))
        {
            _seen[guid] = unit = new Unit(Units.Name(guid, rawName), time);
        }

        unit.Last = LogTime.Max(unit.Last, time);
        return unit;
    }

    private static bool IsHostileCreature(string guid, uint flags) => Units.IsCreature(guid) && Units.IsHostile(flags);

    private bool IsParty(string guid, uint flags) => Units.InParty(flags) || registry.PartyPlayerBehind(guid) is not null;

    private sealed class Unit(string name, LogTime first)
    {
        public string Name { get; } = name;

        public LogTime First { get; } = first;

        public LogTime Last { get; set; } = first;

        public LogTime? Died { get; set; }

        public long PartyDamage { get; set; }
    }
}
