using System.Collections.Immutable;
using Runwind.Core.Replay;
using Runwind.Core.Runs;

namespace Runwind.ViewModels.Replay;

/// <summary>The kinds of row of the timeline, top to bottom: the axis, the Pull strip and a lane per party member.</summary>
public enum TimelineRow
{
    Axis,
    Pulls,
    Lane,
}

/// <summary>
/// The rows' labels and heights, shared by the row-header column and the plot so the two always
/// line up. A new row is a new entry here.
/// </summary>
public sealed class TimelineLayout
{
    /// <summary>Width of the row-header column, in pixels.</summary>
    public const double LabelWidth = 168;

    /// <summary>The height of a party member's compact lane, in pixels.</summary>
    public const double LaneHeight = 26;

    private const string Unknown = "Deaths and Near-deaths are unknown";

    public TimelineLayout(ImmutableArray<PartyLane> lanes)
    {
        Rows =
        [
            new(TimelineRow.Axis, "", 22),
            new(TimelineRow.Pulls, "Pulls", 22),
            .. lanes.Select((lane, index) => new TimelineRowLayout(TimelineRow.Lane, lane.Member.Name, LaneHeight)
            {
                Lane = index,
                Sublabel = RoleName(lane.Member.Role),
                ClassSlug = lane.Member.ClassSlug,
                Warning = WarningOf(lane.Gap),
            }),
        ];
    }

    /// <summary>The rows before there is a model.</summary>
    public static TimelineLayout Empty { get; } = new([]);

    public ImmutableArray<TimelineRowLayout> Rows { get; }

    /// <summary>How tall all the rows are together.</summary>
    public double Height => Rows.Sum(row => row.Height);

    /// <summary>The distance from the top of the timeline to the top of <paramref name="row"/>; <paramref name="lane"/> says which lane.</summary>
    public double TopOf(TimelineRow row, int lane = 0) => Rows.TakeWhile(layout => layout.Row != row || layout.Lane != lane).Sum(layout => layout.Height);

    public TimelineRowLayout Of(TimelineRow row, int lane = 0) => Rows.First(layout => layout.Row == row && layout.Lane == lane);

    /// <summary>The row at <paramref name="y"/> from the top of the timeline, or null below the last row.</summary>
    public TimelineRowLayout? RowAt(double y)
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

    private static MarkTooltip? WarningOf(LaneGap gap) => gap switch
    {
        LaneGap.None => null,
        LaneGap.NotInLog => new("Not in this Log", Unknown),
        LaneGap.NoPlayerNames => new("Log saved without player names", Unknown),
        _ => throw new InvalidOperationException($"Unhandled lane gap {gap}"),
    };

    private static string RoleName(PartyRole role) => role switch
    {
        PartyRole.Tank => "Tank",
        PartyRole.Healer => "Healer",
        _ => "DPS",
    };
}

/// <summary>One row's label (empty for none) and height in pixels.</summary>
public sealed record TimelineRowLayout(TimelineRow Row, string Label, double Height)
{
    /// <summary>Which party lane, from 0, when <see cref="Row"/> is <see cref="TimelineRow.Lane"/>.</summary>
    public int Lane { get; init; }

    /// <summary>The muted word after the label: a lane's role.</summary>
    public string Sublabel { get; init; } = "";

    /// <summary>A lane's class, for the bar beside the name; empty for no bar.</summary>
    public string ClassSlug { get; init; } = "";

    /// <summary>Why a lane is empty when the Log can't say what happened on it, shown behind an amber icon; null for no icon.</summary>
    public MarkTooltip? Warning { get; init; }
}
