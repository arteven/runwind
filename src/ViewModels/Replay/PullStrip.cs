using System.Collections.Immutable;
using Runwind.Core.Replay;
using Runwind.Core.Time;

namespace Runwind.ViewModels.Replay;

/// <summary>What a timeline tooltip says: about the mark under the pointer, or about a row with a warning.</summary>
public sealed record MarkTooltip(string Title, string Detail)
{
    /// <summary>What an ability does, as game data says: its own paragraph, wrapped. Null without it.</summary>
    public string? Description { get; init; }
}

/// <summary>The Pull strip's queries: which Pulls are in a window, and which is under a time. Pure, in <see cref="LogTime"/>.</summary>
public sealed class PullStrip(ImmutableArray<Pull> pulls)
{
    public static PullStrip Empty { get; } = new([]);

    /// <summary>Every Pull that overlaps the window from <paramref name="from"/> to <paramref name="to"/>, in the order they began. Only these are drawn.</summary>
    public IReadOnlyList<Pull> Visible(LogTime from, LogTime to) => [.. pulls.Where(pull => pull.End > from && pull.Start < to)];

    /// <summary>
    /// The Pull at <paramref name="time"/>, or the nearest one within <paramref name="tolerance"/> of it
    /// (a Pull a few pixels wide must still be hit), or null. One that contains the time wins.
    /// </summary>
    public Pull? PullAt(LogTime time, TimeSpan tolerance)
    {
        Pull? best = null;
        var bestDistance = long.MaxValue;
        foreach (var pull in pulls)
        {
            var distance = time < pull.Start ? pull.Start.Milliseconds - time.Milliseconds : time > pull.End ? time.Milliseconds - pull.End.Milliseconds : 0;
            if (distance <= tolerance.TotalMilliseconds && distance < bestDistance)
            {
                best = pull;
                bestDistance = distance;
            }
        }

        return best;
    }

    /// <summary>The words for a Pull's tooltip: its name, then its kind and number, when it ran and for how long.</summary>
    public static MarkTooltip TooltipOf(Pull pull)
    {
        var kind = pull.Kind == PullKind.Boss ? "Boss" : "Trash";
        return new MarkTooltip(
            DisplayName(pull),
            $"{kind} Pull {pull.Number} · {ReplayTime.Axis(pull.Start)} – {ReplayTime.Axis(pull.End)} · {ReplayTime.Length(pull.Length)}");
    }

    /// <summary>What a Pull's block says: the Log's name for it, or its number when the Log gave none.</summary>
    public static string DisplayName(Pull pull) => string.IsNullOrWhiteSpace(pull.Name) ? $"Pull {pull.Number}" : pull.Name;
}
