namespace Runwind.Core.GameData;

/// <summary>
/// What a player's ability is for. The first four are the ones a cooldown can be (see <see cref="AbilityCategories"/>);
/// the rest only say which kind of cast a press is. New ones go at the end: the cached copies write their numbers.
/// </summary>
public enum AbilityCategory
{
    /// <summary>A defensive that protects only its caster (a tank's included).</summary>
    Personal,

    /// <summary>A defensive cast on someone else.</summary>
    External,

    Healing,

    /// <summary>A cooldown that covers the whole party: a raid defensive.</summary>
    Raid,

    Dispel,

    Interrupt,

    /// <summary>Crowd control, movement and everything else that is none of the others.</summary>
    Utility,

    Offensive,
}

/// <summary>Which categories are which.</summary>
public static class AbilityCategories
{
    /// <summary>Whether an ability of this category can be a cooldown mark: a defensive, external, healing or raid one.</summary>
    public static bool CanBeCooldown(this AbilityCategory category) =>
        category is AbilityCategory.Personal or AbilityCategory.External or AbilityCategory.Healing or AbilityCategory.Raid;
}

/// <summary>What a source of game data lists of a player's ability.</summary>
/// <param name="SpellId">The id of the cast, which the Log's casts carry.</param>
/// <param name="Cooldown">How long the source says it takes to come back. Zero for none.</param>
public sealed record PlayerAbility(int SpellId, AbilityCategory Category, TimeSpan Cooldown)
{
    /// <summary>The id of the aura it leaves, which the Log's buffs carry; 0 when it is <see cref="SpellId"/>.</summary>
    public int BuffId { get; init; }
}
