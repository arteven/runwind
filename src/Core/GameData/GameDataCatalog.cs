using System.Collections.Immutable;

namespace Runwind.Core.GameData;

/// <summary>What a part of the catalog can tell, beyond facts about single spells.</summary>
[Flags]
public enum GameDataKinds
{
    None = 0,

    /// <summary>Which debuffs can be dispelled.</summary>
    DispelTypes = 1,

    /// <summary>Which abilities are healing, personal and external cooldowns.</summary>
    CooldownCategories = 2,

    /// <summary>Which Enemy abilities are dangerous.</summary>
    DangerFlags = 4,
}

/// <summary>How an aura can be removed, numbered as the game numbers it (<c>SpellDispelType</c>).</summary>
public enum DispelType
{
    None = 0,
    Magic = 1,
    Curse = 2,
    Disease = 3,
    Poison = 4,
    Enrage = 9,
    Bleed = 11,
}

/// <summary>What game data says about one spell.</summary>
/// <param name="Name">Empty when it has none.</param>
/// <param name="Description">What it does, its values filled in; empty when it has none.</param>
/// <param name="AuraDescription">What the buff or debuff it leaves does; empty when it has none.</param>
/// <param name="Cooldown">The base cooldown, or for a spell with charges how long one takes to return. Zero for none.</param>
/// <param name="Charges">How many charges it has; 0 or 1 when it isn't told apart from a cooldown.</param>
/// <param name="CastTime">The base cast time. Zero for an instant.</param>
public sealed record GameSpell(
    string Name,
    string Description,
    string AuraDescription,
    TimeSpan Cooldown,
    int Charges,
    TimeSpan CastTime,
    DispelType Dispel)
{
    /// <summary>
    /// Whether it is the debuff a Lust leaves (Sated, Exhaustion and their like), which keeps its wearer from
    /// gaining from another.
    /// </summary>
    public bool LocksOutLust { get; init; }
}

/// <summary>What one source gives the catalog. Immutable, and safe to ask from any thread.</summary>
public abstract class GameDataPart
{
    public abstract GameDataKinds Provides { get; }

    /// <summary>What this source says about a spell, or null when it says nothing.</summary>
    public abstract GameSpell? Spell(int id);

    /// <summary>What this source says of a player ability, by the id of its cast or of its aura; null when it says nothing.</summary>
    public virtual PlayerAbility? Ability(int id) => null;
}

/// <summary>
/// The game data Runwind downloads, built from whatever sources are available. Immutable: a finished
/// download makes a new catalog.
/// </summary>
public sealed class GameDataCatalog(IEnumerable<GameDataPart> parts)
{
    private readonly ImmutableArray<GameDataPart> _parts = [.. parts];

    public GameDataKinds Provides => _parts.Aggregate(GameDataKinds.None, (kinds, part) => kinds | part.Provides);

    /// <summary>The spell, as the first source that knows it says.</summary>
    public GameSpell? Spell(int id) => _parts.Select(part => part.Spell(id)).FirstOrDefault(spell => spell is not null);

    /// <summary>The player ability with this cast or aura id, as the first source that knows it says; null for none.</summary>
    public PlayerAbility? Ability(int id) => _parts.Select(part => part.Ability(id)).FirstOrDefault(ability => ability is not null);

    /// <summary>
    /// How long <paramref name="ability"/> takes to come back: what the game's own tables say, which is the base cooldown or a
    /// charge's recovery, and only when they say none, what the source that listed it does.
    /// </summary>
    public TimeSpan CooldownOf(PlayerAbility ability) =>
        Spell(ability.SpellId)?.Cooldown is { } cooldown && cooldown > TimeSpan.Zero ? cooldown : ability.Cooldown;
}
