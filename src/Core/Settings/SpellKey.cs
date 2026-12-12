namespace Runwind.Core.Settings;

/// <summary>Whose a spell is: the party's or the enemies'.</summary>
public enum SpellSide
{
    Player,
    Enemy,
}

/// <summary>
/// Which spell, as the hide list means it: the timeline tells abilities apart by name, so every id that shares one is
/// the same spell, and the party's spell is never the enemies' of the same name. A spell the Log gives no name is told
/// apart by its id.
/// </summary>
public sealed record SpellKey
{
    private SpellKey(SpellSide side, string name, int abilityId)
    {
        Side = side;
        Name = name;
        AbilityId = abilityId;
    }

    public SpellSide Side { get; }

    /// <summary>The Log's name of the ability, empty when it has none.</summary>
    public string Name { get; }

    /// <summary>The Log's id of a spell with no name; 0 for one with a name.</summary>
    public int AbilityId { get; }

    /// <summary>The name as it is written on screen.</summary>
    public string Label => Name.Length > 0 ? Name : $"Unknown ability {AbilityId}";

    public static SpellKey Of(SpellSide side, string name, int abilityId) => new(side, name, name.Length > 0 ? 0 : abilityId);
}
