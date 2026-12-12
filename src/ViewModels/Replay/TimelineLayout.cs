using System.Collections.Immutable;
using Runwind.Core.Replay;
using Runwind.Core.Runs;

namespace Runwind.ViewModels.Replay;

/// <summary>The kinds of row of the timeline, top to bottom: the axis, the Pull strip, the Enemy row, its ability rows when expanded, and a lane per party member.</summary>
public enum TimelineRow
{
    Axis,
    Pulls,
    Enemy,
    EnemyAbility,
    Lane,
}

/// <summary>What the Enemy row's header says, and the abilities it has a row for when expanded (none when it is not).</summary>
public sealed record EnemyHeader(string Sublabel, MarkTooltip? Warning, ImmutableArray<string> Abilities);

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

    /// <summary>The height of the compact Enemy row, two lines of marks, in pixels.</summary>
    public const double EnemyHeight = 34;

    /// <summary>The height of one ability's row under an expanded Enemy row, in pixels.</summary>
    public const double AbilityHeight = 18;

    private const string Unknown = "Deaths and Near-deaths are unknown";

    /// <param name="enemies">The Enemy row; none before there is a model.</param>
    public TimelineLayout(ImmutableArray<PartyLane> lanes, EnemyHeader? enemies = null)
    {
        Rows =
        [
            new(TimelineRow.Axis, "", 22),
            new(TimelineRow.Pulls, "Pulls", 22),
            .. EnemyRows(enemies),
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

    private static IEnumerable<TimelineRowLayout> EnemyRows(EnemyHeader? enemies) => enemies is null
        ? []
        :
        [
            new(TimelineRow.Enemy, "Enemy abilities", EnemyHeight) { Sublabel = enemies.Sublabel, Warning = enemies.Warning },
            .. enemies.Abilities.Select((ability, index) => new TimelineRowLayout(TimelineRow.EnemyAbility, EnemyRow.NameOf(ability), AbilityHeight)
            {
                Lane = index,
                Ability = ability,
            }),
        ];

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
    /// <summary>Which of its kind, from 0: the party lane of a <see cref="TimelineRow.Lane"/>, the row of a <see cref="TimelineRow.EnemyAbility"/>.</summary>
    public int Lane { get; init; }

    /// <summary>The ability a <see cref="TimelineRow.EnemyAbility"/> row is for.</summary>
    public string Ability { get; init; } = "";

    /// <summary>The muted words with the label: a lane's role, or which casts the Enemy row shows.</summary>
    public string Sublabel { get; init; } = "";

    /// <summary>A lane's class, for the bar beside the name; empty for no bar.</summary>
    public string ClassSlug { get; init; } = "";

    /// <summary>What is wrong with the row (a lane the Log says nothing about, a setting that wasn't saved), behind an amber icon; null for no icon.</summary>
    public MarkTooltip? Warning { get; init; }
}
