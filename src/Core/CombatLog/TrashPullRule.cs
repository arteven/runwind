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
/// <see cref="PartyDamage"/> is what the party did to it, and <see cref="SummonedBy"/> names the enemy that summoned it, if one did.
/// </remarks>
public sealed record TrashUnit(int Id, int GameId, string Name, LogTime FirstTouched, LogTime LastTouched)
{
    public LogTime? Died { get; init; }

    public string? SummonedBy { get; init; }

    internal bool Summoned => SummonedBy is not null;

    public long PartyDamage { get; init; }

    /// <summary>The last moment the unit is known to have been in the fight.</summary>
    internal LogTime LastActive => Died ?? LastTouched;
}

/// <summary>
/// The rule that cuts the trash of a key into Pulls, which the combat log does not mark: "new unit or half dead".
/// The hostile units fought outside the boss encounters are taken in the order they were first touched. A unit first
/// touched more than <see cref="NewUnitGap"/> after the last new unit starts a new Pull, and so does any new unit once half
/// of the current Pull's units have died. Otherwise it joins the current Pull. A Pull ends where the next begins, or at its
/// last unit's death or last contact, and where a boss encounter starts at the latest. A Pull shorter than
/// <see cref="Shortest"/> joins the one before, unless a boss encounter starts between them. A Pull is named after the unit that took the most party damage, but not after a unit an
/// enemy summoned (a totem, a spawn): when only summoned units took damage, after the enemy that summoned the one that took most. Pure, in <see cref="LogTime"/>.
/// </summary>
public static class TrashPullRule
{
    /// <summary>How long after the last new unit a unit may first be touched and still be of the same Pull.</summary>
    public static readonly TimeSpan NewUnitGap = TimeSpan.FromSeconds(15);

    /// <summary>The share of a Pull's units that has died when any new unit starts the next Pull.</summary>
    public const double DeadShare = 0.5;

    /// <summary>A Pull shorter than this joins the one before it.</summary>
    public static readonly TimeSpan Shortest = TimeSpan.FromSeconds(5);

    /// <summary>The trash Pulls in time order. <paramref name="bossStarts"/> are where the boss encounters start.</summary>
    public static ImmutableArray<CombatPull> Find(IEnumerable<TrashUnit> units, IEnumerable<LogTime> bossStarts)
    {
        var bosses = bossStarts.Order().ToList();
        var pulls = JoinShortOnes(Group([.. units.OrderBy(unit => unit.FirstTouched)], bosses), bosses);

        return
        [
            .. pulls
                .Select(pull => pull with { End = EndAtBoss(pull, bosses) })
                .Where(pull => pull.End > pull.Start)
                .Select(pull => new CombatPull(NameOf(pull.Units), false, pull.Start, pull.End, ActorsOf(pull.Units))),
        ];
    }

    /// <summary>A group of units as one Pull: it starts at its first unit's first touch and ends at its last unit's death or last contact, or where the next Pull begins.</summary>
    private sealed record Span(LogTime Start, LogTime End, List<TrashUnit> Units);

    private static List<Span> Group(List<TrashUnit> ordered, List<LogTime> bosses)
    {
        var groups = new List<List<TrashUnit>>();
        var lastNew = LogTime.Zero;
        foreach (var unit in ordered)
        {
            var current = groups.Count > 0 ? groups[^1] : null;
            var starts = current is null
                || unit.FirstTouched - lastNew > NewUnitGap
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

        return
        [
            .. groups.Select((group, index) =>
            {
                var end = group.Max(unit => unit.LastActive);
                return new Span(group[0].FirstTouched, index + 1 < groups.Count ? LogTime.Min(end, groups[index + 1][0].FirstTouched) : end, group);
            }),
        ];
    }

    // A Pull that lasts under Shortest joins the one before it, which then runs to the later of the two ends. The first has none to join,
    // and none joins across a boss start, which would cap the one before at the boss and lose the short Pull's time. Gaps are not a limit:
    // the real keys' 15 Pulls (the spec's count) rely on a short Pull joining across one.
    private static List<Span> JoinShortOnes(List<Span> pulls, List<LogTime> bosses)
    {
        var joined = new List<Span>();
        foreach (var pull in pulls)
        {
            if (joined.Count > 0 && pull.End - pull.Start < Shortest && CanJoin(joined[^1], pull, bosses))
            {
                var before = joined[^1];
                before.Units.AddRange(pull.Units);
                joined[^1] = before with { End = LogTime.Max(before.End, pull.End) };
            }
            else
            {
                joined.Add(pull);
            }
        }

        return joined;
    }

    private static bool CanJoin(Span before, Span pull, List<LogTime> bosses) =>
        !bosses.Any(boss => boss > before.Start && boss <= pull.Start);

    // Trash still running when a boss starts ends there.
    private static LogTime EndAtBoss(Span pull, List<LogTime> bosses) =>
        bosses.Where(boss => boss > pull.Start).Select(boss => LogTime.Min(pull.End, boss)).DefaultIfEmpty(pull.End).First();

    private static string NameOf(List<TrashUnit> group)
    {
        var damaged = group.Where(unit => unit.PartyDamage > 0).ToList();
        if (damaged.Where(unit => !unit.Summoned).ToList() is { Count: > 0 } own)
        {
            return own.MaxBy(unit => unit.PartyDamage)!.Name;
        }

        if (damaged.Count > 0)
        {
            var top = damaged.MaxBy(unit => unit.PartyDamage)!;
            return top.SummonedBy is { Length: > 0 } summoner ? summoner : top.Name;
        }

        return (group.FirstOrDefault(unit => !unit.Summoned) ?? group[0]).Name;
    }

    private static ImmutableArray<EnemyActor> ActorsOf(List<TrashUnit> group) =>
        [.. group.Select(unit => new EnemyActor(unit.Id, unit.GameId)).Distinct().OrderBy(actor => actor.Id)];
}
