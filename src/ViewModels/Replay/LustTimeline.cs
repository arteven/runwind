using System.Collections.Immutable;
using System.Globalization;
using Runwind.Core.Replay;
using Runwind.Core.Time;

namespace Runwind.ViewModels.Replay;

/// <summary>
/// The Lust window queries of the timeline over a model: the windows in view, the one at a time, where a window's
/// tag sits, and what it says. Pure, in <see cref="LogTime"/>.
/// </summary>
public sealed class LustTimeline(ImmutableArray<LustWindow> windows)
{
    // How far the tag stands in from where it starts.
    private const double TagInset = 4;

    public static LustTimeline Empty { get; } = new([]);

    /// <summary>Every Lust window of the Run, in time order.</summary>
    public ImmutableArray<LustWindow> All { get; } = windows;

    /// <summary>The windows that overlap the view from <paramref name="from"/> to <paramref name="to"/>. Only these are drawn.</summary>
    public IReadOnlyList<LustWindow> Visible(LogTime from, LogTime to) => [.. All.Where(window => window.End > from && window.Start < to)];

    /// <summary>The window <paramref name="time"/> is in, or null.</summary>
    public LustWindow? WindowAt(LogTime time) => All.FirstOrDefault(window => time >= window.Start && time <= window.End);

    /// <summary>The window whose tag is under <paramref name="time"/> in <paramref name="viewport"/>, or null.</summary>
    public LustWindow? TagAt(LogTime time, TimelineViewport viewport)
    {
        var x = viewport.XOf(time);
        return Visible(viewport.Start, viewport.End)
            .LastOrDefault(window => TagLeft(window, viewport) is var left && x >= left && x <= left + MarkSizes.LustTag);
    }

    /// <summary>
    /// Where a window's tag starts, in pixels: at the window's start, held at the view's left edge once that has passed,
    /// and leaving with the window's end.
    /// </summary>
    public static double TagLeft(LustWindow window, TimelineViewport viewport)
    {
        var start = viewport.XOf(window.Start);
        var last = Math.Max(start, viewport.XOf(window.End) - MarkSizes.LustTag - TagInset);
        return Math.Clamp(0, start, last) + TagInset;
    }

    /// <summary>What the tag reads: when the window began.</summary>
    public static string TagOf(LustWindow window) => $"Lust {ReplayTime.Axis(window.Start)}";

    /// <summary>The words for a window's tooltip. It names no caster: the window is the party's.</summary>
    public static MarkTooltip TooltipOf(LustWindow window) => new(
        $"Lust {ReplayTime.Axis(window.Start)}–{ReplayTime.Axis(window.End)}",
        string.Create(CultureInfo.InvariantCulture, $"Party-wide · {(window.End - window.Start).TotalSeconds:0} s"));
}
