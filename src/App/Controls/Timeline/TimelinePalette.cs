using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Runwind.ViewModels.Replay;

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

    // The playhead of a timeline unlinked from its video: white and dashed.
    public static readonly IBrush Unlinked = Brush("#e4e9ec");
    public static readonly IBrush OnUnlinked = Brush("#0f1214");
    public static readonly IPen UnlinkedPen = new ImmutablePen(Color.Parse("#e4e9ec").ToUInt32(), 2, new ImmutableDashStyle([3, 2], 0));

    public static readonly IBrush Warning = Brush("#f2c25b");

    // An Enemy ability's mark: its icon square and, fainter, its cast bar.
    public static readonly IBrush EnemyCast = Brush("#ff8a3d");
    public static readonly IBrush EnemyCastBar = Brush("#8cff8a3d");

    public static readonly IBrush Death = Brush("#ff4d4d");
    public static readonly IBrush NearDeath = Brush("#ff9f43");
    public static readonly IBrush Skull = Brush("#ffffff");

    // The board's Spike: a faint red band across the rows under the axis (rgba(255,80,80,.07)) and a bar on the axis (#ff5c5c).
    public static readonly IBrush SpikeBand = Brush("#12ff5050");
    public static readonly IBrush SpikeChip = Brush("#ff5c5c");

    // The board's Lust window: yellow hatching (rgba(255,210,74,.10), 4 px in every 9 at 135 degrees) between dashed
    // edges (the same at .6), with its tag (#ffd24a on #2b2612).
    public static readonly IBrush Lust = Brush("#ffd24a");
    public static readonly IBrush LustTagGround = Brush("#2b2612");
    public static readonly IBrush LustHatching = Hatching(Color.Parse("#1affd24a"), 4, 9);
    public static readonly IPen LustEdgePen = new Pen(Brush("#99ffd24a"), 1, new DashStyle([3, 3], 0));

    // The Run overview: the strip, its Pulls, and the window the timeline shows (rgba(45,212,191,.10) in a teal edge).
    public static readonly IBrush OverviewGround = Brush("#1b2124");
    public static readonly IBrush OverviewBoss = Brush("#8a5bb0");
    public static readonly IBrush OverviewTrash = Brush("#3b5361");
    public static readonly IBrush ViewWindowFill = Brush("#1a2dd4bf");

    // A Tracked player's lane and its rows.
    public static readonly IBrush TrackedGround = Brush("#161c1f");
    public static readonly IBrush Note = Brush("#5f6b72");
    public static readonly IBrush CastTick = Brush("#7fa7b3");

    // The Casts row's other categories, as the lanes prototype coloured them: a cast on the party, and crowd control, movement
    // and the like, and an offensive ability.
    public static readonly IBrush CastOnParty = Brush("#8fb8a0");
    public static readonly IBrush Utility = Brush("#9aa3ad");
    public static readonly IBrush Offensive = Brush("#c9828f");
    public static readonly IBrush Interrupt = Brush("#ef8a5a");
    public static readonly IBrush Dispel = Brush("#b39ddb");

    // The cooldown categories' colours, from the lanes prototype (the board README's colour roles): raid moved off teal.
    public static readonly IBrush Healing = Brush("#6fcf75");
    public static readonly IBrush Personal = Brush("#f2b84b");
    public static readonly IBrush External = Brush("#4fc3f7");
    public static readonly IBrush Raid = Brush("#9ad1ff");
    public static readonly IBrush Debuff = Brush("#7d838d");
    public static readonly IBrush OnMark = Brush("#0e1113");
    public static readonly IBrush Mana = Brush("#5b9cf0");

    // Damage taken: a muted red, so that it doesn't read as a death.
    public static readonly IBrush DamageTaken = Brush("#a8616a");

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
    public static readonly IPen StrikePen = new Pen(Brush("#e4e9ec"), 1.5);

    // The border of a spell's icon, in its category's colour.
    private const double IconBorder = 1.5;
    private static readonly IPen CastBorder = new Pen(CastTick, IconBorder);
    private static readonly IPen CastOnPartyBorder = new Pen(CastOnParty, IconBorder);
    private static readonly IPen UtilityBorder = new Pen(Utility, IconBorder);
    private static readonly IPen OffensiveBorder = new Pen(Offensive, IconBorder);
    private static readonly IPen EnemyCastBorder = new Pen(EnemyCast, IconBorder);
    private static readonly IPen InterruptBorder = new Pen(Interrupt, IconBorder);
    private static readonly IPen DispelBorder = new Pen(Dispel, IconBorder);
    private static readonly IPen HealingBorder = new Pen(Healing, IconBorder);
    private static readonly IPen PersonalBorder = new Pen(Personal, IconBorder);
    private static readonly IPen ExternalBorder = new Pen(External, IconBorder);
    private static readonly IPen RaidBorder = new Pen(Raid, IconBorder);

    public static readonly IPen SubRowPen = new Pen(Brush("#1d2327"), 1);
    public static readonly IPen ManaPen = new Pen(Mana, 1.5);
    public static readonly IPen ManaMiddlePen = new Pen(Tick, 1);

    /// <summary>The colour of a kind of mark, as of a merged bar or a column of them.</summary>
    public static IBrush Of(MarkKind kind) => kind switch
    {
        MarkKind.Cast => CastTick,
        MarkKind.CastOnParty => CastOnParty,
        MarkKind.Utility => Utility,
        MarkKind.Offensive => Offensive,
        MarkKind.EnemyCast or MarkKind.DangerousEnemyCast => EnemyCast,
        MarkKind.Interrupt => Interrupt,
        MarkKind.Dispel => Dispel,
        MarkKind.Healing => Healing,
        MarkKind.Raid => Raid,
        MarkKind.Personal => Personal,
        MarkKind.External => External,
        MarkKind.NearDeath => NearDeath,
        MarkKind.Death => Death,
        _ => throw new InvalidOperationException($"Unhandled mark kind {kind}"),
    };

    /// <summary>The border of the icon on a mark of this kind.</summary>
    public static IPen BorderOf(MarkKind kind) => kind switch
    {
        MarkKind.Cast => CastBorder,
        MarkKind.CastOnParty => CastOnPartyBorder,
        MarkKind.Utility => UtilityBorder,
        MarkKind.Offensive => OffensiveBorder,
        MarkKind.EnemyCast or MarkKind.DangerousEnemyCast => EnemyCastBorder,
        MarkKind.Interrupt => InterruptBorder,
        MarkKind.Dispel => DispelBorder,
        MarkKind.Healing => HealingBorder,
        MarkKind.Raid => RaidBorder,
        MarkKind.Personal => PersonalBorder,
        MarkKind.External => ExternalBorder,
        _ => throw new InvalidOperationException($"No spell's mark is a {kind}"),
    };

    private static SolidColorBrush Brush(string hex) => SolidColorBrush.Parse(hex);

    // Stripes `width` px wide, one every `period` px, running from the bottom left to the top right: what CSS draws as a
    // repeating 135 degree gradient.
    private static LinearGradientBrush Hatching(Color colour, double width, double period)
    {
        var clear = new Color(0, colour.R, colour.G, colour.B);
        var along = period / Math.Sqrt(2);
        return new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Absolute),
            EndPoint = new RelativePoint(along, along, RelativeUnit.Absolute),
            SpreadMethod = GradientSpreadMethod.Repeat,
            GradientStops =
            {
                new GradientStop(colour, 0),
                new GradientStop(colour, width / period),
                new GradientStop(clear, width / period),
                new GradientStop(clear, 1),
            },
        };
    }
}
