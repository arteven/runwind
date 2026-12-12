using Runwind.Core.Time;

namespace Runwind.ViewModels.Replay;

/// <summary>
/// The stretch of the Run the timeline shows, and how wide that is on screen: the one place that
/// turns a <see cref="LogTime"/> into a pixel and back. Pure.
/// </summary>
public readonly record struct TimelineViewport(LogTime Start, TimeSpan Span, double WidthPx)
{
    /// <summary>The right edge of the view.</summary>
    public LogTime End => Start + Span;

    /// <summary>Pixels for each millisecond. Zero when there is no width or no span.</summary>
    public double PxPerMs => Span <= TimeSpan.Zero ? 0 : WidthPx / Span.TotalMilliseconds;

    /// <summary>The x of <paramref name="time"/>, from the left edge of the plot. Outside the view it is outside 0..WidthPx.</summary>
    public double XOf(LogTime time) => (time.Milliseconds - Start.Milliseconds) * PxPerMs;

    /// <summary>The time at <paramref name="x"/>, from the left edge of the plot.</summary>
    public LogTime TimeAt(double x) => PxPerMs <= 0 ? Start : new LogTime(Start.Milliseconds + (long)Math.Round(x / PxPerMs));

    /// <summary>How long <paramref name="px"/> pixels last.</summary>
    public TimeSpan LengthOf(double px) => PxPerMs <= 0 ? TimeSpan.Zero : TimeSpan.FromMilliseconds(px / PxPerMs);

    public bool Contains(LogTime time) => time >= Start && time <= End;
}
