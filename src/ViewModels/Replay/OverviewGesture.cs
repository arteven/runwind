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
    // A window narrower than this is taken hold of as if it were this wide: 5 s of a Run is a pixel or two.
    private const double SmallestGrabPx = 12;

    // How far either side of an edge still takes it.
    private const double EdgeOutsidePx = 4;
    private const double EdgeInsidePx = 4;

    private (double X, TimelineViewport Run, TimelineWindow View, OverviewPart Part)? _press;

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

    public void Press(double x, TimelineViewport run, TimelineWindow view) => _press = (x, run, view, PartAt(x, run, view));

    /// <summary>The drag this move makes of the press, or null when there is no press on the window.</summary>
    public OverviewDrag? Move(double x) =>
        _press is { Part: not OverviewPart.Outside } press
            ? new OverviewDrag(press.Part, press.View, press.Run.LengthOf(x - press.X))
            : null;

    /// <summary>Ends the press. Where to seek when it was a press outside the window, otherwise null.</summary>
    public LogTime? Release(double x)
    {
        var press = _press;
        _press = null;
        return press is { Part: OverviewPart.Outside } outside
            ? outside.Run.TimeAt(x).Clamp(outside.Run.Start, outside.Run.End)
            : null;
    }

    public void Cancel() => _press = null;
}
