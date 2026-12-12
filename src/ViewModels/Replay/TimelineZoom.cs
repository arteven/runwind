using Runwind.Core.Time;

namespace Runwind.ViewModels.Replay;

/// <summary>The stretch of the Run the timeline shows: where it starts and how long it is.</summary>
public readonly record struct TimelineWindow(LogTime Start, TimeSpan Span)
{
    public LogTime End => Start + Span;

    public bool Contains(LogTime time) => time >= Start && time <= End;
}

/// <summary>
/// How far the view zooms and pans. A Run runs from <see cref="LogTime.Zero"/> to its end: the view
/// stays inside it, except when zoomed all the way out, where it is a little wider than the Run and
/// holds it in the middle. Pure.
/// </summary>
public static class TimelineZoom
{
    /// <summary>The narrowest view.</summary>
    public static readonly TimeSpan Narrowest = TimeSpan.FromSeconds(5);

    /// <summary>How much <c>+</c> and <c>−</c> change the span by.</summary>
    public const double KeyStep = 1.5;

    // The widest view is the whole Run and 2% of it besides, so a mark at either end is clear of the edge.
    private const double Margin = 1.02;

    /// <summary>The widest view of a Run that ends at <paramref name="runEnd"/>.</summary>
    public static TimeSpan Widest(LogTime runEnd)
    {
        var whole = Milliseconds(runEnd.Milliseconds * Margin);
        return whole > Narrowest ? whole : Narrowest;
    }

    public static TimeSpan ClampSpan(TimeSpan span, LogTime runEnd)
    {
        var widest = Widest(runEnd);
        return span < Narrowest ? Narrowest : span > widest ? widest : span;
    }

    /// <summary><paramref name="view"/> with its span within the limits and its start within the Run.</summary>
    public static TimelineWindow Clamp(TimelineWindow view, LogTime runEnd)
    {
        var span = ClampSpan(view.Span, runEnd);
        var run = runEnd - LogTime.Zero;
        var start = span >= run
            ? LogTime.Zero - Milliseconds((span - run).TotalMilliseconds / 2)
            : view.Start.Clamp(LogTime.Zero, runEnd - span);
        return new TimelineWindow(start, span);
    }

    /// <summary>
    /// Multiplies the span by <paramref name="factor"/> (under 1 zooms in), leaving <paramref name="anchor"/>
    /// as far across the view as it was, unless that would take the view outside the Run.
    /// </summary>
    public static TimelineWindow Zoom(TimelineWindow view, double factor, LogTime anchor, LogTime runEnd)
    {
        var span = ClampSpan(Milliseconds(view.Span.TotalMilliseconds * factor), runEnd);
        var across = (anchor - view.Start) / view.Span;
        return Clamp(new TimelineWindow(anchor - Milliseconds(across * span.TotalMilliseconds), span), runEnd);
    }

    /// <summary>
    /// The view after <paramref name="part"/> of its window on the Run overview is dragged by
    /// <paramref name="by"/> from where it was in <paramref name="pressed"/>. An edge leaves the other edge where it is.
    /// </summary>
    public static TimelineWindow Drag(OverviewPart part, TimelineWindow pressed, TimeSpan by, LogTime runEnd)
    {
        switch (part)
        {
            case OverviewPart.Window:
                return Clamp(pressed with { Start = pressed.Start + by }, runEnd);
            case OverviewPart.StartEdge:
                // As far as the Run's start: further, and the other edge would have to move to make the room.
                var span = ClampSpan(Shorter(pressed.Span - by, pressed.End - LogTime.Min(LogTime.Zero, pressed.Start)), runEnd);
                return Clamp(new TimelineWindow(pressed.End - span, span), runEnd);
            case OverviewPart.EndEdge:
                var longer = ClampSpan(Shorter(pressed.Span + by, LogTime.Max(runEnd, pressed.End) - pressed.Start), runEnd);
                return Clamp(pressed with { Span = longer }, runEnd);
            default:
                return Clamp(pressed, runEnd);
        }
    }

    private static TimeSpan Shorter(TimeSpan a, TimeSpan b) => a < b ? a : b;

    // Spans are whole milliseconds, as LogTime counts.
    private static TimeSpan Milliseconds(double milliseconds) => TimeSpan.FromMilliseconds((long)Math.Round(milliseconds));
}
