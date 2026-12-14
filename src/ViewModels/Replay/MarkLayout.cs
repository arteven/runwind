using System.Collections.Immutable;
using Runwind.Core.Settings;
using Runwind.Core.Time;

namespace Runwind.ViewModels.Replay;

/// <summary>How much time a row's marks take at a zoom.</summary>
/// <param name="Slot">How far apart two marks must be not to overlap.</param>
/// <param name="Width">How wide one is drawn.</param>
/// <param name="Before">How much of that width is before the mark's time: none for a mark that starts at it, half for a centred one.</param>
/// <param name="Scale">How many times their size on the boards the row's deaths and Near-deaths are drawn.</param>
internal readonly record struct MarkShape(TimeSpan Slot, TimeSpan Width, TimeSpan Before, double Scale);

/// <summary>The point marks of a row as laid out over the whole Run, and when the ones left out happened.</summary>
internal sealed record PointLayout(ImmutableArray<RowItem> Items, ImmutableArray<LogTime> Hidden);

/// <summary>
/// Lays a row's point marks out for a zoomed-out look. It takes the whole row, not what is in view, so that panning
/// moves what is drawn without changing it. Pure.
/// </summary>
internal static class MarkLayout
{
    // How many casts fill a column.
    private const int FullColumn = 12;

    /// <param name="marks">The row's marks in time order.</param>
    /// <param name="scale">The zoom: only its pixels for each millisecond count.</param>
    public static PointLayout Lay(ImmutableArray<PointMark> marks, ZoomedOutLook look, bool asIcons, MarkShape shape, TimelineViewport scale)
    {
        // Deaths and Near-deaths take no part in the looks: each is drawn, over everything else, a death on top.
        var pinned = marks.Where(IsPinned).OrderBy(mark => mark.Kind).Select(mark => Pinned(mark, shape.Scale, scale)).ToList();
        var others = marks.Where(mark => !IsPinned(mark)).ToList();
        var hidden = new List<LogTime>();
        var laid = look switch
        {
            ZoomedOutLook.Merge => Merge(others, shape),
            ZoomedOutLook.Bin => Bin(others, asIcons, shape, scale),
            ZoomedOutLook.Thin => Thin(others, shape, pinned, hidden),
            _ => throw new InvalidOperationException($"Unhandled zoomed-out look {look}"),
        };
        return new PointLayout([.. laid, .. pinned], [.. hidden]);
    }

    /// <summary>The bars with those that overlap as drawn made one, each at least <paramref name="shortest"/> long.</summary>
    public static ImmutableArray<DurationBar> Union(IEnumerable<DurationBar> bars, TimeSpan shortest)
    {
        // Faint ones are united among themselves and drawn first, so a solid one is never dimmed by them.
        var united = new List<DurationBar>();
        foreach (var alike in bars.GroupBy(bar => bar.IsFaint).OrderByDescending(group => group.Key))
        {
            DurationBar? open = null;
            foreach (var bar in alike.OrderBy(bar => bar.Start))
            {
                var drawn = bar with { End = LogTime.Max(bar.End, bar.Start + shortest) };
                if (open is not null && drawn.Start <= open.End)
                {
                    open = open with { End = LogTime.Max(open.End, drawn.End), Name = open.Name == drawn.Name ? open.Name : "" };
                    continue;
                }

                if (open is not null)
                {
                    united.Add(open);
                }

                open = drawn;
            }

            if (open is not null)
            {
                united.Add(open);
            }
        }

        return [.. united];
    }

    // Each run of marks that overlap, one onto the next, is one bar.
    private static List<RowItem> Merge(List<PointMark> marks, MarkShape shape)
    {
        var items = new List<RowItem>();
        for (var first = 0; first < marks.Count;)
        {
            var end = first + 1;
            while (end < marks.Count && marks[end].Time - marks[end - 1].Time < shape.Slot)
            {
                end++;
            }

            if (end == first + 1)
            {
                items.Add(Alone(marks[first], shape));
            }
            else
            {
                var run = marks.GetRange(first, end - first);
                var start = run[0].Time - shape.Before;
                items.Add(new RowItem.Group([.. run], Commonest(run), start, run[^1].Time - shape.Before + shape.Width));
            }

            first = end;
        }

        return items;
    }

    // The marks are counted in columns that are fixed to the Run. One on its own, which nothing would overlap, stays
    // the mark it is while marks are icons.
    private static List<RowItem> Bin(List<PointMark> marks, bool asIcons, MarkShape shape, TimelineViewport scale)
    {
        var slot = scale.LengthOf(MarkSizes.ColumnSlot).TotalMilliseconds;
        var width = scale.LengthOf(MarkSizes.Column);
        var items = new List<RowItem>();
        var columns = new List<(long Index, PointMark Mark)>();
        for (var index = 0; index < marks.Count; index++)
        {
            var mark = marks[index];
            var apart = (index == 0 || mark.Time - marks[index - 1].Time >= shape.Slot)
                && (index == marks.Count - 1 || marks[index + 1].Time - mark.Time >= shape.Slot);
            if (asIcons && apart)
            {
                items.Add(Alone(mark, shape));
            }
            else
            {
                columns.Add(((long)Math.Floor(mark.Time.Milliseconds / slot), mark));
            }
        }

        foreach (var column in columns.GroupBy(item => item.Index, item => item.Mark))
        {
            var start = new LogTime((long)Math.Round(column.Key * slot));
            ImmutableArray<PointMark> held = [.. column];
            items.Add(new RowItem.Column(held, Weightiest(held), Fill(held.Sum(mark => mark.Casts)), start, start + width));
        }

        return items;
    }

    // A quarter of the row for one cast, then on a log scale to the whole of it.
    private static double Fill(int casts) => 0.25 + (0.75 * Math.Min(1, Math.Log(1 + casts) / Math.Log(1 + FullColumn)));

    // Marks take their places in the order they matter, then by time. One whose place is taken is left out. Deaths
    // and Near-deaths have their places already.
    private static List<RowItem> Thin(List<PointMark> marks, MarkShape shape, List<RowItem.Single> pinned, List<LogTime> hidden)
    {
        var taken = new TakenTimes();
        foreach (var item in pinned)
        {
            taken.Take(item.Start, item.End);
        }

        var kept = new List<RowItem>();
        foreach (var mark in marks.OrderByDescending(PriorityOf).ThenBy(mark => mark.Time))
        {
            var start = mark.Time - shape.Before;
            if (taken.Overlaps(start, start + shape.Slot))
            {
                hidden.Add(mark.Time);
                continue;
            }

            taken.Take(start, start + shape.Slot);
            kept.Add(Alone(mark, shape));
        }

        return [.. kept.OrderBy(item => item.Start)];
    }

    // Deaths over Near-deaths over key Enemy abilities over cooldowns over casts.
    private static int PriorityOf(PointMark mark) => PriorityOf(mark.Kind);

    private static int PriorityOf(MarkKind kind) => kind switch
    {
        MarkKind.Death => 4,
        MarkKind.NearDeath => 3,
        MarkKind.DangerousEnemyCast => 2,
        MarkKind.Interrupt or MarkKind.Dispel or MarkKind.Healing or MarkKind.Raid or MarkKind.Personal or MarkKind.External => 1,
        MarkKind.Cast or MarkKind.CastOnParty or MarkKind.Utility or MarkKind.Offensive or MarkKind.EnemyCast => 0,
        _ => throw new InvalidOperationException($"Unhandled mark kind {kind}"),
    };

    // The kind that matters most; of two that matter alike, the commoner.
    private static MarkKind Weightiest(IEnumerable<PointMark> marks) =>
        marks.GroupBy(mark => mark.Kind).OrderByDescending(kind => PriorityOf(kind.Key)).ThenByDescending(kind => kind.Count()).First().Key;

    private static RowItem.Single Alone(PointMark mark, MarkShape shape) =>
        new(mark, mark.Time - shape.Before, mark.Time - shape.Before + shape.Width);

    // The kind most of the marks have; of two as common, the one that matters more.
    private static MarkKind Commonest(IEnumerable<PointMark> marks) =>
        marks.GroupBy(mark => mark.Kind).OrderByDescending(kind => kind.Count()).ThenByDescending(kind => PriorityOf(kind.Key)).First().Key;

    private static bool IsPinned(PointMark mark) => mark.Kind is MarkKind.Death or MarkKind.NearDeath;

    private static RowItem.Single Pinned(PointMark mark, double markScale, TimelineViewport scale)
    {
        var width = scale.LengthOf(markScale * (mark.Kind == MarkKind.Death ? MarkSizes.Death : MarkSizes.NearDeath));
        var start = mark.Time - (width / 2);
        return new RowItem.Single(mark, start, start + width);
    }
}

/// <summary>The stretches of the Run that marks have taken, as few as cover them.</summary>
internal sealed class TakenTimes
{
    // In time order, none touching the next.
    private readonly List<(LogTime Start, LogTime End)> _taken = [];

    public bool Overlaps(LogTime start, LogTime end)
    {
        var index = FirstEndingAfter(start);
        return index < _taken.Count && _taken[index].Start < end;
    }

    public void Take(LogTime start, LogTime end)
    {
        var first = FirstEndingAfter(start);
        var next = first;
        while (next < _taken.Count && _taken[next].Start < end)
        {
            start = LogTime.Min(start, _taken[next].Start);
            end = LogTime.Max(end, _taken[next].End);
            next++;
        }

        _taken.RemoveRange(first, next - first);
        _taken.Insert(first, (start, end));
    }

    private int FirstEndingAfter(LogTime time)
    {
        var (low, high) = (0, _taken.Count);
        while (low < high)
        {
            var middle = (low + high) / 2;
            if (_taken[middle].End <= time)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low;
    }
}
