using System.Collections.Immutable;
using Runwind.Core.GameData;
using Runwind.Core.Time;

namespace Runwind.Core.Replay;

/// <summary>
/// One cast of an Enemy ability in the model: what the Log says about it, the Pull it belongs to (null between
/// Pulls) and why it is dangerous, if it is.
/// </summary>
public sealed record EnemyAbilityCast(EnemyCast Cast, Pull? Pull, ImmutableArray<DangerReason> Dangers)
{
    /// <summary>What game data's catalogue of the dungeon's enemies says of the ability; null when it says nothing.</summary>
    public EnemyAbilityDetails? Details { get; init; }

    public LogTime Time => Cast.Time;

    /// <inheritdoc cref="EnemyCast.End"/>
    public LogTime? End => Cast.End;

    public int AbilityId => Cast.AbilityId;

    public string Ability => Cast.Ability;

    public string Caster => Cast.Caster;

    /// <inheritdoc cref="EnemyCast.Target"/>
    public string Target => Cast.Target;

    public bool IsInterrupted => Cast.InterruptedAt is not null;

    public bool IsDangerous => !Dangers.IsEmpty;

    /// <summary>
    /// Whether it shows without "Show all casts": everything a boss casts on a boss Pull does, and anywhere else
    /// (trash, a boss Pull's adds, between Pulls) only a Dangerous ability.
    /// </summary>
    public bool ShowsByDefault => IsDangerous || (Cast.ByBoss && Pull?.Kind == PullKind.Boss);
}
