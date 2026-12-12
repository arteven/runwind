using Runwind.Core.Time;

namespace Runwind.ViewModels.Replay;

/// <summary>What of the Run overview is under the pointer.</summary>
public enum OverviewPart
{
    /// <summary>Not the view window: a click here seeks.</summary>
    Outside,

    /// <summary>The view window: dragging it pans.</summary>
    Window,

    /// <summary>The window's left edge: dragging it zooms, the right edge staying.</summary>
    StartEdge,

    /// <summary>The window's right edge: dragging it zooms, the left edge staying.</summary>
    EndEdge,
}

/// <summary>A drag of the view window: which part, the view when it was pressed, and how much time the pointer has moved since.</summary>
public sealed record OverviewDrag(OverviewPart Part, TimelineWindow From, TimeSpan By);

/// <summary>
/// What a press on the Run overview means. Pure: the control feeds it x positions, and the strip as a
/// <see cref="TimelineViewport"/> over the whole Run.
/// </summary>
public sealed class OverviewGesture
{
    // The window is never drawn narrower than this: 5 s of a Run is under a pixel or two.
    private const double SmallestWindowPx = 3;

    // A window narrower than this is taken hold of as if it were this wide: 5 s of a Run is a pixel or two.
    private const double SmallestGrabPx = 12;

    // How far either side of an edge still takes it.
    private const double EdgeOutsidePx = 4;
    private const double EdgeInsidePx = 4;

    private (double X, TimelineViewport Run, TimelineWindow View, OverviewPart Part)? _press;

    // Whether the press has moved far enough to be a drag, as on the timeline.
    private bool _isDragging;

    public static OverviewPart PartAt(double x, TimelineViewport run, TimelineWindow view)
    {
        var left = Math.Clamp(run.XOf(view.Start), 0, run.WidthPx);
        var right = Math.Clamp(run.XOf(view.End), 0, run.WidthPx);
        var middle = (left + right) / 2;
        left = Math.Min(left, middle - (SmallestGrabPx / 2));
        right = Math.Max(right, middle + (SmallestGrabPx / 2));
        if (x < left - EdgeOutsidePx || x > right + EdgeOutsidePx)
        {
            return OverviewPart.Outside;
        }

        var inside = Math.Min(EdgeInsidePx, (right - left) / 4);
        if (x < left + inside)
        {
            return OverviewPart.StartEdge;
        }

        if (x > right - inside)
        {
            return OverviewPart.EndEdge;
        }

        // A window over the whole Run has nowhere to go, so the strip under it seeks.
        return view.Span >= run.Span ? OverviewPart.Outside : OverviewPart.Window;
    }

    /// <summary>
    /// Where the view window is drawn on the strip. A view zoomed all the way out is wider than the Run, so
    /// its window stops at the strip's ends.
    /// </summary>
    public static (double Left, double Width) DrawnWindow(TimelineViewport run, TimelineWindow view)
    {
        var from = Math.Clamp(run.XOf(view.Start), 0, run.WidthPx);
        var to = Math.Clamp(run.XOf(view.End), 0, run.WidthPx);
        var width = Math.Max(to - from, SmallestWindowPx);
        return (Math.Min(from, run.WidthPx - width), width);
    }

    public void Press(double x, TimelineViewport run, TimelineWindow view)
    {
        _press = (x, run, view, PartAt(x, run, view));
        _isDragging = false;
    }

    /// <summary>The drag this move makes of the press, or null when there is no press on the window, or not yet a drag of it.</summary>
    public OverviewDrag? Move(double x)
    {
        if (_press is not { Part: not OverviewPart.Outside } press)
        {
            return null;
        }

        _isDragging |= Math.Abs(x - press.X) >= TimelineGesture.ClickThresholdPx;
        return _isDragging ? new OverviewDrag(press.Part, press.View, press.Run.LengthOf(x - press.X)) : null;
    }

    /// <summary>
    /// Ends the press. Where to seek when it was a press outside the window, or a click that took hold of the
    /// window from beside where it is drawn, otherwise null. A window over the whole Run leaves nowhere outside
    /// it, so there a click on an edge seeks too.
    /// </summary>
    public LogTime? Release(double x)
    {
        var press = _press;
        _press = null;
        if (press is not { } pressed)
        {
            return null;
        }

        var (left, width) = DrawnWindow(pressed.Run, pressed.View);
        var isBeside = pressed.X < left || pressed.X > left + width;
        var isClickThatSeeks = !_isDragging && (isBeside || pressed.View.Span >= pressed.Run.Span);
        var seeks = pressed.Part == OverviewPart.Outside || isClickThatSeeks;
        return seeks ? pressed.Run.TimeAt(x).Clamp(pressed.Run.Start, pressed.Run.End) : null;
    }

    public void Cancel() => _press = null;
}
