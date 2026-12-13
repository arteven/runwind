using System.Collections.Immutable;
using Runwind.Core.GameData;
using Runwind.Core.Time;

namespace Runwind.Core.Replay;

/// <summary>
/// What a Log says happened, normalized: the same shape whichever host the Log came from, in
/// <see cref="LogTime"/>. A Log parser makes it; <see cref="RunModel.Build"/> turns it into what
/// the Replay shows. It holds the Pulls, the party's deaths, damage, casts, interrupts, dispels, buffs, debuffs and resources,
/// and the enemies' casts so far, and grows as the timeline does.
/// </summary>
/// <param name="End">The end of the Log: how long the Run's clock ran, from <c>dungeonstart</c>.</param>
/// <param name="Pulls">The combat segments the Log marks, in any order.</param>
public sealed record CombatEvents(LogTime End, ImmutableArray<CombatPull> Pulls)
{
    /// <summary>The game's id of the instance the Run was in (its map), or 0 when the Log has none.</summary>
    public int Zone { get; init; }

    /// <summary>The boss encounters the Run's Pulls are, by the game's ids.</summary>
    public IReadOnlySet<int> Encounters() => Pulls.Select(pull => pull.EncounterId).Where(id => id != 0).ToHashSet();

    /// <summary>The icon of each ability the Log names one for, by its id.</summary>
    public ImmutableDictionary<int, IconName> Icons { get; init; } = ImmutableDictionary<int, IconName>.Empty;

    /// <summary>The players the Log names, each with the Log's own id for them. Empty when the Log lists none.</summary>
    public ImmutableArray<LogPlayer> Players { get; init; } = [];

    /// <summary>The damage players took, in any order, each with the health it left them at.</summary>
    public ImmutableArray<PlayerHit> Hits { get; init; } = [];

    /// <summary>The deaths of players, in any order.</summary>
    public ImmutableArray<PlayerDeath> Deaths { get; init; } = [];

    /// <summary>All the damage enemies did to players, absorbed damage included, in any order. What Spikes are found from.</summary>
    public ImmutableArray<PlayerDamage> Damage { get; init; } = [];

    /// <summary>What the enemies cast, in the order the casts began, their plain swings left out.</summary>
    public ImmutableArray<EnemyCast> EnemyCasts { get; init; } = [];

    /// <summary>What the players themselves cast, in the order the casts began, their plain swings left out.</summary>
    public ImmutableArray<PlayerCast> PlayerCasts { get; init; } = [];

    /// <summary>What the players and their pets interrupted and dispelled, in any order.</summary>
    public ImmutableArray<InterruptOrDispel> InterruptsAndDispels { get; init; } = [];

    /// <summary>
    /// The buffs players and their pets put on players, in the order they went on: what a party member's own and
    /// others' cooldowns did, and for how long.
    /// </summary>
    public ImmutableArray<PlayerBuff> Buffs { get; init; } = [];

    /// <summary>The debuffs others put on players, in the order they went on.</summary>
    public ImmutableArray<PlayerDebuff> Debuffs { get; init; } = [];

    /// <summary>
    /// Every time a debuff went on a player, whoever put it there, in time order. A party's own debuffs are not in
    /// <see cref="Debuffs"/>; the ones a Lust leaves are found here.
    /// </summary>
    public ImmutableArray<DebuffApplication> DebuffApplications { get; init; } = [];

    /// <summary>What the Log says of players' resources when they cast, in time order.</summary>
    public ImmutableArray<ResourceReading> Resources { get; init; } = [];
}

/// <summary>
/// A player pressing an ability: <paramref name="Time"/> is when they began, which for a cast with a cast time is
/// when its bar started. <paramref name="Ability"/> is a name, empty when the Log has none.
/// </summary>
public sealed record PlayerCast(LogTime Time, int PlayerId, int AbilityId, string Ability)
{
    /// <summary>The name of who it was cast on, empty for nobody.</summary>
    public string Target { get; init; } = string.Empty;

    /// <summary>How long its cast bar ran; zero for an instant cast.</summary>
    public TimeSpan CastTime { get; init; }
}

/// <summary>Which of the two ways a player takes something off another actor.</summary>
public enum InterruptOrDispelKind
{
    /// <summary>They stopped a cast.</summary>
    Interrupt,

    /// <summary>They removed a buff or debuff.</summary>
    Dispel,
}

/// <summary>
/// An interrupt or a dispel that landed: <paramref name="Ability"/> took <paramref name="Removed"/> (the cast that was
/// stopped, or the aura) off <paramref name="From"/>. The player is who did it, or whose pet or totem did. Names are
/// empty when the Log has none.
/// </summary>
public sealed record InterruptOrDispel(LogTime Time, int PlayerId, InterruptOrDispelKind Kind, string Ability, string Removed, string From)
{
    /// <summary>The Log's id of the ability that did it, or 0 when the Log has none.</summary>
    public int AbilityId { get; init; }

    /// <summary>The Log's id of the actor it was taken off, or 0 when the Log has none.</summary>
    public int FromId { get; init; }

    /// <summary>The Log's id of what was removed, or 0 when the Log has none.</summary>
    public int RemovedId { get; init; }

    /// <summary>The name of the player's pet or totem that did it, empty when they did it themselves or the Log has none.</summary>
    public string Pet { get; init; } = string.Empty;
}

/// <summary>A debuff on a player, from when it went on to when it came off. Names are empty when the Log has none.</summary>
public sealed record PlayerDebuff(LogTime Start, LogTime End, int PlayerId, int SourceId, string Source, int AbilityId, string Ability)
{
    /// <summary>The most stacks it reached.</summary>
    public int Stacks { get; init; } = 1;
}

/// <summary>
/// A buff on a player, from when it went on to when it came off. <paramref name="SourceId"/> is the player who put it there,
/// or whose pet or totem did, and is the player's own id for one they put on themselves.
/// </summary>
public sealed record PlayerBuff(LogTime Start, LogTime End, int PlayerId, int SourceId, int AbilityId, string Ability);

/// <summary>The moment a debuff went on a player.</summary>
public sealed record DebuffApplication(LogTime Time, int PlayerId, int AbilityId);

/// <summary>
/// A player's resources at one of their casts. <paramref name="Mana"/> is how full their mana was, from 0 to 1,
/// or null when the resource they cast with then was another.
/// </summary>
public sealed record ResourceReading(LogTime Time, int PlayerId, double? Mana);

/// <summary>
/// One cast of an Enemy ability, from the moment it began. <paramref name="CasterId"/> is the Log's own id for the
/// enemy, shared by its copies; <paramref name="Caster"/> and <paramref name="Ability"/> are names, empty when the Log has none.
/// </summary>
public sealed record EnemyCast(LogTime Time, int CasterId, string Caster, int AbilityId, string Ability)
{
    /// <summary>Whether the Log marks the caster as a boss.</summary>
    public bool ByBoss { get; init; }

    /// <summary>The name of who it was cast on, empty for nobody.</summary>
    public string Target { get; init; } = string.Empty;

    /// <summary>When its cast bar stopped: it finished, or it was interrupted. Null for an instant cast, and for one the Log never sees finish.</summary>
    public LogTime? End { get; init; }

    /// <summary>When a player interrupted it, if one did.</summary>
    public LogTime? InterruptedAt { get; init; }
}

/// <summary>One enemy actor a Log lists for a Pull: the Log's own id for it, and the game's id for what it is.</summary>
public sealed record EnemyActor(int Id, int GameId);

/// <summary>A player of the Run as the Log names them. <paramref name="Id"/> is the Log's own id, which its events refer to.</summary>
public sealed record LogPlayer(int Id, string Name)
{
    /// <summary>
    /// Their usual maximum health in the Run, which it varies a little around, or 0 when the Log gives none. What a
    /// hit is measured against to say how much of a player it took.
    /// </summary>
    public long MaxHitPoints { get; init; }
}

/// <summary>
/// Damage that took health from a player. <paramref name="HitPoints"/> is what they had left after it, of
/// <paramref name="MaxHitPoints"/>. <paramref name="Source"/> and <paramref name="Ability"/> are names, empty when the Log has none.
/// </summary>
public sealed record PlayerHit(LogTime Time, int PlayerId, string Source, string Ability, long HitPoints, long MaxHitPoints)
{
    /// <summary>The Log's id of the ability, or 0 when the Log has none.</summary>
    public int AbilityId { get; init; }

    /// <summary>The Log's id of the actor that did it, or 0 when the Log has none.</summary>
    public int SourceId { get; init; }

    /// <summary>What they had left as a part of their maximum, from 0 to 1.</summary>
    public double HealthFraction => (double)HitPoints / MaxHitPoints;
}

/// <summary>
/// Damage an enemy did to a player: <paramref name="Amount"/> of it, with what their shields took, however much health they had left.
/// <paramref name="Ability"/> is a name, empty when the Log has none.
/// </summary>
public sealed record PlayerDamage(LogTime Time, int PlayerId, string Ability, long Amount)
{
    /// <inheritdoc cref="PlayerHit.AbilityId"/>
    public int AbilityId { get; init; }

    /// <inheritdoc cref="PlayerHit.SourceId"/>
    public int SourceId { get; init; }

    /// <summary>Whether it is an enemy's plain swing, which names nothing worth naming.</summary>
    public bool IsAutoAttack { get; init; }
}

/// <summary>A player's death. <paramref name="Source"/> and <paramref name="Ability"/> are what killed them, empty when the Log has none.</summary>
public sealed record PlayerDeath(LogTime Time, int PlayerId, string Source, string Ability)
{
    /// <inheritdoc cref="PlayerHit.AbilityId"/>
    public int AbilityId { get; init; }

    /// <inheritdoc cref="PlayerHit.SourceId"/>
    public int SourceId { get; init; }
}

/// <summary>
/// One combat segment as the Log marks it. <paramref name="Name"/> is the host's name for it, which may be empty.
/// <paramref name="Actors"/> are the enemies the Log lists for it, a boss's among them for a boss Pull.
/// </summary>
public sealed record CombatPull(string Name, bool IsBoss, LogTime Start, LogTime End, ImmutableArray<EnemyActor> Actors)
{
    /// <summary>The game's id of the boss encounter a boss Pull is, or 0 for trash and when the Log has none.</summary>
    public int EncounterId { get; init; }
}
