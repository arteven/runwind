using System.Globalization;
using Avalonia;
using Avalonia.Media;

namespace Runwind.App.Controls.Timeline;

/// <summary>
/// The marks of the timeline. On the party lanes, each centred on a point: a death is a white skull on a red disc, a
/// Near-death an orange triangle, and the selected one has a teal ring. On the Enemy row, a cast is an orange square at
/// the moment it began with its cast bar running on from it, dimmed and struck through when interrupted. Shapes and
/// sizes are the board's (docs/dev/designs/13_replay-screen/Timeline.dc.html).
/// </summary>
internal static class TimelineMarks
{
    /// <summary>Half the width of the widest mark with its ring: how close the pointer must be, and how far past the view a mark can still show.</summary>
    public const double HalfWidth = 12;

    /// <summary>How tall a Spike's chip is, hanging from the top of the axis row.</summary>
    public const double ChipHeight = 5;

    /// <summary>How narrow a chip is drawn, however short its Spike or far zoomed out: wide enough to point at.</summary>
    public const double ChipMinWidth = 8;

    /// <summary>How far down the axis row a chip is under the pointer: more than it is tall, so it is easy to hit. Below this the axis is an ordinary seek.</summary>
    public const double ChipBand = 12;

    /// <summary>The side of a cast's icon square: the width of its mark without a cast bar.</summary>
    public const double CastIcon = 12;

    /// <summary>Where the Enemy row's first line of casts starts below the row's top.</summary>
    public const double StackTop = 4;

    /// <summary>How far below a line of the Enemy row the next one starts.</summary>
    public const double StackStep = 14;

    /// <summary>The width of a press's mark on a Casts row, and on the Dispels &amp; interrupts row.</summary>
    public const double CastTickWidth = 3;

    /// <inheritdoc cref="CastTickWidth"/>
    public const double CounterWidth = 5;

    private const double CastBarHeight = 4;
    private const double RowMarkInset = 3;

    private const double DiscRadius = 8;

    // The surface-coloured gap around a disc, so marks and lines behind it don't run into it.
    private const double GapRadius = 10;
    private const double RingRadius = 10.75;

    // Drawn in a 12 x 12 box.
    private static readonly Geometry Skull = Geometry.Parse(
        "M6 1C3.5 1 1.6 2.8 1.6 5.1c0 1.4.7 2.5 1.7 3.2v1.3c0 .5.4.9.9.9h3.6c.5 0 .9-.4.9-.9V8.3c1-.7 1.7-1.8 1.7-3.2C10.4 2.8 8.5 1 6 1z");

    private static readonly Geometry Triangle = Geometry.Parse("M0 -5 L6 5 L-6 5 Z");

    /// <summary>
    /// A cast that began at <paramref name="left"/> and, if it has a cast bar, ran to <paramref name="right"/>, drawn
    /// down from <paramref name="top"/>. An interrupted one ends at the interrupt, dimmed and struck through.
    /// </summary>
    public static void DrawCast(DrawingContext context, double left, double right, double top, bool interrupted)
    {
        using var dimmed = context.PushOpacity(interrupted ? 0.4 : 1);
        var end = Math.Max(right, left + CastIcon);
        if (end > left + CastIcon)
        {
            context.FillRectangle(TimelinePalette.EnemyCastBar, new Rect(left + CastIcon, top + ((CastIcon - CastBarHeight) / 2), end - left - CastIcon, CastBarHeight));
        }

        context.DrawRectangle(TimelinePalette.EnemyCast, null, new Rect(left, top, CastIcon, CastIcon), 2, 2);
        context.DrawRectangle(null, TimelinePalette.EnemyCastEdgePen, new Rect(left + 0.5, top + 0.5, CastIcon - 1, CastIcon - 1), 2, 2);
        if (interrupted)
        {
            context.DrawLine(TimelinePalette.StrikePen, new Point(left - 1, top + (CastIcon / 2) + 1.5), new Point(end + 1, top + (CastIcon / 2) - 1.5));
        }
    }

    /// <summary>A Spike's chip on the axis, <paramref name="width"/> wide from <paramref name="left"/>, at least <see cref="ChipMinWidth"/>.</summary>
    public static void DrawSpikeChip(DrawingContext context, double left, double width) =>
        context.DrawRectangle(TimelinePalette.SpikeChip, null, new Rect(left, -2, Math.Max(width, ChipMinWidth), ChipHeight + 2), 2, 2);

    /// <summary>
    /// A press on one of a Tracked player's rows, <paramref name="width"/> wide and centred on <paramref name="x"/>, in the
    /// row from <paramref name="top"/>. A faint one is an interrupt that stopped nothing.
    /// </summary>
    public static void DrawPress(DrawingContext context, IBrush brush, double x, double width, double top, double height, bool faint = false)
    {
        using var dimmed = context.PushOpacity(faint ? 0.4 : 1);
        context.DrawRectangle(brush, null, new Rect(x - (width / 2), top + RowMarkInset, width, height - (2 * RowMarkInset)), 1, 1);
    }

    /// <summary>A debuff's bar in the row from <paramref name="top"/>, with its name inside when that fits.</summary>
    public static void DrawDebuff(DrawingContext context, Typeface typeface, string name, double left, double right, double top, double height)
    {
        var bar = new Rect(left, top + RowMarkInset, Math.Max(right - left, 4), height - (2 * RowMarkInset));
        context.DrawRectangle(TimelinePalette.Debuff, null, bar, 2, 2);

        var label = new FormattedText(name, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, 9, TimelinePalette.OnMark);
        if (label.Width + 6 <= bar.Width)
        {
            context.DrawText(label, new Point(bar.X + 3, bar.Y + ((bar.Height - label.Height) / 2)));
        }
    }

    public static void DrawDeath(DrawingContext context, Point centre)
    {
        context.DrawEllipse(TimelinePalette.Surface, null, centre, GapRadius, GapRadius);
        context.DrawEllipse(TimelinePalette.Death, null, centre, DiscRadius, DiscRadius);

        using var box = context.PushTransform(Matrix.CreateTranslation(centre.X - 6, centre.Y - 6));
        context.DrawGeometry(TimelinePalette.Skull, null, Skull);
        context.DrawEllipse(TimelinePalette.Death, null, new Point(4.2, 5.4), 1.15, 1.15);
        context.DrawEllipse(TimelinePalette.Death, null, new Point(7.8, 5.4), 1.15, 1.15);
        context.DrawLine(TimelinePalette.ToothPen, new Point(5.2, 9.3), new Point(5.2, 10.5));
        context.DrawLine(TimelinePalette.ToothPen, new Point(6.8, 9.3), new Point(6.8, 10.5));
    }

    public static void DrawNearDeath(DrawingContext context, Point centre)
    {
        using var at = context.PushTransform(Matrix.CreateTranslation(centre.X, centre.Y));
        context.DrawGeometry(TimelinePalette.NearDeath, null, Triangle);
    }

    public static void DrawSelection(DrawingContext context, Point centre) =>
        context.DrawEllipse(null, TimelinePalette.SelectionPen, centre, RingRadius, RingRadius);
}
