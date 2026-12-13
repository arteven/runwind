using System.Collections.Immutable;
using Runwind.Core.GameData;
using Runwind.Core.Replay;
using Runwind.Core.Runs;
using Runwind.Core.Settings;

namespace Runwind.ViewModels.Replay;

/// <summary>
/// The kinds of row of the timeline, top to bottom: the axis, the Pull strip, the Enemy row, its ability rows when expanded,
/// and a lane per party member, a Tracked one followed by its rows (<see cref="TrackedRows"/>).
/// </summary>
public enum TimelineRow
{
    Axis,
    Pulls,
    Enemy,
    EnemyAbility,
    Lane,
    HealingCooldowns,
    Defensives,
    Externals,
    DispelsAndInterrupts,
    Debuffs,
    Casts,
    Mana,
}

/// <summary>What the Enemy row's header says, and the abilities it has a row for when expanded (none when it is not).</summary>
public sealed record EnemyHeader(string Sublabel, MarkTooltip? Warning, ImmutableArray<string> Abilities)
{
    /// <summary>What the header explains: what the row holds and which filters apply.</summary>
    public MarkTooltip? Help { get; init; }
}

/// <summary>How the party lanes are shown beside what the model holds.</summary>
/// <param name="Collapsed">The lanes, by their place from 0, that the user has collapsed.</param>
/// <param name="GameData">What the model's game data can tell.</param>
public sealed record LaneView(NearDeathThreshold NearDeathAt, IReadOnlySet<int> Collapsed, GameDataKinds GameData)
{
    /// <summary>The cooldown threshold the model was built with, which the cooldown rows' headers state.</summary>
    public CooldownThreshold CooldownFrom { get; init; } = CooldownThreshold.Default;

    public static LaneView Default { get; } = new(NearDeathThreshold.Default, new HashSet<int>(), GameDataKinds.None);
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

    /// <summary>The height of the compact Enemy row, its marks and their cast bars, in pixels.</summary>
    public const double EnemyHeight = 34;

    /// <summary>The height of one ability's row under an expanded Enemy row, in pixels.</summary>
    public const double AbilityHeight = 18;

    /// <summary>The height of one row of a Tracked player's lane, in pixels.</summary>
    public const double TrackedRowHeight = 16;

    private const string Unknown = "Deaths and Near-deaths are unknown";

    /// <param name="enemies">The Enemy row; none before there is a model.</param>
    /// <param name="view">How the lanes are shown; every Tracked one expanded when null.</param>
    public TimelineLayout(ImmutableArray<PartyLane> lanes, EnemyHeader? enemies = null, LaneView? view = null)
    {
        Rows =
        [
            new(TimelineRow.Axis, "", 22),
            new(TimelineRow.Pulls, "Pulls", 22) { Help = new MarkTooltip("Pulls", "Boss Pulls in purple, trash in slate") },
            .. EnemyRows(enemies),
            .. lanes.SelectMany((lane, index) => LaneRows(lane, index, view ?? LaneView.Default)),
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
            new(TimelineRow.Enemy, "Enemy abilities", EnemyHeight) { Sublabel = enemies.Sublabel, Warning = enemies.Warning, Help = enemies.Help },
            .. enemies.Abilities.Select((ability, index) => new TimelineRowLayout(TimelineRow.EnemyAbility, EnemyRow.NameOf(ability), AbilityHeight)
            {
                Lane = index,
                Ability = ability,
                Help = new MarkTooltip(EnemyRow.NameOf(ability), "Its casts in the Pull in view"),
            }),
        ];

    // A lane's header, and under it the rows of a Tracked one that is expanded.
    private static IEnumerable<TimelineRowLayout> LaneRows(PartyLane lane, int index, LaneView view)
    {
        var rows = TrackedRows.For(lane);
        var expanded = !rows.IsEmpty && !view.Collapsed.Contains(index);
        var help = $"Near-death: health at or under {view.NearDeathAt.Percent}% without dying";
        yield return new TimelineRowLayout(TimelineRow.Lane, lane.Member.Name, LaneHeight)
        {
            Lane = index,
            Sublabel = RoleName(lane.Member.Role),
            ClassSlug = lane.Member.ClassSlug,
            Warning = WarningOf(lane.Gap),
            CanExpand = !rows.IsEmpty,
            IsExpanded = expanded,
            Help = new MarkTooltip("Deaths and Near-deaths", rows.IsEmpty ? help : $"{help}\nClick to {(expanded ? "collapse" : "expand")}"),
        };

        foreach (var row in expanded ? rows : [])
        {
            var needsGameData = TrackedRows.NeedsGameData(row) && !view.GameData.HasFlag(GameDataKinds.CooldownCategories);
            yield return new TimelineRowLayout(row, TrackedRows.LabelOf(row), TrackedRowHeight)
            {
                Lane = index,
                Note = needsGameData ? "Needs game data" : lane.Gap != LaneGap.None ? "Unknown" : "",
                Help = TrackedRows.HelpOf(row, view.GameData, view.CooldownFrom),
            };
        }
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
    /// <summary>
    /// Which of its kind, from 0: the party lane of a <see cref="TimelineRow.Lane"/> and of the rows under it, the row of
    /// a <see cref="TimelineRow.EnemyAbility"/>.
    /// </summary>
    public int Lane { get; init; }

    /// <summary>The ability a <see cref="TimelineRow.EnemyAbility"/> row is for.</summary>
    public string Ability { get; init; } = "";

    /// <summary>The muted words with the label: a lane's role, or which casts the Enemy row shows.</summary>
    public string Sublabel { get; init; } = "";

    /// <summary>A lane's class, for the bar beside the name; empty for no bar.</summary>
    public string ClassSlug { get; init; } = "";

    /// <summary>What is wrong with the row (a lane the Log says nothing about, a setting that wasn't saved), behind an amber icon; null for no icon.</summary>
    public MarkTooltip? Warning { get; init; }

    /// <summary>What the row holds and which filters apply to it; null for the axis, which has no header of its own.</summary>
    public MarkTooltip? Help { get; init; }

    /// <summary>The header's tooltip: what is wrong with the row, if anything, then how the row is explained.</summary>
    public MarkTooltip? Tip => (Warning, Help) switch
    {
        ({ } warning, { } help) => new MarkTooltip(warning.Title, $"{warning.Detail}\n{help.Detail}"),
        _ => Warning ?? Help,
    };

    /// <summary>What a row with nothing to draw says across itself, empty for a row that draws its marks.</summary>
    public string Note { get; init; } = "";

    /// <summary>Whether this lane has rows to expand into.</summary>
    public bool CanExpand { get; init; }

    public bool IsExpanded { get; init; }
}
