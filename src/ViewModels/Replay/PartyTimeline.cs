using System.Collections.Immutable;
using System.Globalization;
using Runwind.Core.Replay;
using Runwind.Core.Runs;
using Runwind.Core.Time;

namespace Runwind.ViewModels.Replay;

/// <summary>
/// The party lanes' queries over a model: the lanes in the order they are shown, what is in a window
/// or under a time, what a mark's tooltip says, and where a step goes. Pure, in <see cref="LogTime"/>.
/// </summary>
public sealed class PartyTimeline
{
    private readonly NearDeathThreshold _threshold;
    private readonly ImmutableArray<PartyEvent> _inTimeOrder;
    private readonly ImmutableArray<LogTime> _deaths;

    public PartyTimeline(ImmutableArray<PartyLane> party, NearDeathThreshold threshold)
    {
        _threshold = threshold;

        // Tank, healer, then the DPS, each in the roster's order.
        Lanes = [.. party.OrderBy(lane => RankOf(lane.Member.Role))];
        _inTimeOrder = [.. Lanes.SelectMany(lane => lane.Events).OrderBy(item => item.Time)];
        _deaths = [.. _inTimeOrder.OfType<PartyEvent.Death>().Select(death => death.Time)];
    }

    public static PartyTimeline Empty { get; } = new([], NearDeathThreshold.Default);

    /// <summary>One for each party member, top to bottom.</summary>
    public ImmutableArray<PartyLane> Lanes { get; }

    /// <summary>The events of a lane from <paramref name="from"/> to <paramref name="to"/>. Only these are drawn.</summary>
    public IReadOnlyList<PartyEvent> Visible(int lane, LogTime from, LogTime to) =>
        [.. Lanes[lane].Events.Where(item => item.Time >= from && item.Time <= to)];

    /// <summary>When the party's deaths in the window happened: each is a line across all the lanes.</summary>
    public IReadOnlyList<LogTime> DeathTimes(LogTime from, LogTime to) => [.. _deaths.Where(time => time >= from && time <= to)];

    /// <summary>The event on a lane nearest <paramref name="time"/>, within <paramref name="tolerance"/> of it, or null. A death wins a tie.</summary>
    public PartyEvent? EventAt(int lane, LogTime time, TimeSpan tolerance) =>
        lane < 0 || lane >= Lanes.Length
            ? null
            : Lanes[lane].Events
                .Where(item => (item.Time - time).Duration() <= tolerance)
                .OrderBy(item => (item.Time - time).Duration())
                .ThenBy(item => item is PartyEvent.Death ? 0 : 1)
                .FirstOrDefault();

    public bool Contains(PartyEvent item) => _inTimeOrder.Contains(item);

    /// <summary>The next death or Near-death of the whole party, or null when there is none later.</summary>
    public PartyEvent? Next(LogTime playhead) => Stepping.Next(_inTimeOrder, item => item.Time, playhead);

    /// <summary>The previous death or Near-death of the whole party, or null when there is none earlier.</summary>
    public PartyEvent? Previous(LogTime playhead) => Stepping.Previous(_inTimeOrder, item => item.Time, playhead);

    /// <summary>The words for a mark's tooltip: what it is, what did it and when, and from whom to whom.</summary>
    public MarkTooltip TooltipOf(PartyEvent item)
    {
        var title = item switch
        {
            PartyEvent.Death => "Death",
            PartyEvent.NearDeath near => string.Create(CultureInfo.InvariantCulture, $"Near-death: {near.HealthPercent:0.#}% health (threshold {_threshold.Percent}%)"),
            _ => throw new InvalidOperationException($"Unhandled party event {item.GetType().Name}"),
        };
        var time = ReplayTime.Clock(item.Time);
        var what = item.Ability.Length > 0 ? $"{item.Ability} · {time}" : time;
        var who = item.Source.Length > 0 ? $"{item.Source} → {item.Player}" : item.Player;
        return new MarkTooltip(title, $"{what}\n{who}");
    }

    private static int RankOf(PartyRole role) => role switch
    {
        PartyRole.Tank => 0,
        PartyRole.Healer => 1,
        _ => 2,
    };
}
