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

/// <summary>
/// The warnings the Encounter Journal puts on a section that make its spell dangerous, numbered as the game numbers them
/// (<c>JournalEncounterSection.IconFlags</c>). Its other icons (a tank's, a dispel's) are no warning.
/// </summary>
[Flags]
public enum JournalFlags
{
    None = 0,
    Healer = 4,
    Deadly = 16,
    Important = 32,
}

/// <summary>A spell the Encounter Journal warns of, and how.</summary>
public sealed record JournalSpell(int SpellId, JournalFlags Flags);

/// <summary>An enemy that casts an ability: the game's id for what it is, and its name, empty when the source has none.</summary>
public sealed record CastingNpc(int Id, string Name);

/// <summary>What a catalogue of the dungeons' enemies says of one of their abilities.</summary>
/// <param name="Flags">How what it leaves can be removed, each once, in the game's order.</param>
/// <param name="Casters">The enemies listed as casting it, each once, by name.</param>
public sealed record EnemyAbilityDetails(bool IsInterruptible, ImmutableArray<DispelType> Flags, ImmutableArray<CastingNpc> Casters)
{
    /// <summary>What several say of one ability, put together; null when none says anything.</summary>
    public static EnemyAbilityDetails? Merge(IEnumerable<EnemyAbilityDetails> said)
    {
        EnemyAbilityDetails[] all = [.. said];
        return all.Length == 0
            ? null
            : new EnemyAbilityDetails(
                all.Any(details => details.IsInterruptible),
                [.. all.SelectMany(details => details.Flags).Distinct().Order()],
                [.. all.SelectMany(details => details.Casters).Distinct().OrderBy(npc => npc.Name, StringComparer.Ordinal).ThenBy(npc => npc.Id)]);
    }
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

    /// <summary>The icon the game gives it; null when its tables name none.</summary>
    public IconName? Icon { get; init; }
}

/// <summary>What one source gives the catalog. Immutable, and safe to ask from any thread.</summary>
public abstract class GameDataPart
{
    public abstract GameDataKinds Provides { get; }

    /// <summary>What this source says about a spell, or null when it says nothing.</summary>
    public abstract GameSpell? Spell(int id);

    /// <summary>What this source says of a player ability, by the id of its cast or of its aura; null when it says nothing.</summary>
    public virtual PlayerAbility? Ability(int id) => null;

    /// <summary>The spells this source's Encounter Journal warns of in the boss encounter with this id.</summary>
    public virtual IEnumerable<JournalSpell> JournalSpells(int encounterId) => [];

    /// <summary>The spells the boss timeline rates High in some encounter, as far as this source tells.</summary>
    public virtual IEnumerable<int> BossTimelineSpells => [];

    /// <summary>
    /// The spells this source's boss mods warn of: those of the modules of the instance <paramref name="zone"/>, and of
    /// the modules of any of the boss encounters <paramref name="encounters"/>. A zone of 0 is one that isn't known.
    /// </summary>
    public virtual IEnumerable<int> BossModSpells(int zone, IReadOnlySet<int> encounters) => [];

    /// <summary>
    /// What this source's catalogue of enemies says of a spell in the dungeon with the map id <paramref name="mapId"/>, or
    /// in every dungeon when it has none with that id; null when it lists no enemy that casts it.
    /// </summary>
    public virtual EnemyAbilityDetails? EnemyAbility(int spellId, int mapId) => null;

    /// <summary>The spells this source's catalogue lists for the enemies of that dungeon, chosen as <see cref="EnemyAbility"/> does.</summary>
    public virtual IEnumerable<int> EnemySpells(int mapId) => [];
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

    /// <summary>The icon the game gives the spell, as the first source that names one says; null for none.</summary>
    public IconName? IconOf(int spellId) => _parts.Select(part => part.Spell(spellId)?.Icon).FirstOrDefault(icon => icon is not null);

    /// <summary>The player ability with this cast or aura id, as the first source that knows it says; null for none.</summary>
    public PlayerAbility? Ability(int id) => _parts.Select(part => part.Ability(id)).FirstOrDefault(ability => ability is not null);

    /// <inheritdoc cref="GameDataPart.JournalSpells"/>
    public IEnumerable<JournalSpell> JournalSpells(int encounterId) => _parts.SelectMany(part => part.JournalSpells(encounterId));

    /// <inheritdoc cref="GameDataPart.BossTimelineSpells"/>
    public IEnumerable<int> BossTimelineSpells => _parts.SelectMany(part => part.BossTimelineSpells);

    /// <inheritdoc cref="GameDataPart.BossModSpells"/>
    public IEnumerable<int> BossModSpells(int zone, IReadOnlySet<int> encounters) => _parts.SelectMany(part => part.BossModSpells(zone, encounters));

    /// <inheritdoc cref="GameDataPart.EnemyAbility"/>
    public EnemyAbilityDetails? EnemyAbility(int spellId, int mapId) =>
        _parts.Select(part => part.EnemyAbility(spellId, mapId)).FirstOrDefault(details => details is not null);

    /// <inheritdoc cref="GameDataPart.EnemySpells"/>
    public IEnumerable<int> EnemySpells(int mapId) => _parts.SelectMany(part => part.EnemySpells(mapId));

    /// <summary>
    /// How long <paramref name="ability"/> takes to come back: what the game's own tables say, which is the base cooldown or a
    /// charge's recovery, and only when they say none, what the source that listed it does.
    /// </summary>
    public TimeSpan CooldownOf(PlayerAbility ability) =>
        Spell(ability.SpellId)?.Cooldown is { } cooldown && cooldown > TimeSpan.Zero ? cooldown : ability.Cooldown;
}
