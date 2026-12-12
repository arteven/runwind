using Runwind.Core.Time;

namespace Runwind.ViewModels.Replay;

/// <summary>One tick of the time axis.</summary>
public readonly record struct AxisTick(LogTime Time, string Label);

/// <summary>Where the time axis puts its ticks. Pure.</summary>
public static class TimelineAxis
{
    // Seconds between ticks, from fine to coarse: the first one that leaves room for a label wins.
    private static readonly int[] StepsSeconds = [1, 2, 5, 10, 15, 30, 60, 120, 300, 600, 900, 1800, 3600];

    /// <summary>The least room between two ticks, in pixels, so their labels never touch.</summary>
    public const double MinTickGapPx = 84;

    /// <summary>
    /// The ticks in <paramref name="viewport"/>, on whole steps from Key start (so 0:00 is always a tick
    /// when it is in view), each labelled the way the axis reads.
    /// </summary>
    public static IReadOnlyList<AxisTick> Ticks(TimelineViewport viewport)
    {
        if (viewport.PxPerMs <= 0)
        {
            return [];
        }

        var stepMs = StepsSeconds.Select(seconds => seconds * 1000L).FirstOrDefault(step => step * viewport.PxPerMs >= MinTickGapPx, StepsSeconds[^1] * 1000L);
        var keyStart = LogTime.KeyStart.Milliseconds;
        var first = keyStart + (long)Math.Ceiling((viewport.Start.Milliseconds - keyStart) / (double)stepMs) * stepMs;

        var ticks = new List<AxisTick>();
        for (var at = first; at <= viewport.End.Milliseconds; at += stepMs)
        {
            ticks.Add(new AxisTick(new LogTime(at), ReplayTime.Axis(new LogTime(at))));
        }

        return ticks;
    }
}
