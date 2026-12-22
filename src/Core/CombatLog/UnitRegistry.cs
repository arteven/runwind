namespace Runwind.Core.CombatLog;

/// <summary>
/// The units one key's lines mention: which players are the party, the Log's own id for each actor, names and pet owners.
/// Creatures share one id per kind of creature, as the Replay wants it ("shared by its copies").
/// </summary>
internal sealed class UnitRegistry
{
    private readonly Dictionary<string, int> _ids = [];
    private readonly Dictionary<int, string> _names = [];
    private readonly Dictionary<int, string> _realms = [];
    private readonly Dictionary<string, string> _owners = [];
    private readonly Dictionary<string, int> _firstSeen = [];
    private readonly HashSet<string> _party = [];
    private int _next = 1;

    public string? Mine { get; private set; }

    /// <summary>The party's players, in the order they were first seen.</summary>
    public IEnumerable<string> Players => _party.OrderBy(guid => _firstSeen[guid]);

    public bool IsParty(string guid) => _party.Contains(guid);

    public string NameOf(int id) => _names.GetValueOrDefault(id, string.Empty);

    /// <summary>The realm name a player's line gave, or empty.</summary>
    public string RealmOf(int id) => _realms.GetValueOrDefault(id, string.Empty);

    /// <summary>The Log's id for a unit: its GUID's, or for a creature its kind's. 0 for no unit.</summary>
    public int IdOf(string guid)
    {
        if (Units.IsNone(guid))
        {
            return 0;
        }

        var key = Units.IsCreature(guid) ? $"npc:{Units.NpcId(guid)}" : guid;
        if (!_ids.TryGetValue(key, out var id))
        {
            id = _next++;
            _ids[key] = id;
        }

        return id;
    }

    /// <summary>Notes a unit a line names: its name, and whether it is in the party or the one whose game wrote the log.</summary>
    public void Observe(string guid, string rawName, uint flags)
    {
        if (Units.IsNone(guid))
        {
            return;
        }

        var id = IdOf(guid);
        if (!_names.ContainsKey(id))
        {
            var name = Units.Name(guid, rawName);
            if (name.Length > 0)
            {
                _names[id] = name;
                if (Units.Realm(guid, rawName) is { Length: > 0 } realm)
                {
                    _realms[id] = realm;
                }
            }
        }

        if (Units.IsPlayer(guid))
        {
            if (Units.InParty(flags))
            {
                AddToParty(guid);
            }

            if (Units.IsMine(flags))
            {
                Mine = guid;
            }
        }
    }

    public void AddToParty(string guid)
    {
        if (_party.Add(guid))
        {
            _firstSeen[guid] = _firstSeen.Count;
            IdOf(guid);
        }
    }

    /// <summary>Notes that <paramref name="owner"/> has <paramref name="pet"/> (a pet, guardian or totem).</summary>
    public void SetOwner(string pet, string owner)
    {
        if (!Units.IsNone(pet) && !Units.IsNone(owner) && pet != owner)
        {
            _owners[pet] = owner;
        }
    }

    /// <summary>The player a unit is, or belongs to, when they are in the party; null otherwise.</summary>
    public string? PartyPlayerBehind(string guid)
    {
        for (var hops = 0; hops < 4; hops++)
        {
            if (Units.IsPlayer(guid))
            {
                return IsParty(guid) ? guid : null;
            }

            if (!_owners.TryGetValue(guid, out var owner))
            {
                return null;
            }

            guid = owner;
        }

        return null;
    }
}
