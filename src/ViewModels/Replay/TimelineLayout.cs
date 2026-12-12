namespace Runwind.ViewModels.Replay;

/// <summary>The rows of the timeline, top to bottom. This ticket draws the axis and the Pull strip.</summary>
public enum TimelineRow
{
    Axis,
    Pulls,
}

/// <summary>
/// The rows' labels and heights, shared by the row-header column and the plot so the two always
/// line up. A new row is a new entry here.
/// </summary>
public static class TimelineLayout
{
    /// <summary>Width of the row-header column, in pixels.</summary>
    public const double LabelWidth = 168;

    public static IReadOnlyList<TimelineRowLayout> Rows { get; } =
    [
        new(TimelineRow.Axis, "", 22),
        new(TimelineRow.Pulls, "Pulls", 22),
    ];

    /// <summary>The distance from the top of the timeline to the top of <paramref name="row"/>.</summary>
    public static double TopOf(TimelineRow row) => Rows.TakeWhile(layout => layout.Row != row).Sum(layout => layout.Height);

    public static TimelineRowLayout Of(TimelineRow row) => Rows.First(layout => layout.Row == row);

    /// <summary>The row at <paramref name="y"/> from the top of the timeline, or null below the last row.</summary>
    public static TimelineRowLayout? RowAt(double y)
    {
        var top = 0.0;
        foreach (var layout in Rows)
        {
            if (y >= top && y < top + layout.Height)
            {
                return layout;
            }

            top += layout.Height;
        }

        return null;
    }
}

/// <summary>One row's label (empty for none) and height in pixels.</summary>
public sealed record TimelineRowLayout(TimelineRow Row, string Label, double Height);
