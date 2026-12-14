using Runwind.Core.GameData;

namespace Runwind.ViewModels.Replay;

/// <summary>The words for what MDT says of an Enemy ability, as a cast's tooltip writes them.</summary>
internal static class EnemyDetailWords
{
    // A spell of a whole dungeon's trash is cast by many; past this many the rest are only counted.
    private const int MostCasters = 4;

    public static IEnumerable<string> Of(EnemyAbilityDetails? details)
    {
        if (details is null)
        {
            yield break;
        }

        string[] facts =
        [
            .. details.IsInterruptible ? ["Interruptible"] : Array.Empty<string>(),
            .. details.Flags.Select(flag => flag.ToString()),
        ];
        if (facts.Length > 0)
        {
            yield return $"MDT: {string.Join(" · ", facts)}";
        }

        string[] names = [.. details.Casters.Select(npc => npc.Name).Where(name => name.Length > 0).Distinct()];
        if (names.Length > 0)
        {
            var more = names.Length > MostCasters ? $" +{names.Length - MostCasters} more" : string.Empty;
            yield return $"MDT casters: {string.Join(", ", names.Take(MostCasters))}{more}";
        }
    }
}
