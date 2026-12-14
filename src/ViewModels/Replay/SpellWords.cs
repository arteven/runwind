using System.Globalization;
using Runwind.Core.GameData;

namespace Runwind.ViewModels.Replay;

/// <summary>The words for what game data says of an ability, as a mark's tooltip writes them.</summary>
internal static class SpellWords
{
    // A cast this short is one the game counts as instant.
    private static readonly TimeSpan ShortestCast = TimeSpan.FromMilliseconds(100);

    /// <summary>The line with the cast time and the cooldown, or none when the spell has neither.</summary>
    /// <param name="seenCastTime">How long the Log saw the cast bar take, said when game data gives no cast time.</param>
    public static IEnumerable<string> Facts(GameSpell? spell, bool withCastTime, TimeSpan? seenCastTime = null)
    {
        var facts = new List<string>(3);
        var castTime = spell?.CastTime >= ShortestCast ? spell.CastTime : seenCastTime;
        if (withCastTime && castTime >= ShortestCast)
        {
            facts.Add(string.Create(CultureInfo.InvariantCulture, $"Cast {castTime.Value.TotalSeconds:0.#} s"));
        }

        if (spell?.Cooldown > TimeSpan.Zero)
        {
            facts.Add($"Cooldown {Length(spell.Cooldown)}");
            if (spell.Charges > 1)
            {
                facts.Add(string.Create(CultureInfo.InvariantCulture, $"{spell.Charges} charges"));
            }
        }

        return facts.Count > 0 ? [string.Join(" · ", facts)] : [];
    }

    /// <summary>What the ability does, or null when game data doesn't say.</summary>
    public static string? Description(GameSpell? spell) => spell is { Description.Length: > 0 } ? spell.Description : null;

    /// <summary>What the debuff it leaves does: its own words, or else the ability's.</summary>
    public static string? DebuffDescription(GameSpell? spell) =>
        spell is { AuraDescription.Length: > 0 } ? spell.AuraDescription : Description(spell);

    // "30 s" and "1.5 min", as Settings writes a cooldown.
    public static string Length(TimeSpan length) => length < TimeSpan.FromMinutes(1)
        ? string.Create(CultureInfo.InvariantCulture, $"{length.TotalSeconds:0.#} s")
        : string.Create(CultureInfo.InvariantCulture, $"{length.TotalMinutes:0.##} min");
}
