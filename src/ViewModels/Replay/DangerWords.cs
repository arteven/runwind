using Runwind.Core.Replay;

namespace Runwind.ViewModels.Replay;

/// <summary>Why something is dangerous, as a tooltip says it.</summary>
internal static class DangerWords
{
    public static string Of(DangerReason reason) => reason switch
    {
        DangerReason.KillingBlow => "killing blow in this Run",
        DangerReason.NearDeath => "caused a Near-death in this Run",
        DangerReason.BossMod => "listed by BigWigs / LittleWigs",
        DangerReason.JournalDeadly => "Deadly in the Encounter Journal",
        DangerReason.JournalImportant => "Important in the Encounter Journal",
        DangerReason.JournalHealer => "flagged for healers in the Encounter Journal",
        DangerReason.BossTimeline => "High severity on the boss timeline",
        DangerReason.Mdt => "listed by Mythic Dungeon Tools",
        _ => throw new InvalidOperationException($"Unhandled danger reason {reason}"),
    };
}
