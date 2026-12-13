using System.Collections.Immutable;
using Runwind.Core.Runs;
using Runwind.Core.Time;

namespace Runwind.Core.Replay;

/// <summary>Why the Log can say nothing about a party member, if it can't.</summary>
public enum LaneGap
{
    /// <summary>The Log names them.</summary>
    None,

    /// <summary>The Log names players, but none by this name.</summary>
    NotInLog,

    /// <summary>The Log's saved responses name no players at all.</summary>
    NoPlayerNames,
}

/// <summary>
/// One party member's lane of the model: who they are, and what the Log shows for them: deaths and Near-deaths,
/// what they pressed, the debuffs on them, the damage they took and their mana, each in time order. With a <see cref="Gap"/>, an empty
/// lane means "unknown", not "nothing happened".
/// </summary>
public sealed record PartyLane(RosterMember Member, LaneGap Gap, IReadOnlyList<PartyEvent> Events)
{
    /// <summary>What they pressed, with presses of one ability close together made one. Each is here once.</summary>
    public ImmutableArray<PlayerPress> Presses { get; init; } = [];

    /// <summary>
    /// The externals and raid cooldowns of others that went on them, which game data lists and which take at least the cooldown
    /// threshold to come back: the caster's own lane has the presses, as given.
    /// </summary>
    public ImmutableArray<ReceivedCooldown> Received { get; init; } = [];

    /// <summary>Every debuff others put on them, whether or not it shows.</summary>
    public ImmutableArray<LaneDebuff> Debuffs { get; init; } = [];

    /// <summary>The damage enemies did to them, absorbed damage included, in time order.</summary>
    public ImmutableArray<PlayerDamage> Damage { get; init; } = [];

    /// <summary>Their mana at each of their casts; empty for a player who doesn't use mana.</summary>
    public ImmutableArray<ManaPoint> Mana { get; init; } = [];
}

/// <summary>
/// A moment on a party member's lane that matters most: a death or a Near-death. However far the
/// timeline is zoomed out, neither is merged with another mark or left out of the drawing.
/// <see cref="Source"/> and <see cref="Ability"/> say what did the damage, and are empty when the Log doesn't know.
/// </summary>
public abstract record PartyEvent
{
    private PartyEvent(string player, LogTime time, string source, string ability)
    {
        Player = player;
        Time = time;
        Source = source;
        Ability = ability;
    }

    /// <summary>The roster name of the player it happened to.</summary>
    public string Player { get; }

    public LogTime Time { get; }

    public string Source { get; }

    public string Ability { get; }

    /// <summary>The Log's id of the ability, or 0 when the Log has none.</summary>
    public int AbilityId { get; init; }

    /// <summary>The player died.</summary>
    public sealed record Death(string Player, LogTime Time, string Source, string Ability) : PartyEvent(Player, Time, Source, Ability);

    /// <summary>
    /// The player's health fell to <paramref name="HealthPercent"/> of their maximum, at or under the
    /// threshold the model was built with, and they did not die of it. It is the lowest point of its low stretch:
    /// no damage around it, at or under its own health, went lower.
    /// </summary>
    public sealed record NearDeath(string Player, LogTime Time, string Source, string Ability, double HealthPercent) : PartyEvent(Player, Time, Source, Ability);
}
