using System.Globalization;

namespace Runwind.Core.CombatLog;

/// <summary>
/// The advanced block 12.x writes on many lines: 19 fields about one unit, the line's <see cref="Info"/> unit.
/// Which unit that is depends on the event, so a reader checks it against the unit it wants.
/// </summary>
internal readonly record struct AdvancedBlock(string Info, string Owner, long Health, long Max, int PowerType, long Power, long PowerMax)
{
    public const int Length = 19;

    public static bool TryRead(IReadOnlyList<string> fields, int at, out AdvancedBlock block)
    {
        block = default;
        if (fields.Count < at + Length
            || !long.TryParse(fields[at + 2], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var health)
            || !long.TryParse(fields[at + 3], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var max))
        {
            return false;
        }

        _ = int.TryParse(fields[at + 10], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var powerType);
        _ = long.TryParse(fields[at + 11], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var power);
        _ = long.TryParse(fields[at + 12], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var powerMax);
        block = new AdvancedBlock(fields[at], fields[at + 1], health, max, powerType, power, powerMax);
        return true;
    }
}

/// <summary>
/// A damage line read: what hit, how hard, and the target's health after it when the line has the advanced block.
/// Only the damage suffix's amount, overkill and absorbed are read.
/// </summary>
internal sealed record DamageLine(string Ability, int AbilityId, long Amount, long Overkill, long Absorbed, AdvancedBlock? Advanced)
{
    /// <summary>Where the damage suffix starts, from the advanced block's end: amount, base amount, overkill, school, resisted, blocked, absorbed.</summary>
    private const int OverkillAt = 2;
    private const int AbsorbedAt = 6;
    private const int SuffixLength = 7;

    public static bool TryRead(string name, IReadOnlyList<string> fields, out DamageLine line)
    {
        line = null!;

        string ability;
        int abilityId;
        int blockAt;
        int suffixAt;
        if (name == "ENVIRONMENTAL_DAMAGE")
        {
            // 12.1.7 writes the 19 advanced fields first and the type after them, at 27, with the amount at 28.
            blockAt = fields.Count >= 8 + AdvancedBlock.Length + 1 + SuffixLength ? 8 : -1;
            var typeAt = blockAt < 0 ? 8 : 8 + AdvancedBlock.Length;
            (ability, abilityId, suffixAt) = (fields[typeAt], 0, typeAt + 1);
        }
        else if (name == "SWING_DAMAGE_LANDED")
        {
            (ability, abilityId) = ("Melee", 1);
            blockAt = fields.Count >= 8 + AdvancedBlock.Length + SuffixLength ? 8 : -1;
            suffixAt = blockAt < 0 ? 8 : 8 + AdvancedBlock.Length;
        }
        else
        {
            if (fields.Count < 11)
            {
                return false;
            }

            (ability, abilityId) = (fields[9], KeyReader.Int(fields[8]));
            blockAt = fields.Count >= 11 + AdvancedBlock.Length + SuffixLength ? 11 : -1;
            suffixAt = blockAt < 0 ? 11 : 11 + AdvancedBlock.Length;
        }

        if (fields.Count < suffixAt + SuffixLength || !long.TryParse(fields[suffixAt], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var amount))
        {
            return false;
        }

        _ = long.TryParse(fields[suffixAt + OverkillAt], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var overkill);
        _ = long.TryParse(fields[suffixAt + AbsorbedAt], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var absorbed);

        AdvancedBlock? block = blockAt >= 0 && AdvancedBlock.TryRead(fields, blockAt, out var read) ? read : null;
        line = new DamageLine(ability, abilityId, amount, blockAt >= 0 ? overkill : -1, Math.Max(absorbed, 0), block);
        return true;
    }
}
