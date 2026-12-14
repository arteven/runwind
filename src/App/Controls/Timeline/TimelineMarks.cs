using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Runwind.ViewModels.Replay;

namespace Runwind.App.Controls.Timeline;

/// <summary>
/// The marks of the timeline. On the party lanes, each centred on a point: a death is a white skull on a red disc, a
/// Near-death an orange triangle, and the selected one has a teal ring. A cast on the Enemy row and a press on a Tracked
/// player's rows are the spell's icon in a border of its category's colour, over its cast bar, dimmed and struck through
/// when interrupted; a generic glyph in that colour until the icon is in. Zoomed out, marks that would
/// overlap are a rounded bar with their count, or a column. Shapes and sizes are the board's
/// (docs/dev/designs/13_replay-screen/Timeline.dc.html); how wide each is comes from the layout (<see cref="MarkSizes"/>).
/// The sizes here are the board's too: the layer says how much larger a bigger window draws them.
/// </summary>
internal static class TimelineMarks
{
    /// <summary>How tall a Spike's chip is, hanging from the top of the axis row.</summary>
    public const double ChipHeight = 5;

    /// <summary>How far down the axis row a chip is under the pointer: more than it is tall, so it is easy to hit. Below this the axis is an ordinary seek.</summary>
    public const double ChipBand = 12;

    /// <summary>The height of a cast bar under a press's mark.</summary>
    public const double PressBarHeight = 2;

    private const double IconRadius = 2;

    /// <summary>The height of a mark on an Enemy row: its icon square.</summary>
    public const double IconHeight = 12;

    /// <summary>The height of an Enemy ability's cast bar, on its own line under the marks.</summary>
    public const double CastBarHeight = 3;

    /// <summary>Where a cooldown's icon starts in a compact lane, from its top: above the middle, which deaths and Near-deaths are centred on.</summary>
    public const double LaneCooldownTop = 4;

    /// <summary>Where a cooldown's effect bar is in a compact lane, from its top: under the icons.</summary>
    public const double LaneCooldownBar = 16;

    /// <summary>The space above and below a mark in a Tracked player's row.</summary>
    public const double RowMarkInset = 3;

    private const double DiscRadius = 8;

    // The surface-coloured gap around a disc, so marks and lines behind it don't run into it.
    private const double GapRadius = 10;
    private const double RingRadius = 10.75;

    // Drawn in a 12 x 12 box.
    private static readonly Geometry Skull = Geometry.Parse(
        "M6 1C3.5 1 1.6 2.8 1.6 5.1c0 1.4.7 2.5 1.7 3.2v1.3c0 .5.4.9.9.9h3.6c.5 0 .9-.4.9-.9V8.3c1-.7 1.7-1.8 1.7-3.2C10.4 2.8 8.5 1 6 1z");

    // The mark of the generic glyph, centred on the origin.
    private static readonly Geometry Diamond = Geometry.Parse("M0 -2.5 L2.5 0 L0 2.5 L-2.5 0 Z");

    private static readonly Geometry Triangle = Geometry.Parse("M0 -5 L6 5 L-6 5 Z");

    /// <summary>
    /// An Enemy ability's mark in <paramref name="at"/>: its icon, or its tick. An interrupted one is dimmed and struck
    /// through.
    /// </summary>
    /// <param name="art">The spell's icon; the generic glyph without one.</param>
    public static void DrawCast(DrawingContext context, Rect at, bool icon, Bitmap? art, bool interrupted)
    {
        using var dimmed = context.PushOpacity(interrupted ? 0.4 : 1);
        if (!icon)
        {
            context.FillRectangle(TimelinePalette.EnemyCast, at);
            return;
        }

        DrawIcon(context, at, art, MarkKind.EnemyCast);
        if (interrupted)
        {
            context.DrawLine(TimelinePalette.StrikePen, new Point(at.X - 1, at.Center.Y + 1.5), new Point(at.Right + 1, at.Center.Y - 1.5));
        }
    }

    /// <summary>A press's icon in <paramref name="at"/>. A faint one is an interrupt that stopped nothing.</summary>
    /// <param name="art">The spell's icon; the generic glyph without one.</param>
    public static void DrawPressIcon(DrawingContext context, Rect at, Bitmap? art, MarkKind kind, bool faint)
    {
        using var dimmed = context.PushOpacity(faint ? 0.4 : 1);
        DrawIcon(context, at, art, kind);
    }

    // The icon inside a border of its category's colour. Until it is in, the glyph: the colour filled, a diamond on it.
    private static void DrawIcon(DrawingContext context, Rect at, Bitmap? art, MarkKind kind)
    {
        if (art is null)
        {
            context.DrawRectangle(TimelinePalette.Of(kind), null, at, IconRadius, IconRadius);
            var larger = Math.Max(1, at.Height / IconHeight);
            using var centred = context.PushTransform(Matrix.CreateScale(larger, larger) * Matrix.CreateTranslation(at.Center.X, at.Center.Y));
            context.DrawGeometry(TimelinePalette.OnMark, null, Diamond);
            return;
        }

        using (context.PushClip(new RoundedRect(at, IconRadius)))
        {
            context.DrawImage(art, at);
        }

        context.DrawRectangle(null, TimelinePalette.BorderOf(kind), at.Deflate(0.75), IconRadius, IconRadius);
    }

    /// <summary>A cast bar under a press's mark, in its category's colour.</summary>
    public static void DrawPressBar(DrawingContext context, double left, double right, double top, double height, MarkKind kind, bool faint)
    {
        using var dimmed = context.PushOpacity(faint ? 0.3 : 0.55);
        context.FillRectangle(TimelinePalette.Of(kind), new Rect(left, top, Math.Max(right - left, 1), height));
    }

    /// <summary>An Enemy ability's cast bar from <paramref name="left"/> to <paramref name="right"/>; an interrupted one is dimmed.</summary>
    public static void DrawCastBar(DrawingContext context, double left, double right, double top, double height, bool interrupted)
    {
        using var dimmed = context.PushOpacity(interrupted ? 0.4 : 1);
        context.FillRectangle(TimelinePalette.EnemyCastBar, new Rect(left, top, Math.Max(right - left, 1), height));
    }

    /// <summary>A Spike's chip on the axis, <paramref name="width"/> wide from <paramref name="left"/>, at least <see cref="MarkSizes.Chip"/>.</summary>
    public static void DrawSpikeChip(DrawingContext context, double left, double width) =>
        context.DrawRectangle(TimelinePalette.SpikeChip, null, new Rect(left, -2, Math.Max(width, MarkSizes.Chip), ChipHeight + 2), 2, 2);

    /// <summary>A press's mark on one of a Tracked player's rows. A faint one is an interrupt that stopped nothing.</summary>
    public static void DrawPress(DrawingContext context, IBrush brush, Rect at, bool faint = false)
    {
        using var dimmed = context.PushOpacity(faint ? 0.4 : 1);
        context.DrawRectangle(brush, null, at, 1, 1);
    }

    /// <summary>Marks that would overlap, as one rounded bar in <paramref name="at"/>, with their count inside when it fits.</summary>
    public static void DrawGroup(DrawingContext context, Typeface typeface, IBrush brush, Rect at, int count)
    {
        var radius = Math.Min(5, at.Height / 2);
        context.DrawRectangle(brush, null, at, radius, radius);

        var label = new FormattedText(count.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(typeface.FontFamily, FontStyle.Normal, FontWeight.SemiBold), 9, TimelinePalette.OnMark);
        if (label.Width + 4 <= at.Width)
        {
            context.DrawText(label, new Point(at.Center.X - (label.Width / 2), at.Center.Y - (label.Height / 2)));
        }
    }

    /// <summary>A debuff's bar from <paramref name="top"/>, <paramref name="height"/> tall, with its name inside when that fits.</summary>
    public static void DrawDebuff(DrawingContext context, Typeface typeface, string name, double left, double right, double top, double height)
    {
        var bar = new Rect(left, top, Math.Max(right - left, MarkSizes.Bar), height);
        context.DrawRectangle(TimelinePalette.Debuff, null, bar, 2, 2);

        var label = new FormattedText(name, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, 9, TimelinePalette.OnMark);
        if (label.Width + 6 <= bar.Width)
        {
            context.DrawText(label, new Point(bar.X + 3, bar.Y + ((bar.Height - label.Height) / 2)));
        }
    }

    public static void DrawDeath(DrawingContext context, Point centre, double scale)
    {
        using var sized = PushScale(context, centre, scale);
        context.DrawEllipse(TimelinePalette.Surface, null, centre, GapRadius, GapRadius);
        context.DrawEllipse(TimelinePalette.Death, null, centre, DiscRadius, DiscRadius);

        using var box = context.PushTransform(Matrix.CreateTranslation(centre.X - 6, centre.Y - 6));
        context.DrawGeometry(TimelinePalette.Skull, null, Skull);
        context.DrawEllipse(TimelinePalette.Death, null, new Point(4.2, 5.4), 1.15, 1.15);
        context.DrawEllipse(TimelinePalette.Death, null, new Point(7.8, 5.4), 1.15, 1.15);
        context.DrawLine(TimelinePalette.ToothPen, new Point(5.2, 9.3), new Point(5.2, 10.5));
        context.DrawLine(TimelinePalette.ToothPen, new Point(6.8, 9.3), new Point(6.8, 10.5));
    }

    public static void DrawNearDeath(DrawingContext context, Point centre, double scale)
    {
        using var sized = PushScale(context, centre, scale);
        using var at = context.PushTransform(Matrix.CreateTranslation(centre.X, centre.Y));
        context.DrawGeometry(TimelinePalette.NearDeath, null, Triangle);
    }

    public static void DrawSelection(DrawingContext context, Point centre, double scale) =>
        context.DrawEllipse(null, TimelinePalette.SelectionPen, centre, RingRadius * scale, RingRadius * scale);

    // Draws larger or smaller about a point, which stays where it is.
    private static DrawingContext.PushedState PushScale(DrawingContext context, Point centre, double scale) =>
        context.PushTransform(Matrix.CreateTranslation(-centre.X, -centre.Y) * Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(centre.X, centre.Y));
}
