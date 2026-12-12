using Avalonia;
using Avalonia.Media;

namespace Runwind.App.Controls.Timeline;

/// <summary>
/// The marks of the party lanes, each centred on a point: a death is a white skull on a red disc, a
/// Near-death an orange triangle, and the selected one has a teal ring. Shapes and sizes are the
/// board's (docs/dev/designs/13_replay-screen/Timeline.dc.html).
/// </summary>
internal static class TimelineMarks
{
    /// <summary>Half the width of the widest mark with its ring: how close the pointer must be, and how far past the view a mark can still show.</summary>
    public const double HalfWidth = 12;

    private const double DiscRadius = 8;

    // The surface-coloured gap around a disc, so marks and lines behind it don't run into it.
    private const double GapRadius = 10;
    private const double RingRadius = 10.75;

    // Drawn in a 12 x 12 box.
    private static readonly Geometry Skull = Geometry.Parse(
        "M6 1C3.5 1 1.6 2.8 1.6 5.1c0 1.4.7 2.5 1.7 3.2v1.3c0 .5.4.9.9.9h3.6c.5 0 .9-.4.9-.9V8.3c1-.7 1.7-1.8 1.7-3.2C10.4 2.8 8.5 1 6 1z");

    private static readonly Geometry Triangle = Geometry.Parse("M0 -5 L6 5 L-6 5 Z");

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
