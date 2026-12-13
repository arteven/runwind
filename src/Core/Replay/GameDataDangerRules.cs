using Runwind.Core.GameData;

namespace Runwind.Core.Replay;

/// <summary>
/// The boss mods' warnings: what a BigWigs or LittleWigs module of the Run's dungeon, or of one of its boss encounters,
/// lists among its options or its debuffs.
/// </summary>
public sealed class BossModDangerRule : IDangerRule
{
    public IEnumerable<DangerFlag> Flag(DangerContext context) =>
        context.Catalog?.BossModSpells(context.Events.Zone, context.Events.Encounters()).Select(id => new DangerFlag(id, DangerReason.BossMod)) ?? [];
}

/// <summary>The game's own Encounter Journal: what it marks Deadly, Important or for healers in a boss encounter of the Run.</summary>
public sealed class EncounterJournalDangerRule : IDangerRule
{
    private static readonly (JournalFlags Flag, DangerReason Reason)[] Reasons =
    [
        (JournalFlags.Deadly, DangerReason.JournalDeadly),
        (JournalFlags.Important, DangerReason.JournalImportant),
        (JournalFlags.Healer, DangerReason.JournalHealer),
    ];

    public IEnumerable<DangerFlag> Flag(DangerContext context) => context.Catalog is not { } catalog
        ? []
        : context.Events.Encounters()
            .SelectMany(catalog.JournalSpells)
            .SelectMany(spell => Reasons
                .Where(reason => spell.Flags.HasFlag(reason.Flag))
                .Select(reason => new DangerFlag(spell.SpellId, reason.Reason)));
}

/// <summary>
/// The game's boss timeline: what it rates High. Only rows tied to an encounter count, matched by spell id: the others name
/// spells by ids the Log doesn't record.
/// </summary>
public sealed class BossTimelineDangerRule : IDangerRule
{
    public IEnumerable<DangerFlag> Flag(DangerContext context) =>
        context.Catalog?.BossTimelineSpells.Select(id => new DangerFlag(id, DangerReason.BossTimeline)) ?? [];
}

/// <summary>
/// Mythic Dungeon Tools' catalogue: every spell it lists for the enemies of the Run's dungeon. It lists nearly everything,
/// so its flag only corroborates: it counts beside another rule's.
/// </summary>
public sealed class MdtDangerRule : IDangerRule
{
    public IEnumerable<DangerFlag> Flag(DangerContext context) =>
        context.Catalog?.EnemySpells(context.MapId).Select(id => new DangerFlag(id, DangerReason.Mdt) { OnlyCorroborates = true }) ?? [];
}
