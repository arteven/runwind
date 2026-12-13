namespace Runwind.Core.Settings;

/// <summary>A kind of row a Tracked player's lane expands into.</summary>
public enum LaneRowKind
{
    HealingCooldowns,
    Defensives,
    Externals,
    DamageTaken,
    DispelsAndInterrupts,
    Debuffs,
    Casts,
    Mana,

    /// <summary>A tank's row of one defensive cooldown.</summary>
    Cooldown,
}

/// <summary>Which row, as the row chooser means it: a kind, and for a cooldown row whose ability it is.</summary>
/// <param name="Ability">What tells a <see cref="LaneRowKind.Cooldown"/> row apart from the others; empty for every other kind.</param>
public sealed record LaneRow(LaneRowKind Kind, string Ability = "");
