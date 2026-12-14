using System.Collections.Immutable;
using Runwind.Core.Replay;
using Runwind.Core.Settings;
using Runwind.Core.Time;

namespace Runwind.ViewModels.Replay;

// The marks of the rows as the zoomed-out look has them: what the plot draws, and what is under the pointer on it.
public sealed partial class ReplayViewModel
{
    // How far from the pointer a thing is still under it, past its own edges.
    private const double EnemySlack = 2;
    private const double PressSlack = 3;

    // How many of a bar's abilities its tooltip names.
    private const int NamedAbilities = 5;

    // How wide the plot is in a window of the boards' size.
    private const double BoardPlotWidth = TimelineLayout.BoardWidth - TimelineLayout.LabelWidth;

    // The room the timeline was last given, which its layout is fitted to.
    private (double Width, double Height) _timelineRoom;

    // Each row as last laid out: the plot asks on every redraw and pointer move, and the layout changes only with the
    // row's marks, the look and the zoom.
    private readonly Dictionary<(TimelineRow Row, int Lane, string Ability, bool Expanded), LaidRow> _laidRows = [];

    /// <summary>
    /// The icon of the ability a mark stands for, a JPEG, or null while it isn't in: then the mark draws the generic
    /// glyph.
    /// </summary>
    public byte[]? IconOf(PointMark mark) =>
        AbilityIdOf(mark) is { } id && Model?.Icons.GetValueOrDefault(id) is { } name ? _icons.Of(name) : null;

    private static int? AbilityIdOf(PointMark mark) => mark.Subject switch
    {
        EnemyAbilityCast cast => cast.AbilityId,
        PlayerPress press => press.AbilityId,
        ReceivedCooldown received => received.AbilityId,
        _ => null,
    };

    /// <summary>What <paramref name="row"/> draws in <paramref name="viewport"/>: the plot at its width.</summary>
    public RowMarks MarksOn(TimelineRowLayout row, TimelineViewport viewport)
    {
        var laid = LaidOut(row, viewport);

        // A mark just past an edge still shows the part of it that is inside.
        var reach = viewport.LengthOf(Layout.Reach);
        var (from, to) = (viewport.Start - reach, viewport.End + reach);
        return new RowMarks(
            [.. laid.Points.Items.Where(item => item.Start <= to && item.End >= from)],
            [.. laid.Bars.Where(bar => bar.Start <= viewport.End && bar.End >= viewport.Start)],
            laid.Key.AsIcons && row.Row != TimelineRow.Casts,
            laid.Points.Hidden.Count(viewport.Contains));
    }

    /// <summary>The columns of a lane's damage taken row in <paramref name="viewport"/>: the plot at its width.</summary>
    public IReadOnlyList<DamageColumn> DamageColumns(int lane, TimelineViewport viewport) => Party.DamageColumns(lane, viewport);

    private LaidRow LaidOut(TimelineRowLayout row, TimelineViewport viewport)
    {
        // A plot wider than the boards' has room for the icons of a longer window.
        var asIcons = viewport.Span <= _viewSettings.IconsUpTo.Window * Math.Max(1, viewport.WidthPx / BoardPlotWidth);
        object source = row.Row is TimelineRow.Enemy or TimelineRow.EnemyAbility ? Enemies : Party;
        var key = new LayoutKey(source, _viewSettings.ZoomedOut, asIcons, viewport.PxPerMs, Layout.MarkScale);
        var at = (row.Row, row.Lane, row.Ability, row.IsExpanded);
        if (_laidRows.TryGetValue(at, out var laid) && laid.Key == key)
        {
            return laid;
        }

        var points = viewport.PxPerMs > 0
            ? MarkLayout.Lay(PointsOf(row), key.Look, asIcons, ShapeOn(row.Row, asIcons, viewport, key.MarkScale), viewport)
            : new PointLayout([], []);
        return _laidRows[at] = new LaidRow(key, points, MarkLayout.Union(BarsOf(row), viewport.LengthOf(row.Row == TimelineRow.Debuffs ? MarkSizes.Bar : 1)));
    }

    // An Enemy ability's mark starts at its cast, so that its cast bar runs on from there; a press's is centred on it.
    private static MarkShape ShapeOn(TimelineRow row, bool asIcons, TimelineViewport viewport, double markScale)
    {
        var icon = row switch
        {
            TimelineRow.Enemy or TimelineRow.EnemyAbility => MarkSizes.Icon * markScale,
            TimelineRow.Casts => MarkSizes.Press,
            _ => MarkSizes.RowIcon * markScale,
        };
        var width = viewport.LengthOf(asIcons ? icon : MarkSizes.Tick);
        var slot = viewport.LengthOf(asIcons ? icon : MarkSizes.TickSlot);
        var before = row is TimelineRow.Enemy or TimelineRow.EnemyAbility ? TimeSpan.Zero : width / 2;
        return new MarkShape(slot, width, before, markScale);
    }

    private IEnumerable<EnemyAbilityCast> CastsOn(TimelineRowLayout row) => row.Row switch
    {
        TimelineRow.Enemy => Enemies.OnRow,
        TimelineRow.EnemyAbility => Enemies.OnAbilityRow(row.Ability),
        _ => [],
    };

    private ImmutableArray<PointMark> PointsOf(TimelineRowLayout row) => row.Row switch
    {
        TimelineRow.Enemy or TimelineRow.EnemyAbility => [.. CastsOn(row).Select(MarkOf)],

        // A lane that is expanded has its cooldowns in its rows: each is drawn once per lane.
        TimelineRow.Lane => [.. Party.Lanes[row.Lane].Events.Select(MarkOf).Concat(row.IsExpanded ? [] : CooldownMarksOf(row.Lane)).OrderBy(mark => mark.Time)],
        TimelineRow.Externals => [.. Party.Presses(row.Lane, row.Row).Select(MarkOf).Concat(Party.Received(row.Lane).Select(MarkOf)).OrderBy(mark => mark.Time)],
        _ => [.. PressesOn(row).Select(MarkOf)],
    };

    // The presses a row under a lane draws: a cooldown row's are its own ability's only.
    private IEnumerable<PlayerPress> PressesOn(TimelineRowLayout row) =>
        row.Row == TimelineRow.Cooldown ? Party.Presses(row.Lane, row.Row, row.Ability) : Party.Presses(row.Lane, row.Row);

    // What a compact lane draws of a player's cooldowns: the presses, and the externals and raid cooldowns received.
    private IEnumerable<PointMark> CooldownMarksOf(int lane) =>
        Party.CooldownPresses(lane).Select(MarkOf).Concat(Party.Received(lane).Select(MarkOf));

    private IEnumerable<DurationBar> BarsOf(TimelineRowLayout row) => row.Row switch
    {
        TimelineRow.Debuffs => Party.Debuffs(row.Lane).Select(debuff => new DurationBar(debuff.Debuff.Start, debuff.Debuff.End, debuff.Debuff.Ability)),
        TimelineRow.Enemy or TimelineRow.EnemyAbility => CastsOn(row)
            .Where(cast => cast.End is not null)
            .Select(cast => new DurationBar(cast.Time, cast.End!.Value, cast.Ability) { IsFaint = cast.IsInterrupted, Kind = MarkKind.EnemyCast }),

        // Its ticks are too close together for bars under them, and the board draws none.
        TimelineRow.Casts => [],

        TimelineRow.Lane => row.IsExpanded ? [] : CooldownMarksOf(row.Lane).Select(BarOf).OfType<DurationBar>(),
        TimelineRow.Externals => Party.Presses(row.Lane, row.Row).Select(MarkOf).Concat(Party.Received(row.Lane).Select(MarkOf)).Select(BarOf).OfType<DurationBar>(),
        _ => PressesOn(row).Select(MarkOf).Select(BarOf).OfType<DurationBar>(),
    };

    // The bar under a press: its cast bar, and for a cooldown how long what it did lasted; under a received cooldown, its buff.
    private static DurationBar? BarOf(PointMark mark) => mark.Subject switch
    {
        PlayerPress press when (press.Effect > press.CastTime ? press.Effect : press.CastTime) is var length && length > TimeSpan.Zero =>
            new DurationBar(mark.Time, mark.Time + length, mark.Name) { IsFaint = mark.IsFaint, Kind = mark.Kind },
        ReceivedCooldown received => new DurationBar(received.Time, received.End, mark.Name) { Kind = mark.Kind },
        _ => null,
    };

    private static PointMark MarkOf(EnemyAbilityCast cast) =>
        new(cast.Time, cast.IsDangerous ? MarkKind.DangerousEnemyCast : MarkKind.EnemyCast, EnemyRow.NameOf(cast.Ability), cast) { IsFaint = cast.IsInterrupted };

    private static PointMark MarkOf(ReceivedCooldown received) =>
        new(received.Time, TrackedRows.KindOf(received.Category), received.Ability.Length > 0 ? received.Ability : "Unknown ability", received);

    private static PointMark MarkOf(PlayerPress press)
    {
        var dispel = !press.Dispelled.IsEmpty;
        var kind = TrackedRows.KindOf(press);
        return new PointMark(press.Time, kind, press.Ability.Length > 0 ? press.Ability : "Unknown ability", press)
        {
            IsFaint = !dispel && press.IsMissedInterrupt,

            // An interrupt or dispel the Log has no cast for is still one.
            Casts = Math.Max(1, press.Casts),
        };
    }

    private static PointMark MarkOf(PartyEvent item) => item switch
    {
        PartyEvent.Death => new PointMark(item.Time, MarkKind.Death, "Death", item),
        PartyEvent.NearDeath => new PointMark(item.Time, MarkKind.NearDeath, "Near-death", item),
        _ => throw new InvalidOperationException($"Unhandled party event {item.GetType().Name}"),
    };

    // What the pointer at `time` says on a row of marks.
    private MarkTooltip? TooltipAt(TimelineRowLayout row, TimelineViewport viewport, LogTime time)
    {
        var slack = SlackOn(row.Row, viewport);
        var under = ItemAt(row, viewport, time, slack);
        return under switch
        {
            // On a mark beats on a cast bar, which may run on from another's.
            null => CastBarTooltipAt(row, time, slack),
            RowItem.Single single => TooltipOf(single.Mark, row.Lane),
            RowItem.Group group => SummaryOf(group.Marks),
            RowItem.Column { Marks: [var only] } => TooltipOf(only, row.Lane),
            RowItem.Column column => SummaryOf(column.Marks),
            _ => throw new InvalidOperationException($"Unhandled row item {under.GetType().Name}"),
        };
    }

    private static TimeSpan SlackOn(TimelineRow row, TimelineViewport viewport) => viewport.LengthOf(row switch
    {
        TimelineRow.Enemy or TimelineRow.EnemyAbility => EnemySlack,
        _ => PressSlack,
    });

    // Of the things near enough to the pointer, the nearest, and the one on top of two.
    private RowItem? ItemAt(TimelineRowLayout row, TimelineViewport viewport, LogTime time, TimeSpan slack)
    {
        RowItem? under = null;
        var nearest = TimeSpan.MaxValue;
        foreach (var item in LaidOut(row, viewport).Points.Items)
        {
            if (time < item.Start - slack || time > item.End + slack)
            {
                continue;
            }

            var away = time < item.Start ? item.Start - time : time > item.End ? time - item.End : TimeSpan.Zero;
            if (away <= nearest)
            {
                (under, nearest) = (item, away);
            }
        }

        return under;
    }

    // A cast bar is drawn whatever the look made of its cast's mark, so it is asked of the casts, not of the marks.
    private List<EnemyAbilityCast> CastingAt(TimelineRowLayout row, LogTime time, TimeSpan slack) =>
        [.. CastsOn(row).Where(cast => cast.End is { } end && time >= cast.Time - slack && time <= end + slack)];

    private MarkTooltip? CastBarTooltipAt(TimelineRowLayout row, LogTime time, TimeSpan slack) => CastingAt(row, time, slack) switch
    {
        [] => null,
        [var only] => Enemies.TooltipOf(only),
        var casting => SummaryOf([.. casting.Select(MarkOf)]),
    };

    // The spells of what is under the pointer on a row of marks, the most cast first.
    private ImmutableArray<SpellKey> SpellsOfMarksAt(TimelineRowLayout row, TimelineViewport viewport, LogTime time)
    {
        var slack = SlackOn(row.Row, viewport);
        var under = ItemAt(row, viewport, time, slack);
        IEnumerable<PointMark> marks = under switch
        {
            null => CastingAt(row, time, slack).Select(MarkOf),
            RowItem.Single single => [single.Mark],
            RowItem.Group group => group.Marks,
            RowItem.Column column => column.Marks,
            _ => throw new InvalidOperationException($"Unhandled row item {under.GetType().Name}"),
        };
        return SpellsOf(marks.Select(mark => (SpellOf(mark), mark.Casts)));
    }

    private static SpellKey? SpellOf(PointMark mark) => mark.Subject switch
    {
        EnemyAbilityCast cast => SpellKeys.Of(cast),
        PlayerPress press => SpellKeys.Of(press),
        ReceivedCooldown received => SpellKeys.Of(received),

        // A death or Near-death is no spell's mark, whatever caused it: it is never hidden.
        PartyEvent => null,
        _ => throw new InvalidOperationException($"Unhandled mark subject {mark.Subject.GetType().Name}"),
    };

    // Each spell once, the most cast first. One the Log names neither way can't be told from others, so it isn't offered.
    private static ImmutableArray<SpellKey> SpellsOf(IEnumerable<(SpellKey? Spell, int Casts)> under) =>
    [
        .. under
            .Where(item => item.Spell is { } spell && (spell.Name.Length > 0 || spell.AbilityId != 0))
            .GroupBy(item => item.Spell!, item => item.Casts)
            .OrderByDescending(spell => spell.Sum())
            .Select(spell => spell.Key),
    ];

    private MarkTooltip TooltipOf(PointMark mark, int lane) => mark.Subject switch
    {
        EnemyAbilityCast cast => Enemies.TooltipOf(cast),
        PlayerPress press => Party.TooltipOf(press, lane),
        ReceivedCooldown received => Party.TooltipOf(received, lane),
        PartyEvent item => Party.TooltipOf(item),
        _ => throw new InvalidOperationException($"Unhandled mark subject {mark.Subject.GetType().Name}"),
    };

    // "3 casts · 8:00–8:03", then the abilities behind them, the most cast first.
    private static MarkTooltip SummaryOf(ImmutableArray<PointMark> marks)
    {
        var abilities = marks
            .GroupBy(mark => mark.Name)
            .Select(ability => (Name: ability.Key, Casts: ability.Sum(mark => mark.Casts)))
            .OrderByDescending(ability => ability.Casts)
            .Take(NamedAbilities)
            .Select(ability => $"{ability.Name} ×{ability.Casts}");
        var title = $"{marks.Sum(mark => mark.Casts)} casts · {ReplayTime.Axis(marks[0].Time)}–{ReplayTime.Axis(marks[^1].Time)}";
        return new MarkTooltip(title, string.Join('\n', abilities));
    }

    private readonly record struct LayoutKey(object Source, ZoomedOutLook Look, bool AsIcons, double PxPerMs, double MarkScale);

    private sealed record LaidRow(LayoutKey Key, PointLayout Points, ImmutableArray<DurationBar> Bars);
}
