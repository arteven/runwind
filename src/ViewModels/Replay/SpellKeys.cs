using Runwind.Core.Replay;
using Runwind.Core.Settings;

namespace Runwind.ViewModels.Replay;

/// <summary>Which spell each mark on the timeline is of: what the hide list is asked about.</summary>
internal static class SpellKeys
{
    public static SpellKey Of(EnemyAbilityCast cast) => SpellKey.Of(SpellSide.Enemy, cast.Ability, cast.Cast.AbilityId);

    public static SpellKey Of(PlayerPress press) => SpellKey.Of(SpellSide.Player, press.Ability, press.AbilityId);

    public static SpellKey Of(ReceivedCooldown received) => SpellKey.Of(SpellSide.Player, received.Ability, received.AbilityId);

    // A party member's own debuffs never reach a lane (the Log parser leaves them out), so a debuff is an enemy's spell.
    public static SpellKey Of(LaneDebuff debuff) => SpellKey.Of(SpellSide.Enemy, debuff.Debuff.Ability, debuff.Debuff.AbilityId);
}
