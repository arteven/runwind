using System.Collections.Immutable;
using Runwind.Core.Replay;
using Runwind.Core.Settings;
using Runwind.Core.Time;

namespace Runwind.ViewModels.Replay;

/// <summary>
/// The Spike queries of the timeline over a model: the Spikes in a window, the chip under a time, where a
/// step to a Spike lands, and what its tooltip says. Pure, in <see cref="LogTime"/>.
/// </summary>
public sealed class SpikeTimeline(ImmutableArray<Spike> spikes)
{
    public static SpikeTimeline Empty { get; } = new([]);

    /// <summary>Every Spike of the Run, in time order.</summary>
    public ImmutableArray<Spike> All { get; } = spikes;

    /// <summary>The Spikes that overlap the window from <paramref name="from"/> to <paramref name="to"/>. Only these are drawn.</summary>
    public IReadOnlyList<Spike> Visible(LogTime from, LogTime to) => [.. All.Where(spike => spike.End > from && spike.Start < to)];

    /// <summary>
    /// The Spike whose chip is under <paramref name="time"/>, or null. A chip starts where its Spike does and is as long as
    /// the Spike, or <paramref name="chipLength"/> when that is longer: a Spike a few pixels wide is still a chip to hit.
    /// Chips are drawn in time order, so where two overlap the later Spike's is on top, and it is the one hit.
    /// </summary>
    public Spike? SpikeAt(LogTime time, TimeSpan chipLength) =>
        All.LastOrDefault(spike => time >= spike.Start && time <= spike.Start + TimeSpan.FromTicks(Math.Max((spike.End - spike.Start).Ticks, chipLength.Ticks)));

    /// <summary>The next Spike to step to, or null when there is none later.</summary>
    public Spike? Next(LogTime playhead) => Stepping.Next(All, spike => spike.Start, playhead);

    /// <summary>The previous Spike to step to, or null when there is none earlier.</summary>
    public Spike? Previous(LogTime playhead) => Stepping.Previous(All, spike => spike.Start, playhead);

    /// <summary>Where a step or a chip click to <paramref name="spike"/> puts the playhead.</summary>
    public static LogTime LandingOf(Spike spike) => Stepping.LandingOf(spike.Start);

    /// <summary>The words for a chip's tooltip: when the Spike was, what did it, and the keys that step to the next.</summary>
    /// <param name="hidden">The Hidden spells: an enemy's is not named.</param>
    public static MarkTooltip TooltipOf(Spike spike, IEnumerable<SpellKey> hidden) => new(
        $"Spike {ReplayTime.Axis(spike.Start)}–{ReplayTime.Axis(spike.End)}",
        string.Join('\n', [.. spike.TopAbilities.Where(name => !hidden.Contains(SpellKey.Of(SpellSide.Enemy, name, 0))), "Previous / next: PgUp PgDn"]));
}
