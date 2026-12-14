using System.Collections.Immutable;
using Runwind.Core.GameData;
using Runwind.Core.Library;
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

    /// <summary>One defensive cooldown of a tank, its ability in <see cref="TimelineRowLayout.Ability"/>.</summary>
    Cooldown,
    DamageTaken,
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

    /// <summary>
    /// The ability rows to keep room for while the row is expanded, those of the Pull with the most; 0 when it is not.
    /// </summary>
    public int AbilityRoom { get; init; }
}

/// <summary>How the party lanes are shown beside what the model holds.</summary>
/// <param name="Tracked">
/// The lanes, by their place from 0, of the Tracked players: they are expanded into their rows. Null for those their
/// role tracks.
/// </param>
/// <param name="GameData">What the model's game data can tell.</param>
public sealed record LaneView(NearDeathThreshold NearDeathAt, IReadOnlySet<int>? Tracked, GameDataKinds GameData)
{
    /// <summary>The cooldown threshold the model was built with, which the cooldown rows' headers state.</summary>
    public CooldownThreshold CooldownFrom { get; init; } = CooldownThreshold.Default;

    /// <summary>The cooldown rows of each tank's lane, by its place: one for each cooldown it has.</summary>
    public IReadOnlyDictionary<int, ImmutableArray<CooldownRow>> Cooldowns { get; init; } = ImmutableDictionary<int, ImmutableArray<CooldownRow>>.Empty;

    /// <summary>The lanes, by their place, with a choice that could not be saved.</summary>
    public IReadOnlySet<int> Unsaved { get; init; } = ImmutableHashSet<int>.Empty;

    /// <summary>What each role leaves off its rows; a role it doesn't name has the default.</summary>
    public IReadOnlyDictionary<PartyRole, LaneFilters> Filters { get; init; } = ImmutableDictionary<PartyRole, LaneFilters>.Empty;

    public static LaneView Default { get; } = new(NearDeathThreshold.Default, null, GameDataKinds.None);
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

    /// <summary>The width of the boards' window, in pixels: the row heights and mark sizes are those of a window this wide.</summary>
    public const double BoardWidth = 1280;

    // How many times their size on the boards rows and marks are drawn at the most.
    private const double LargestMarkScale = 2;

    private const string Unknown = "Deaths and Near-deaths are unknown";

    /// <param name="enemies">The Enemy row; none before there is a model.</param>
    /// <param name="view">How the lanes are shown; those their role tracks expanded when null.</param>
    /// <param name="width">How wide the timeline's room is, in pixels; 0 while it isn't known.</param>
    /// <param name="height">How tall that room is.</param>
    public TimelineLayout(ImmutableArray<PartyLane> lanes, EnemyHeader? enemies = null, LaneView? view = null, double width = 0, double height = 0)
    {
        ImmutableArray<TimelineRowLayout> rows =
        [
            new(TimelineRow.Axis, "", 22),
            new(TimelineRow.Pulls, "Pulls", 22) { Help = new MarkTooltip("Pulls", "Boss Pulls in purple, trash in slate") },
            .. EnemyRows(enemies),
            .. lanes.SelectMany((lane, index) => LaneRows(lane, index, view ?? LaneView.Default)),
        ];

        // With the Enemy row expanded, room is kept for as many ability rows as any Pull has, so that the size holds as
        // the Pull in view changes.
        var spare = Math.Max((enemies?.AbilityRoom ?? 0) - (enemies?.Abilities.Length ?? 0), 0) * AbilityHeight;
        var words = rows.Where(row => !HasMarks(row)).Sum(row => row.Height);
        var marks = rows.Where(HasMarks).Sum(row => row.Height) + spare;
        MarkScale = marks > 0 ? Math.Clamp(Math.Min(width / BoardWidth, (height - words) / marks), 1, LargestMarkScale) : 1;

        // Down to whole pixels, so that the rows are never a hair too tall and bring in a scrollbar.
        Rows = [.. rows.Select(row => HasMarks(row) ? row with { Height = Math.Floor(row.Height * MarkScale) } : row)];
    }

    /// <summary>The rows before there is a model.</summary>
    public static TimelineLayout Empty { get; } = new([]);

    public ImmutableArray<TimelineRowLayout> Rows { get; }

    /// <summary>How tall all the rows are together.</summary>
    public double Height => Rows.Sum(row => row.Height);

    /// <summary>
    /// How many times their size on the boards the marks and the rows that hold them are drawn: more than 1 in a window
    /// bigger than the boards with height to spare. Words keep their size.
    /// </summary>
    public double MarkScale { get; }

    /// <summary>How far from a lane's mark, in pixels, the pointer is still on it.</summary>
    public double Reach => MarkSizes.Reach * MarkScale;

    /// <summary>
    /// The distance from the top of the timeline to the top of <paramref name="row"/>; <paramref name="lane"/> says which
    /// lane, and <paramref name="ability"/> which of its cooldown rows.
    /// </summary>
    public double TopOf(TimelineRow row, int lane = 0, string ability = "") => Rows.TakeWhile(layout => !Is(layout, row, lane, ability)).Sum(layout => layout.Height);

    public TimelineRowLayout Of(TimelineRow row, int lane = 0, string ability = "") => Rows.First(layout => Is(layout, row, lane, ability));

    private static bool Is(TimelineRowLayout layout, TimelineRow row, int lane, string ability) =>
        layout.Row == row && layout.Lane == lane && (ability.Length == 0 || layout.Ability == ability);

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

    // The axis and the Pull strip hold only words.
    private static bool HasMarks(TimelineRowLayout row) => row.Row is not (TimelineRow.Axis or TimelineRow.Pulls);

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

    // A lane's header, and under it the rows of a Tracked one.
    private static IEnumerable<TimelineRowLayout> LaneRows(PartyLane lane, int index, LaneView view)
    {
        var rows = TrackedRows.For(lane);
        var role = lane.Member.Role;
        var filters = view.Filters.GetValueOrDefault(role, LaneFilters.Default);
        var tracked = view.Tracked?.Contains(index) ?? TrackedPlayers.TrackedByDefault(lane.Member.Role);
        var expanded = !rows.IsEmpty && tracked;
        var help = $"Near-death: health at or under {view.NearDeathAt.Percent}% without dying";
        yield return new TimelineRowLayout(TimelineRow.Lane, lane.Member.Name, LaneHeight)
        {
            Lane = index,
            Sublabel = TrackedRows.RoleName(role),
            ClassSlug = lane.Member.ClassSlug,
            Warning = view.Unsaved.Contains(index) ? new MarkTooltip("Couldn't save this", "It lasts until Runwind closes.") : WarningOf(lane.Gap),
            HasRowChooser = expanded,
            ChooserHint = $"Choose rows (applies to every {TrackedRows.PlayerOf(role)})",
            CanExpand = !rows.IsEmpty,
            IsExpanded = expanded,
            Help = new MarkTooltip("Deaths and Near-deaths", rows.IsEmpty ? help : $"{help}\nClick to {(expanded ? "stop tracking" : "track")}"),
        };

        var hideHint = $"Hide this row for {TrackedRows.PlayersOf(role)}";
        foreach (var row in expanded ? rows : [])
        {
            if (row == TimelineRow.Defensives && view.Cooldowns.TryGetValue(index, out var cooldowns) && !cooldowns.IsEmpty)
            {
                foreach (var cooldown in cooldowns)
                {
                    var key = TrackedRows.KeyOf(TimelineRow.Cooldown, cooldown.Ability);
                    if (filters.Shows(key))
                    {
                        yield return CooldownLayout(cooldown, index, view.CooldownFrom) with { Key = key, HideHint = hideHint };
                    }
                }

                continue;
            }

            if (!filters.Shows(TrackedRows.KeyOf(row)))
            {
                continue;
            }

            var needsGameData = TrackedRows.NeedsGameData(row) && !view.GameData.HasFlag(GameDataKinds.CooldownCategories);
            yield return new TimelineRowLayout(row, TrackedRows.LabelOf(row), TrackedRowHeight)
            {
                Lane = index,
                Note = needsGameData ? "Needs game data" : lane.Gap != LaneGap.None ? "Unknown" : "",
                Help = TrackedRows.HelpOf(row, role, view.GameData, view.CooldownFrom, filters),
                Key = TrackedRows.KeyOf(row),
                HideHint = hideHint,
                HasCastFilter = row == TimelineRow.Casts,
                IsCastsFiltered = row == TimelineRow.Casts && !filters.HasDefaultCategories,
                FilterHint = row == TimelineRow.Casts ? $"Filter casts (applies to every {TrackedRows.PlayerOf(role)})" : "",
            };
        }
    }

    // A tank's cooldown: its name, then how long it takes to come back and how much of the Run it was on.
    private static TimelineRowLayout CooldownLayout(CooldownRow cooldown, int lane, CooldownThreshold from)
    {
        var length = SpellWords.Length(cooldown.Length);
        var uptime = cooldown.Uptime;
        return new TimelineRowLayout(TimelineRow.Cooldown, cooldown.Name, TrackedRowHeight)
        {
            Lane = lane,
            Ability = cooldown.Ability,
            Sublabel = uptime.Length > 0 ? $"{cooldown.ShortLength} · {uptime}" : cooldown.ShortLength,
            Help = new MarkTooltip(cooldown.Name, $"Cooldown {length}\n{cooldown.UpWords}\nCooldowns of {from} or longer"),
        };
    }

    private static MarkTooltip? WarningOf(LaneGap gap) => gap switch
    {
        LaneGap.None => null,
        LaneGap.NotInLog => new("Not in this Log", Unknown),
        LaneGap.NoPlayerNames => new("Log saved without player names", Unknown),
        _ => throw new InvalidOperationException($"Unhandled lane gap {gap}"),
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

    /// <summary>The row as the row chooser keeps it, on a row of a Tracked player: what its ⊘ hides. Null for any other.</summary>
    public LaneRow? Key { get; init; }

    /// <summary>What the ⊘ on the row says.</summary>
    public string HideHint { get; init; } = "";

    /// <summary>Whether the lane's header has the row chooser: its player is tracked.</summary>
    public bool HasRowChooser { get; init; }

    public string ChooserHint { get; init; } = "";

    /// <summary>Whether the header has the Casts row's category filter.</summary>
    public bool HasCastFilter { get; init; }

    public string FilterHint { get; init; } = "";

    /// <summary>Whether the role's categories differ from the defaults: the filter's icon then stays.</summary>
    public bool IsCastsFiltered { get; init; }
}
