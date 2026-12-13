namespace Runwind.Core.GameData;

/// <summary>What a player's ability is for. The categories a cooldown row is made of.</summary>
public enum AbilityCategory
{
    /// <summary>A defensive that protects only its caster (a tank's included).</summary>
    Personal,

    /// <summary>A defensive cast on someone else.</summary>
    External,

    Healing,

    /// <summary>A cooldown that covers the whole party: a raid defensive.</summary>
    Raid,
}

/// <summary>What a source of game data lists of a player's ability.</summary>
/// <param name="SpellId">The id of the cast, which the Log's casts carry.</param>
/// <param name="Cooldown">How long the source says it takes to come back. Zero for none.</param>
public sealed record PlayerAbility(int SpellId, AbilityCategory Category, TimeSpan Cooldown)
{
    /// <summary>The id of the aura it leaves, which the Log's buffs carry; 0 when it is <see cref="SpellId"/>.</summary>
    public int BuffId { get; init; }
}
