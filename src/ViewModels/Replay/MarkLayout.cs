using System.Collections.Immutable;
using Runwind.Core.Settings;
using Runwind.Core.Time;

namespace Runwind.ViewModels.Replay;

/// <summary>How much time a row's marks take at a zoom.</summary>
/// <param name="Slot">How far apart two marks must be not to overlap.</param>
/// <param name="Width">How wide one is drawn.</param>
/// <param name="Before">How much of that width is before the mark's time: none for a mark that starts at it, half for a centred one.</param>
internal readonly record struct MarkShape(TimeSpan Slot, TimeSpan Width, TimeSpan Before);

/// <summary>The point marks of a row as laid out over the whole Run, and when the ones left out happened.</summary>
internal sealed record PointLayout(ImmutableArray<RowItem> Items, ImmutableArray<LogTime> Hidden);

/// <summary>
/// Lays a row's point marks out for a zoomed-out look. It takes the whole row, not what is in view, so that panning
/// moves what is drawn without changing it. Pure.
/// </summary>
internal static class MarkLayout
{
    /// <param name="marks">The row's marks in time order.</param>
    /// <param name="scale">The zoom: only its pixels for each millisecond count.</param>
    public static PointLayout Lay(ImmutableArray<PointMark> marks, ZoomedOutLook look, bool asIcons, MarkShape shape, TimelineViewport scale)
    {
        // Deaths and Near-deaths take no part in the looks: each is drawn, over everything else, a death on top.
        var pinned = marks.Where(IsPinned).OrderBy(mark => mark.Kind).Select(mark => Pinned(mark, scale)).ToList();
        var others = marks.Where(mark => !IsPinned(mark)).ToList();
        var laid = look switch
        {
            ZoomedOutLook.Merge => Merge(others, shape),
            _ => [.. others.Select(mark => Alone(mark, shape))],
        };
        return new PointLayout([.. laid, .. pinned], []);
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

    private static RowItem.Single Alone(PointMark mark, MarkShape shape) =>
        new(mark, mark.Time - shape.Before, mark.Time - shape.Before + shape.Width);

    // The kind most of the marks have; of two as common, the one that matters more.
    private static MarkKind Commonest(IEnumerable<PointMark> marks) =>
        marks.GroupBy(mark => mark.Kind).OrderByDescending(kind => kind.Count()).ThenByDescending(kind => kind.Key).First().Key;

    private static bool IsPinned(PointMark mark) => mark.Kind is MarkKind.Death or MarkKind.NearDeath;

    private static RowItem.Single Pinned(PointMark mark, TimelineViewport scale)
    {
        var width = scale.LengthOf(mark.Kind == MarkKind.Death ? MarkSizes.Death : MarkSizes.NearDeath);
        var start = mark.Time - (width / 2);
        return new RowItem.Single(mark, start, start + width);
    }
}
