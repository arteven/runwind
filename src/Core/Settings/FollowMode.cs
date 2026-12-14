namespace Runwind.Core.Settings;

/// <summary>How the timeline's view tracks the playhead. In the order ⇧F steps through them.</summary>
public enum FollowMode
{
    /// <summary>The playhead crosses a still view, which jumps a window as the playhead nears its end.</summary>
    Page,

    /// <summary>The playhead stays put and the timeline scrolls under it.</summary>
    Scroll,

    /// <summary>The view scrolls once the playhead nears its right edge.</summary>
    EdgeScroll,

    /// <summary>The view never moves on its own.</summary>
    StayPut,
}
