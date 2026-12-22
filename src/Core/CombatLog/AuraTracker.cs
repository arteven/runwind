using System.Globalization;
using Runwind.Core.Replay;
using Runwind.Core.Time;

namespace Runwind.Core.CombatLog;

/// <summary>
/// Turns aura applications and removals on the party into intervals. An interval still open is closed by
/// <see cref="CloseAll"/> at the key's end, and a removal with no application (it went on before the key) is dropped.
/// </summary>
internal sealed class AuraTracker(UnitRegistry units)
{
    private readonly Dictionary<(string Source, string Dest, int Spell), Open> _open = [];
    private readonly List<PlayerBuff> _buffs = [];
    private readonly List<PlayerDebuff> _debuffs = [];
    private readonly List<DebuffApplication> _applications = [];

    public IReadOnlyList<PlayerBuff> Buffs => _buffs;

    public IReadOnlyList<PlayerDebuff> Debuffs => _debuffs;

    public IReadOnlyList<DebuffApplication> Applications => _applications;

    public void Read(string name, LogTime time, IReadOnlyList<string> fields)
    {
        if (fields.Count < 12)
        {
            return;
        }

        var (sourceGuid, destGuid) = (fields[0], fields[4]);
        units.Observe(sourceGuid, fields[1], Units.Flags(fields[2]));
        units.Observe(destGuid, fields[5], Units.Flags(fields[6]));
        if (!Units.IsPlayer(destGuid) || !units.IsParty(destGuid))
        {
            return;
        }

        var key = (sourceGuid, destGuid, KeyReader.Int(fields[8]));
        var debuff = fields[11] == "DEBUFF";
        switch (name)
        {
            case "SPELL_AURA_APPLIED":
                if (_open.Remove(key, out var stale))
                {
                    Close(stale, time);
                }

                _open[key] = new Open(key, fields[9], Units.Name(sourceGuid, fields[1]), debuff, time);
                if (debuff)
                {
                    _applications.Add(new DebuffApplication(time, units.IdOf(destGuid), key.Item3));
                }

                break;
            case "SPELL_AURA_APPLIED_DOSE":
                if (_open.TryGetValue(key, out var open) && fields.Count > 12 && int.TryParse(fields[12], NumberStyles.None, CultureInfo.InvariantCulture, out var stacks))
                {
                    open.Stacks = Math.Max(open.Stacks, stacks);
                }

                break;
            default:
                if (_open.Remove(key, out var closing))
                {
                    Close(closing, time);
                }

                break;
        }
    }

    public void CloseAll(LogTime end)
    {
        foreach (var open in _open.Values.ToList())
        {
            Close(open, end);
        }

        _open.Clear();
    }

    private void Close(Open open, LogTime end)
    {
        var (sourceGuid, destGuid, spell) = open.Key;
        var player = units.IdOf(destGuid);
        var behind = units.PartyPlayerBehind(sourceGuid);
        if (open.Debuff)
        {
            // A debuff a party member puts on a party member (their own mechanics) is not one the Replay shows.
            if (behind is null)
            {
                _debuffs.Add(new PlayerDebuff(open.Start, end, player, units.IdOf(sourceGuid), open.Source, spell, open.Ability) { Stacks = open.Stacks });
            }
        }
        else if (behind is not null)
        {
            _buffs.Add(new PlayerBuff(open.Start, end, player, units.IdOf(behind), spell, open.Ability));
        }
    }

    private sealed class Open((string Source, string Dest, int Spell) key, string ability, string source, bool debuff, LogTime start)
    {
        public (string Source, string Dest, int Spell) Key { get; } = key;

        public string Ability { get; } = ability;

        public string Source { get; } = source;

        public bool Debuff { get; } = debuff;

        public LogTime Start { get; } = start;

        public int Stacks { get; set; } = 1;
    }
}
