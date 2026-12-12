using Runwind.Core.Time;

namespace Runwind.ViewModels.Replay;

/// <summary>One tick of the time axis.</summary>
public readonly record struct AxisTick(LogTime Time, string Label);

/// <summary>Where the time axis puts its ticks. Pure.</summary>
public static class TimelineAxis
{
    // Milliseconds between ticks, from fine to coarse: the first one that leaves room for a label wins.
    private static readonly long[] StepsMs = [500, 1000, 2000, 5000, 10_000, 15_000, 30_000, 60_000, 120_000, 300_000];

    // One frame of 60 fps video.
    private const double FrameMs = 1000.0 / 60;

    /// <summary>The least room between two frame ticks, in pixels: closer than this they are a smear, and aren't drawn.</summary>
    public const double MinFrameGapPx = 3;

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

        var stepMs = StepsMs.FirstOrDefault(step => step * viewport.PxPerMs >= MinTickGapPx, StepsMs[^1]);
        var tenths = stepMs < 1000 || ShowsTenths(viewport.Span);
        var keyStart = LogTime.KeyStart.Milliseconds;
        var first = keyStart + (long)Math.Ceiling((viewport.Start.Milliseconds - keyStart) / (double)stepMs) * stepMs;

        var ticks = new List<AxisTick>();
        for (var at = first; at <= viewport.End.Milliseconds; at += stepMs)
        {
            var time = new LogTime(at);
            ticks.Add(new AxisTick(time, tenths ? ReplayTime.Clock(time) : ReplayTime.Axis(time)));
        }

        return ticks;
    }

    /// <summary>Whether a view of <paramref name="span"/> is narrow enough for its times to carry tenths.</summary>
    public static bool ShowsTenths(TimeSpan span) => span < TimeSpan.FromSeconds(10);

    /// <summary>The unlabelled ticks of 60 fps frames in <paramref name="viewport"/>, counted from Key start; none while they would be too close.</summary>
    public static IReadOnlyList<LogTime> FrameTicks(TimelineViewport viewport)
    {
        if (FrameMs * viewport.PxPerMs < MinFrameGapPx)
        {
            return [];
        }

        var keyStart = LogTime.KeyStart.Milliseconds;
        var ticks = new List<LogTime>();
        for (var frame = (long)Math.Ceiling((viewport.Start.Milliseconds - keyStart) / FrameMs); ; frame++)
        {
            var time = new LogTime(keyStart + (long)Math.Round(frame * FrameMs));
            if (time > viewport.End)
            {
                return ticks;
            }

            ticks.Add(time);
        }
    }
}
