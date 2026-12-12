using System.Collections.Immutable;
using Runwind.Core.Time;

namespace Runwind.Core.Replay;

/// <summary>
/// What a Log says happened, normalized: the same shape whichever host the Log came from, in
/// <see cref="LogTime"/>. A Log parser makes it; <see cref="RunModel.Build"/> turns it into what
/// the Replay shows. It holds the Pulls, the party's deaths and damage and the enemies' casts so far, and grows as the timeline does.
/// </summary>
/// <param name="End">The end of the Log: how long the Run's clock ran, from <c>dungeonstart</c>.</param>
/// <param name="Pulls">The combat segments the Log marks, in any order.</param>
public sealed record CombatEvents(LogTime End, ImmutableArray<CombatPull> Pulls)
{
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
}

/// <summary>
/// One cast of an Enemy ability, from the moment it began. <paramref name="CasterId"/> is the Log's own id for the
/// enemy, shared by its copies; <paramref name="Caster"/> and <paramref name="Ability"/> are names, empty when the Log has none.
/// </summary>
public sealed record EnemyCast(LogTime Time, int CasterId, string Caster, int AbilityId, string Ability)
{
    /// <summary>Whether the Log marks the caster as an encounter's boss.</summary>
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
public sealed record CombatPull(string Name, bool IsBoss, LogTime Start, LogTime End, ImmutableArray<EnemyActor> Actors);
