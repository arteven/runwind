using System.Collections.Immutable;
using Runwind.Core.Replay;
using Runwind.Core.Time;

namespace Runwind.Core.CombatLog;

/// <summary>
/// One hostile unit the party fought outside the boss encounters. <paramref name="Id"/> and <paramref name="GameId"/> say
/// what kind of creature it is (the Log's id, which copies share, and the game's), and <paramref name="Name"/> what it is called.
/// </summary>
/// <remarks>
/// <see cref="FirstTouched"/> is the first damage or miss either way, enemy cast at the party or aura it put on the party.
/// <see cref="LastTouched"/> is the last of those, and <see cref="Died"/> when it died, null when the Log never says.
/// <see cref="PartyDamage"/> is what the party did to it, and <see cref="Summoned"/> says an enemy summoned it.
/// </remarks>
public sealed record TrashUnit(int Id, int GameId, string Name, LogTime FirstTouched, LogTime LastTouched)
{
    public LogTime? Died { get; init; }

    public bool Summoned { get; init; }

    public long PartyDamage { get; init; }

    /// <summary>The last moment the unit is known to have been in the fight.</summary>
    internal LogTime LastActive => Died is { } died ? LogTime.Max(died, LastTouched) : LastTouched;
}

/// <summary>
/// The rule that cuts the trash of a key into Pulls, which the combat log does not mark: "new pack or half dead".
/// The hostile units fought outside the boss encounters are taken in the order they were first touched. A unit first
/// touched more than <see cref="NewPackGap"/> after the last new unit starts a new Pull, and so does any new unit once half
/// of the current Pull's units have died. Otherwise it joins the current Pull. A Pull ends where the next begins, or at its
/// last unit's death or last contact, and where a boss encounter starts at the latest. A Pull shorter than
/// <see cref="Shortest"/> joins the one before. A Pull is named after the unit that took the most party damage, not after a unit an
/// enemy summoned unless only summoned units took damage. Pure, in <see cref="LogTime"/>.
/// </summary>
public static class TrashPullRule
{
    /// <summary>How long after the last new unit a unit may first be touched and still be of the same Pull.</summary>
    public static readonly TimeSpan NewPackGap = TimeSpan.FromSeconds(15);

    /// <summary>The share of a Pull's units that has died when any new unit starts the next Pull.</summary>
    public const double DeadShare = 0.5;

    /// <summary>A Pull shorter than this joins the one before it.</summary>
    public static readonly TimeSpan Shortest = TimeSpan.FromSeconds(5);

    /// <summary>The trash Pulls in time order. <paramref name="bossStarts"/> are where the boss encounters start.</summary>
    public static ImmutableArray<CombatPull> Find(IEnumerable<TrashUnit> units, IEnumerable<LogTime> bossStarts)
    {
        var bosses = bossStarts.Order().ToList();
        var groups = Group([.. units.OrderBy(unit => unit.FirstTouched)], bosses);
        JoinShortOnes(groups, bosses);

        return
        [
            .. groups.Select((group, index) => (Group: group, End: EndOf(groups, index, bosses)))
                .Where(pull => pull.End > pull.Group[0].FirstTouched)
                .Select(pull => new CombatPull(NameOf(pull.Group), false, pull.Group[0].FirstTouched, pull.End, ActorsOf(pull.Group))),
        ];
    }

    private static List<List<TrashUnit>> Group(List<TrashUnit> ordered, List<LogTime> bosses)
    {
        var groups = new List<List<TrashUnit>>();
        var lastNew = LogTime.Zero;
        foreach (var unit in ordered)
        {
            var current = groups.Count > 0 ? groups[^1] : null;
            var starts = current is null
                || unit.FirstTouched - lastNew > NewPackGap
                || bosses.Any(boss => boss > lastNew && boss <= unit.FirstTouched)
                || current.Count(other => other.Died is { } died && died <= unit.FirstTouched) >= current.Count * DeadShare;
            if (starts)
            {
                groups.Add([unit]);
            }
            else
            {
                current!.Add(unit);
            }

            lastNew = unit.FirstTouched;
        }

        return groups;
    }

    // A Pull that lasts under Shortest, up to the start of the next, joins the one before. The first Pull has none to join.
    private static void JoinShortOnes(List<List<TrashUnit>> groups, List<LogTime> bosses)
    {
        for (var index = 1; index < groups.Count;)
        {
            var group = groups[index];
            if (EndOf(groups, index, bosses) - group[0].FirstTouched < Shortest)
            {
                groups[index - 1].AddRange(group);
                groups.RemoveAt(index);
            }
            else
            {
                index++;
            }
        }
    }

    // Where the Pull ends: at its last unit's death or contact, but not past the start of the next Pull or of a boss.
    private static LogTime EndOf(List<List<TrashUnit>> groups, int index, List<LogTime> bosses)
    {
        var start = groups[index][0].FirstTouched;
        var end = groups[index].Max(unit => unit.LastActive);
        if (index + 1 < groups.Count)
        {
            end = LogTime.Min(end, groups[index + 1][0].FirstTouched);
        }

        foreach (var boss in bosses.Where(boss => boss > start))
        {
            return LogTime.Min(end, boss);
        }

        return end;
    }

    private static string NameOf(List<TrashUnit> group)
    {
        var damaged = group.Where(unit => unit.PartyDamage > 0).ToList();
        var pool = damaged.Where(unit => !unit.Summoned).ToList() is { Count: > 0 } own ? own : damaged;
        if (pool.Count == 0)
        {
            pool = group.Where(unit => !unit.Summoned).ToList() is { Count: > 0 } unsummoned ? unsummoned : group;
        }

        return pool.MaxBy(unit => unit.PartyDamage)!.Name;
    }

    private static ImmutableArray<EnemyActor> ActorsOf(List<TrashUnit> group) =>
        [.. group.Select(unit => new EnemyActor(unit.Id, unit.GameId)).Distinct().OrderBy(actor => actor.Id)];
}
