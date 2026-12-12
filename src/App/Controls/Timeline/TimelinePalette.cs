using Avalonia.Media;

namespace Runwind.App.Controls.Timeline;

/// <summary>The timeline's colours, from the design boards (docs/dev/designs/13_replay-screen/README.md and Timeline.dc.html).</summary>
internal static class TimelinePalette
{
    public static readonly IBrush Surface = Brush("#14181b");
    public static readonly IBrush Line = Brush("#242b30");
    public static readonly IBrush Tick = Brush("#2a3237");
    public static readonly IBrush Ink = Brush("#d7dee2");
    public static readonly IBrush Muted = Brush("#93a0a8");
    public static readonly IBrush Accent = Brush("#2dd4bf");
    public static readonly IBrush OnAccent = Brush("#04201c");

    public static readonly IBrush Warning = Brush("#f2c25b");

    // An Enemy ability's mark: its icon square and, fainter, its cast bar.
    public static readonly IBrush EnemyCast = Brush("#ff8a3d");
    public static readonly IBrush EnemyCastBar = Brush("#8cff8a3d");
    public static readonly IBrush EnemyCastEdge = Brush("#59000000");

    public static readonly IBrush Death = Brush("#ff4d4d");
    public static readonly IBrush NearDeath = Brush("#ff9f43");
    public static readonly IBrush Skull = Brush("#ffffff");

    // The board's Spike: a faint red band across the rows under the axis (rgba(255,80,80,.07)) and a bar on the axis (#ff5c5c).
    public static readonly IBrush SpikeBand = Brush("#12ff5050");
    public static readonly IBrush SpikeChip = Brush("#ff5c5c");

    // The Run overview: the strip, its Pulls, and the window the timeline shows (rgba(45,212,191,.10) in a teal edge).
    public static readonly IBrush OverviewGround = Brush("#1b2124");
    public static readonly IBrush OverviewBoss = Brush("#8a5bb0");
    public static readonly IBrush OverviewTrash = Brush("#3b5361");
    public static readonly IBrush ViewWindowFill = Brush("#1a2dd4bf");

    public static readonly IBrush BossFill = Brush("#3a2448");
    public static readonly IBrush BossEdge = Brush("#c77dff");
    public static readonly IBrush TrashFill = Brush("#223039");
    public static readonly IBrush TrashEdge = Brush("#5c7a8c");

    public static readonly IPen LinePen = new Pen(Line, 1);
    public static readonly IPen TickPen = new Pen(Tick, 1);
    public static readonly IPen FrameTickPen = new Pen(Brush("#5993a0a8"), 1);
    public static readonly IPen ViewWindowPen = new Pen(Accent, 1.5);
    public static readonly IPen DeathLinePen = new Pen(Brush("#8cff4d4d"), 1, new DashStyle([3, 3], 0));
    public static readonly IPen SelectionPen = new Pen(Accent, 1.5);
    public static readonly IPen ToothPen = new Pen(Death, 0.8);
    public static readonly IPen EnemyCastEdgePen = new Pen(EnemyCastEdge, 1);
    public static readonly IPen StrikePen = new Pen(Brush("#e4e9ec"), 1.5);

    private static SolidColorBrush Brush(string hex) => SolidColorBrush.Parse(hex);
}
