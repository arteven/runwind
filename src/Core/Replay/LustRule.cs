using System.Collections.Immutable;
using Runwind.Core.GameData;
using Runwind.Core.Time;

namespace Runwind.Core.Replay;

/// <summary>The stretch of the Run while the party's Lust is active. It is the party's: nobody is named for it.</summary>
public sealed record LustWindow(LogTime Start, LogTime End);

/// <summary>
/// The rule that finds the Lust windows of a Run. A Lust is seen by what it leaves: game data says which debuffs
/// lock their wearer out of another, and the first of those to go on a player is the cast. Every player's that
/// follows within the window belongs to it. Pure, in <see cref="LogTime"/>.
/// </summary>
public static class LustRule
{
    /// <summary>How long a window runs from the cast.</summary>
    public static readonly TimeSpan Length = TimeSpan.FromSeconds(40);

    /// <summary>The Lust windows of the Run in time order; none without game data.</summary>
    public static ImmutableArray<LustWindow> Find(CombatEvents events, GameDataCatalog? catalog)
    {
        if (catalog is null)
        {
            return [];
        }

        var lockouts = events.DebuffApplications
            .Select(application => application.AbilityId)
            .Distinct()
            .Where(id => catalog.Spell(id) is { LocksOutLust: true })
            .ToHashSet();

        var windows = ImmutableArray.CreateBuilder<LustWindow>();
        foreach (var application in events.DebuffApplications.Where(application => lockouts.Contains(application.AbilityId)).OrderBy(application => application.Time))
        {
            if (windows.Count == 0 || application.Time >= windows[^1].End)
            {
                windows.Add(new LustWindow(application.Time, application.Time + Length));
            }
        }

        return windows.ToImmutable();
    }
}
