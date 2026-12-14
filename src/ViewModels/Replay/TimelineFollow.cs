using Runwind.Core.Settings;
using Runwind.Core.Time;

namespace Runwind.ViewModels.Replay;

/// <summary>
/// The follow policy: where the view goes as the playhead moves, is sought or is jumped to, in each
/// <see cref="FollowMode"/>. The one thing it remembers is whether <see cref="FollowMode.Scroll"/> is
/// following, which a pan turns off. Pure: it moves no clock and keeps no view. Every view it returns
/// stays inside the Run, so near either end the playhead is not where its mode would put it.
/// </summary>
public sealed class TimelineFollow
{
    // How far across the view, from its left edge, each mode's rules speak of.
    private const double PageAt = 0.95;
    private const double PageTo = 0.05;
    private const double ScrollAt = 0.30;
    private const double EdgeAt = 0.80;

    // Where a jump puts the playhead, in the modes that don't hold it anywhere.
    private const double NearTheStart = 0.10;
    private const double Middle = 0.50;

    private bool _scrollFollows = true;

    public FollowMode Mode { get; private set; }

    private bool Pins => Mode == FollowMode.Scroll && _scrollFollows;

    /// <summary>Changes the mode. Scroll starts out following.</summary>
    public void Use(FollowMode mode)
    {
        Mode = mode;
        _scrollFollows = true;
    }

    /// <summary>The user moved the view by hand: Scroll stops following.</summary>
    public void Panned() => _scrollFollows = false;

    /// <summary>The view once the playhead has moved by itself, or a step along, from <paramref name="was"/> to <paramref name="now"/>.</summary>
    public TimelineWindow Moved(TimelineWindow view, LogTime was, LogTime now, LogTime runEnd)
    {
        if (Pins)
        {
            return Put(view, now, ScrollAt, runEnd);
        }

        // A playhead that was already elsewhere leaves the view be.
        if (!view.Contains(was))
        {
            return view;
        }

        switch (Mode)
        {
            case FollowMode.Page when Across(view, now) >= PageAt:
                return Put(view, now, PageTo, runEnd);
            case FollowMode.EdgeScroll when Across(view, now) > EdgeAt:
                return Put(view, now, EdgeAt, runEnd);
            case FollowMode.Scroll when Across(view, was) < ScrollAt && Across(view, now) >= ScrollAt:
                _scrollFollows = true;
                return Put(view, now, ScrollAt, runEnd);
            default:
                return view;
        }
    }

    /// <summary>
    /// The view once a hold on it is over, the playhead having gone from <paramref name="heldFrom"/> to
    /// <paramref name="now"/> meanwhile: what played then is followed now. A playhead at rest moves no view.
    /// </summary>
    public TimelineWindow Released(TimelineWindow view, LogTime heldFrom, LogTime now, LogTime runEnd)
    {
        var pinned = Pinned(view, now, runEnd);
        if (now == heldFrom)
        {
            return pinned;
        }

        // A playhead that played into the view during the hold is followed from where it came in.
        var from = heldFrom < pinned.Start && now >= pinned.Start ? pinned.Start : heldFrom;
        return Moved(pinned, from, now, runEnd);
    }

    /// <summary>The view after a seek to <paramref name="to"/>: Scroll follows again, and a view without it comes to it.</summary>
    public TimelineWindow Sought(TimelineWindow view, LogTime to, LogTime runEnd)
    {
        _scrollFollows = true;
        return Pins || !view.Contains(to) ? Jump(view, to, runEnd) : view;
    }

    /// <summary>
    /// The view after a short seek by key from <paramref name="was"/> to <paramref name="to"/>: a seek, but one
    /// that stays in view also moves it as playing there would.
    /// </summary>
    public TimelineWindow Stepped(TimelineWindow view, LogTime was, LogTime to, LogTime runEnd)
    {
        var sought = Sought(view, to, runEnd);
        return sought == view ? Moved(view, was, to, runEnd) : sought;
    }

    /// <summary>Jump to playhead: the view centred on <paramref name="at"/> as the mode has it, and Scroll following again.</summary>
    public TimelineWindow Jump(TimelineWindow view, LogTime at, LogTime runEnd)
    {
        _scrollFollows = true;
        var across = Mode switch
        {
            FollowMode.Scroll => ScrollAt,
            FollowMode.EdgeScroll => Middle,
            _ => NearTheStart,
        };
        return Put(view, at, across, runEnd);
    }

    /// <summary><paramref name="view"/> with a followed Scroll's playhead back on its line, after the view's span changed.</summary>
    public TimelineWindow Pinned(TimelineWindow view, LogTime playhead, LogTime runEnd) =>
        Pins ? Put(view, playhead, ScrollAt, runEnd) : view;

    /// <summary>The time a zoom at <paramref name="cursor"/> holds still: the playhead's while Scroll follows it.</summary>
    public LogTime ZoomAnchor(LogTime cursor, LogTime playhead) => Pins ? playhead : cursor;

    private static double Across(TimelineWindow view, LogTime time) => (time - view.Start) / view.Span;

    private static TimelineWindow Put(TimelineWindow view, LogTime time, double across, LogTime runEnd) =>
        TimelineZoom.Clamp(view with { Start = time - TimeSpan.FromMilliseconds(Math.Round(view.Span.TotalMilliseconds * across)) }, runEnd);
}
