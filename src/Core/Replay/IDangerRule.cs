using System.Collections.Immutable;
using Runwind.Core.GameData;

namespace Runwind.Core.Replay;

/// <summary>Why an Enemy ability is dangerous in a Run. A closed set, which grows with the danger rules.</summary>
public enum DangerReason
{
    /// <summary>It dealt a killing blow in this Run.</summary>
    KillingBlow,

    /// <summary>It caused a Near-death in this Run.</summary>
    NearDeath,

    /// <summary>A BigWigs or LittleWigs module of this dungeon warns of it.</summary>
    BossMod,

    /// <summary>The Encounter Journal marks it Deadly in a boss encounter of this Run.</summary>
    JournalDeadly,

    /// <summary>The Encounter Journal marks it Important in a boss encounter of this Run.</summary>
    JournalImportant,

    /// <summary>The Encounter Journal marks it for healers in a boss encounter of this Run.</summary>
    JournalHealer,

    /// <summary>The boss timeline rates it High.</summary>
    BossTimeline,

    /// <summary>Mythic Dungeon Tools lists it among the dungeon's enemies' spells. Never enough on its own.</summary>
    Mdt,
}

/// <summary>
/// An ability a danger rule flags. <paramref name="AbilityId"/> may be a cast's id or the id its damage or debuff
/// carries: for the latter, <see cref="DangerousAbilities"/> finds the casts.
/// </summary>
public sealed record DangerFlag(int AbilityId, DangerReason Reason)
{
    /// <summary>
    /// Whether it is too weak to make an ability dangerous: it is listed among the reasons only beside a flag that isn't.
    /// For a rule whose source lists nearly everything.
    /// </summary>
    public bool OnlyCorroborates { get; init; }
}

/// <summary>What a danger rule may look at: the Log, the party's deaths and Near-deaths found in it, and game data when there is any.</summary>
public sealed record DangerContext(CombatEvents Events, ImmutableArray<PartyLane> Party, GameDataCatalog? Catalog)
{
    /// <summary>The Run's dungeon by its map id, or 0 when it isn't known.</summary>
    public int MapId { get; init; }
}

/// <summary>
/// One way an Enemy ability comes to be a Dangerous ability. Every registered rule is asked once per build, and an
/// ability is dangerous when any flags it, unless every flag it has only corroborates. Like
/// <see cref="RunModel.Build"/>, a rule is pure.
/// </summary>
public interface IDangerRule
{
    IEnumerable<DangerFlag> Flag(DangerContext context);
}

/// <summary>
/// Promotion by the Log: an ability that dealt a killing blow or caused a Near-death in this Run. The Near-deaths
/// are the model's, so a new Near-death threshold adds or removes abilities.
/// </summary>
public sealed class LogPromotionRule : IDangerRule
{
    public IEnumerable<DangerFlag> Flag(DangerContext context) => context.Party
        .SelectMany(lane => lane.Events)
        .Where(item => item.AbilityId > 0)
        .Select(item => new DangerFlag(item.AbilityId, item switch
        {
            PartyEvent.Death => DangerReason.KillingBlow,
            PartyEvent.NearDeath => DangerReason.NearDeath,
            _ => throw new InvalidOperationException($"Unhandled party event {item.GetType().Name}"),
        }));
}
