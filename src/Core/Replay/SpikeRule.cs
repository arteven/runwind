using System.Collections.Immutable;
using Runwind.Core.Time;

namespace Runwind.Core.Replay;

/// <summary>
/// A stretch of the Run when the whole party took heavy damage at once. <see cref="End"/> is the end of the
/// last second of damage that made it. <see cref="TopAbilities"/> are the enemy abilities that did most of it, most first.
/// </summary>
public sealed record Spike(LogTime Start, LogTime End, ImmutableArray<string> TopAbilities);

/// <summary>A stretch of time in the Run, before a Spike has been named.</summary>
public sealed record SpikeSpan(LogTime Start, LogTime End);

/// <summary>
/// The rule that finds the Spikes of a Run: the party's damage, each player's as a part of their own health,
/// summed over a window of <see cref="Window"/>. A window is a Spike when it reaches the 95th percentile of the
/// Run's own windows (<see cref="Percentile"/>), so every Run, calm or brutal, has Spikes at its hardest moments,
/// whether its Log came from Warcraft Logs or from the player's own game. The percentile is taken over every
/// whole-second window end, from the first second with damage to <see cref="Window"/> after the last, whose sum is
/// above zero. Spikes that overlap or come within <see cref="MergeGap"/> of each other are one. Pure, in <see cref="LogTime"/>.
/// </summary>
public static class SpikeRule
{
    /// <summary>How long the sliding window is.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromSeconds(5);

    /// <summary>Which percentile of a Run's windows a Spike must reach: the 95th, so about one window in twenty that has any damage in it.</summary>
    public const double Percentile = 0.95;

    /// <summary>Spikes closer together than this, or overlapping, are one.</summary>
    public static readonly TimeSpan MergeGap = TimeSpan.FromSeconds(3);

    private const int AbilitiesNamed = 3;

    /// <summary>The Spikes of the Run in time order: detected, merged and named.</summary>
    public static ImmutableArray<Spike> Find(CombatEvents events) =>
        [.. Merge(Detect(events)).Select(span => new Spike(span.Start, span.End, TopAbilities(events.Damage, span)))];

    /// <summary>
    /// What a window of the party's damage must reach to be a Spike in this Run: the sum, over the party, of each
    /// player's damage as a percent of their own maximum health, at the <see cref="Percentile"/> of the Run's windows
    /// (the nearest rank, so always the sum of a real window). Null when the Run has no damage.
    /// </summary>
    public static double? ThresholdOf(CombatEvents events) => NearestRank(WindowSums(PerSecond(events)));

    /// <summary>
    /// Every stretch where a window of the party's damage reaches <see cref="ThresholdOf(CombatEvents)"/>, before any are merged. Damage
    /// is counted a whole second at a time, each second from Log time zero, and a stretch runs from its
    /// first second of damage to the end of its last.
    /// </summary>
    public static ImmutableArray<SpikeSpan> Detect(CombatEvents events)
    {
        var perSecond = PerSecond(events);
        var windows = WindowSums(perSecond);
        if (NearestRank(windows) is not { } threshold)
        {
            return [];
        }

        var windowSeconds = (long)Window.TotalSeconds;
        var found = ImmutableArray.CreateBuilder<SpikeSpan>();
        long? first = null;
        long last = 0;
        foreach (var (end, sum) in windows)
        {
            if (sum >= threshold)
            {
                first ??= end;
                last = end;
            }
            else if (first is { } started)
            {
                found.Add(SpanOf(perSecond, started - windowSeconds + 1, last));
                first = null;
            }
        }

        if (first is { } open)
        {
            found.Add(SpanOf(perSecond, open - windowSeconds + 1, last));
        }

        return found.ToImmutable();
    }

    /// <summary>The spans with every one that overlaps or comes within <see cref="MergeGap"/> of the one before it joined to it.</summary>
    public static ImmutableArray<SpikeSpan> Merge(IEnumerable<SpikeSpan> spans)
    {
        var merged = new List<SpikeSpan>();
        foreach (var span in spans.OrderBy(span => span.Start))
        {
            if (merged.Count > 0 && span.Start - merged[^1].End <= MergeGap)
            {
                merged[^1] = merged[^1] with { End = LogTime.Max(merged[^1].End, span.End) };
            }
            else
            {
                merged.Add(span);
            }
        }

        return [.. merged];
    }

    // Each player's damage as a part of their own health, summed by the whole second it falls in. Players whose health is not known are left out.
    private static SortedDictionary<long, double> PerSecond(CombatEvents events)
    {
        var health = events.Players.Where(player => player.MaxHitPoints > 0).ToDictionary(player => player.Id, player => player.MaxHitPoints);
        var perSecond = new SortedDictionary<long, double>();
        foreach (var hit in events.Damage)
        {
            if (hit.Time >= LogTime.Zero && health.TryGetValue(hit.PlayerId, out var max))
            {
                var second = hit.Time.Milliseconds / 1000;
                perSecond[second] = perSecond.GetValueOrDefault(second) + (100.0 * hit.Amount / max);
            }
        }

        return perSecond;
    }

    // The sum of the window ending at each whole second, from the first second with damage to one window after the last, in time order.
    private static List<(long End, double Sum)> WindowSums(SortedDictionary<long, double> perSecond)
    {
        var windows = new List<(long End, double Sum)>();
        if (perSecond.Count == 0)
        {
            return windows;
        }

        var windowSeconds = (long)Window.TotalSeconds;
        for (var end = perSecond.Keys.First(); end <= perSecond.Keys.Last() + windowSeconds; end++)
        {
            var sum = 0.0;
            for (var second = end - windowSeconds + 1; second <= end; second++)
            {
                sum += perSecond.GetValueOrDefault(second);
            }

            windows.Add((end, sum));
        }

        return windows;
    }

    // The nearest-rank percentile of the windows that have damage in them.
    private static double? NearestRank(List<(long End, double Sum)> windows)
    {
        var sums = windows.Select(window => window.Sum).Where(sum => sum > 0).Order().ToList();
        return sums.Count == 0 ? null : sums[(int)Math.Ceiling(Percentile * sums.Count) - 1];
    }

    // The seconds with damage in them, from the first second a stretch's windows reach to the last.
    private static SpikeSpan SpanOf(SortedDictionary<long, double> perSecond, long from, long to)
    {
        var active = perSecond.Keys.Where(second => second >= from && second <= to).ToList();
        return new SpikeSpan(new LogTime(active[0] * 1000), new LogTime((active[^1] + 1) * 1000));
    }

    // What did the most damage in the span, auto attacks last: they are named only when nothing else is.
    private static ImmutableArray<string> TopAbilities(ImmutableArray<PlayerDamage> damage, SpikeSpan span)
    {
        var byAbility = damage
            .Where(hit => hit.Time >= span.Start && hit.Time < span.End && hit.Ability.Length > 0)
            .GroupBy(hit => hit.Ability)
            .Select(group => (Name: group.Key, Total: group.Sum(hit => hit.Amount), Auto: group.All(hit => hit.IsAutoAttack)))
            .OrderByDescending(ability => ability.Total)
            .ThenBy(ability => ability.Name, StringComparer.Ordinal)
            .ToList();

        var named = byAbility.Where(ability => !ability.Auto).ToList();
        return [.. (named.Count > 0 ? named : byAbility).Take(AbilitiesNamed).Select(ability => ability.Name)];
    }
}
