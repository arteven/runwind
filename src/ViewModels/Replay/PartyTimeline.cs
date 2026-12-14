using System.Collections.Immutable;
using System.Globalization;
using Runwind.Core.GameData;
using Runwind.Core.Replay;
using Runwind.Core.Runs;
using Runwind.Core.Settings;
using Runwind.Core.Time;

namespace Runwind.ViewModels.Replay;

/// <summary>
/// The party lanes' queries over a model: the lanes in the order they are shown, what is in a window
/// or under a time, what a mark's tooltip says, and where a step goes. Pure, in <see cref="LogTime"/>.
/// </summary>
public sealed partial class PartyTimeline
{
    private readonly NearDeathThreshold _threshold;
    private readonly ImmutableArray<PartyEvent> _inTimeOrder;
    private readonly ImmutableArray<LogTime> _deaths;
    private readonly ImmutableDictionary<int, GameSpell> _spells;
    private readonly HashSet<SpellKey> _hidden;
    private readonly ImmutableDictionary<PartyRole, LaneFilters> _filters;

    /// <param name="hidden">The spells hidden everywhere: their presses and debuffs are left out. Deaths stay.</param>
    /// <param name="filters">What each role leaves off its rows; a role it doesn't name has the default.</param>
    public PartyTimeline(
        ImmutableArray<PartyLane> party,
        NearDeathThreshold threshold,
        ImmutableDictionary<int, GameSpell>? spells = null,
        IReadOnlyCollection<SpellKey>? hidden = null,
        ImmutableDictionary<PartyRole, LaneFilters>? filters = null)
    {
        _hidden = hidden?.ToHashSet() ?? [];
        _filters = filters ?? ImmutableDictionary<PartyRole, LaneFilters>.Empty;
        _threshold = threshold;
        _spells = spells ?? ImmutableDictionary<int, GameSpell>.Empty;

        // Tank, healer, then the DPS, each in the roster's order.
        Lanes = [.. party.OrderBy(lane => RankOf(lane.Member.Role))];
        _inTimeOrder = [.. Lanes.SelectMany(lane => lane.Events).OrderBy(item => item.Time)];
        _deaths = [.. _inTimeOrder.OfType<PartyEvent.Death>().Select(death => death.Time)];
    }

    public static PartyTimeline Empty { get; } = new([], NearDeathThreshold.Default);

    /// <summary>How long the Run is from Key start: what a cooldown's uptime is a share of.</summary>
    public TimeSpan RunLength { get; init; }

    /// <summary>One for each party member, top to bottom.</summary>
    public ImmutableArray<PartyLane> Lanes { get; }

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
        var spell = _spells.GetValueOrDefault(item.AbilityId);
        return new MarkTooltip(title, string.Join('\n', new[] { what, who }.Concat(SpellWords.Facts(spell, withCastTime: true))))
        {
            Description = SpellWords.Description(spell),
        };
    }

    /// <summary>The presses a lane's <paramref name="row"/> draws from <paramref name="from"/> to <paramref name="to"/>.</summary>
    public IReadOnlyList<PlayerPress> Presses(int lane, TimelineRow row, LogTime from, LogTime to) =>
        [.. PressesOn(lane, row).Where(press => press.Time >= from && press.Time <= to)];

    /// <summary>All the presses a lane's <paramref name="row"/> draws.</summary>
    public IEnumerable<PlayerPress> Presses(int lane, TimelineRow row) => PressesOn(lane, row);

    /// <summary>
    /// The presses its compact lane draws while no row does: personal defensives, and externals and raid cooldowns given. A
    /// healing cooldown is the healer's row's, and is not among them.
    /// </summary>
    public IEnumerable<PlayerPress> CooldownPresses(int lane) =>
        lane < 0 || lane >= Lanes.Length
            ? []
            : Lanes[lane].Presses.Where(press => press.Cooldown is AbilityCategory.Personal or AbilityCategory.External or AbilityCategory.Raid
                && !press.IsInterrupt && press.Dispelled.IsEmpty
                && !_hidden.Contains(SpellKeys.Of(press)));

    /// <summary>The externals and raid cooldowns of others a lane received, shown unless their spell is hidden.</summary>
    public IEnumerable<ReceivedCooldown> Received(int lane) =>
        lane < 0 || lane >= Lanes.Length
            ? []
            : Lanes[lane].Received.Where(received => !_hidden.Contains(SpellKeys.Of(received)));

    /// <summary>All the debuffs a lane's Debuffs row shows.</summary>
    public IEnumerable<LaneDebuff> Debuffs(int lane) =>
        lane < 0 || lane >= Lanes.Length
            ? []
            : Lanes[lane].Debuffs.Where(debuff => debuff.ShowsByDefault && !_hidden.Contains(SpellKeys.Of(debuff)));

    /// <summary>The debuffs a lane's Debuffs row shows that are on at any time from <paramref name="from"/> to <paramref name="to"/>.</summary>
    public IReadOnlyList<LaneDebuff> Debuffs(int lane, LogTime from, LogTime to) =>
        [.. Debuffs(lane).Where(debuff => debuff.Debuff.Start <= to && debuff.Debuff.End >= from)];

    /// <summary>The debuff drawn at <paramref name="time"/> on a lane's Debuffs row: the one on top, or null.</summary>
    public LaneDebuff? DebuffAt(int lane, LogTime time, TimeSpan tolerance) =>
        Debuffs(lane, time - tolerance, time + tolerance).LastOrDefault();

    /// <summary>A lane's mana from <paramref name="from"/> to <paramref name="to"/>, with the point before and after, so its line runs to the edges.</summary>
    public IReadOnlyList<ManaPoint> Mana(int lane, LogTime from, LogTime to)
    {
        if (lane < 0 || lane >= Lanes.Length)
        {
            return [];
        }

        var mana = Lanes[lane].Mana;
        var first = 0;
        while (first < mana.Length - 1 && mana[first + 1].Time <= from)
        {
            first++;
        }

        var end = first;
        while (end < mana.Length && mana[end].Time <= to)
        {
            end++;
        }

        return [.. mana.Skip(first).Take(end - first + 1)];
    }

    /// <summary>A lane's mana as last read by <paramref name="time"/>, or null before the first reading.</summary>
    public ManaPoint? ManaAt(int lane, LogTime time) =>
        lane < 0 || lane >= Lanes.Length ? null : Lanes[lane].Mana.LastOrDefault(point => point.Time <= time);

    /// <summary>The words for a press's tooltip: what was pressed, when, on whom, and what it stopped or removed.</summary>
    public MarkTooltip TooltipOf(PlayerPress press, int lane)
    {
        var player = Lanes[lane].Member.Name;
        var time = ReplayTime.Clock(press.Time);
        var when = press.Casts > 1 ? $"{time} · {press.Casts} presses"
            : press.CastTime > TimeSpan.Zero ? $"{time} · {Seconds(press.CastTime)} cast"
            : time;
        IEnumerable<string> lines =
        [
            when,
            .. press.Target.Length > 0 ? [$"{player} → {press.Target}"] : Array.Empty<string>(),
            .. press.Interrupted.Select(removal => $"Interrupted {Named(removal.What, "a cast")} on {Named(removal.From, "an unknown enemy")}").Distinct(),
            .. press.IsMissedInterrupt ? ["Interrupted nothing"] : Array.Empty<string>(),
            .. press.Dispelled.Select(removal => $"Removed {Named(removal.What, "an effect")} from {Named(removal.From, "an unknown actor")}").Distinct(),
        ];
        var spell = _spells.GetValueOrDefault(press.AbilityId);

        // What a cooldown did lasted from its press on, the cast bar included.
        var lasted = press.Effect - press.CastTime;
        if (lasted > TimeSpan.Zero)
        {
            lines = lines.Append($"Lasts {Seconds(lasted)}");
        }

        // The Log's own cast time is the one that happened: game data's is for a press it gives none.
        var facts = SpellWords.Facts(spell, withCastTime: press.CastTime == TimeSpan.Zero);
        return new MarkTooltip(Named(press.Ability, "Unknown ability"), string.Join('\n', lines.Concat(facts)))
        {
            Description = SpellWords.Description(spell),
        };
    }

    /// <summary>The words for a received cooldown's tooltip: what it is, when and how long, and from whom to whom.</summary>
    public MarkTooltip TooltipOf(ReceivedCooldown received, int lane)
    {
        var player = Lanes[lane].Member.Name;
        var kind = received.Category == AbilityCategory.Raid ? "Raid cooldown" : "External";
        IEnumerable<string> lines =
        [
            $"{ReplayTime.Clock(received.Time)} · {Seconds(received.End - received.Time)}",
            received.Source.Length > 0 ? $"{received.Source} → {player}" : player,
            $"{kind} received",
        ];
        var spell = _spells.GetValueOrDefault(received.AbilityId);
        return new MarkTooltip(Named(received.Ability, "Unknown ability"), string.Join('\n', lines.Concat(SpellWords.Facts(spell, withCastTime: false))))
        {
            Description = SpellWords.DebuffDescription(spell),
        };
    }

    /// <summary>The words for a debuff's tooltip: what it is, when and how long, from whom to whom, and why it is shown.</summary>
    public MarkTooltip TooltipOf(LaneDebuff debuff, int lane)
    {
        var player = Lanes[lane].Member.Name;
        var on = debuff.Debuff;
        var when = $"{ReplayTime.Clock(on.Start)} · {Seconds(on.End - on.Start)}";
        IEnumerable<string> lines =
        [
            on.Stacks > 1 ? $"{when} · {on.Stacks} stacks" : when,
            on.Source.Length > 0 ? $"{on.Source} → {player}" : player,
            .. debuff.Dispel != DispelType.None ? [debuff.Dispel.ToString()] : Array.Empty<string>(),
            .. debuff.DispelledBy.Length > 0 ? [$"Dispelled by {debuff.DispelledBy}"] : Array.Empty<string>(),
            .. debuff.Dangers.Select(reason => $"Dangerous: {DangerWords.Of(reason)}"),
        ];
        var spell = _spells.GetValueOrDefault(on.AbilityId);
        return new MarkTooltip(Named(on.Ability, "Unknown ability"), string.Join('\n', lines.Concat(SpellWords.Facts(spell, withCastTime: true))))
        {
            Description = SpellWords.DebuffDescription(spell),
        };
    }

    /// <summary>The words for the mana row's tooltip at <paramref name="time"/>.</summary>
    public static MarkTooltip TooltipOf(ManaPoint mana, LogTime time) =>
        new(string.Create(CultureInfo.InvariantCulture, $"Mana {mana.Fraction * 100:0}%"), ReplayTime.Clock(time));

    private LaneFilters FiltersOf(PartyRole role) => _filters.GetValueOrDefault(role, LaneFilters.Default);

    // The presses a row draws, with what the role leaves off.
    private IEnumerable<PlayerPress> PressesOn(int lane, TimelineRow row) =>
        lane < 0 || lane >= Lanes.Length
            ? []
            : ShownPresses(lane).Where(press => TrackedRows.DrawnOn(press, Lanes[lane].Member.Role, FiltersOf(Lanes[lane].Member.Role)) == row);

    // The presses that are a row's own, whether or not it is hidden.
    private IEnumerable<PlayerPress> OwnPressesOn(int lane, TimelineRow row) =>
        lane < 0 || lane >= Lanes.Length
            ? []
            : ShownPresses(lane).Where(press => TrackedRows.RowOf(press, Lanes[lane].Member.Role) == row);

    private IEnumerable<PlayerPress> ShownPresses(int lane) => Lanes[lane].Presses.Where(press => !_hidden.Contains(SpellKeys.Of(press)));

    private static string Named(string name, string otherwise) => name.Length > 0 ? name : otherwise;

    private static string Seconds(TimeSpan length) => string.Create(CultureInfo.InvariantCulture, $"{length.TotalSeconds:0.0} s");

    private static int RankOf(PartyRole role) => role switch
    {
        PartyRole.Tank => 0,
        PartyRole.Healer => 1,
        _ => 2,
    };
}
