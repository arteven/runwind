namespace Runwind.Core.CombatLog;

/// <summary>Tells whether a line of the combat log carries the advanced block (health, power and position of a unit). Pure.</summary>
public static class AdvancedLines
{
    /// <summary>
    /// Whether <paramref name="line"/> is a damage line with the advanced block. Only damage lines are looked at: they are the
    /// lines Runwind reads health from, so a log without advanced fields on them has no Spikes or Near-deaths whatever its header says.
    /// </summary>
    public static bool Has(CombatLogLine line) =>
        line.Event is "SPELL_DAMAGE" or "SPELL_PERIODIC_DAMAGE" or "RANGE_DAMAGE" or "SWING_DAMAGE_LANDED" or "DAMAGE_SPLIT" or "ENVIRONMENTAL_DAMAGE"
        && DamageLine.TryRead(line.Event, line.Fields, out var damage)
        && damage.Advanced is not null;
}
