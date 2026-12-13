using System.Collections.Immutable;
using System.Globalization;
using Runwind.Core.Replay;
using Runwind.Core.Settings;
using Runwind.Core.Time;

namespace Runwind.ViewModels.Replay;

/// <summary>
/// One defensive cooldown of a tank's lane, over the whole Run. <paramref name="Ability"/> tells it apart from the
/// lane's others, and <paramref name="Name"/> is what it is called. <paramref name="Up"/> is how long what it did was
/// on in all, of the <paramref name="Of"/> the Run lasted: zero when the Log has no buff of it.
/// </summary>
public sealed record CooldownRow(string Ability, string Name, TimeSpan Length, TimeSpan Up, TimeSpan Of)
{
    /// <summary>"45s" and "1.5m": the length as the row's header has room for it.</summary>
    public string ShortLength => Length < TimeSpan.FromMinutes(1)
        ? string.Create(CultureInfo.InvariantCulture, $"{Length.TotalSeconds:0.#}s")
        : string.Create(CultureInfo.InvariantCulture, $"{Length.TotalMinutes:0.##}m");

    /// <summary>"12%", "&lt;1%", or empty when the Log has no buff to say.</summary>
    public string Uptime
    {
        get
        {
            if (Up <= TimeSpan.Zero || Of <= TimeSpan.Zero)
            {
                return string.Empty;
            }

            var percent = 100.0 * (Up / Of);
            return percent < 1 ? "<1%" : string.Create(CultureInfo.InvariantCulture, $"{Math.Round(percent, MidpointRounding.AwayFromZero):0}%");
        }
    }

    /// <summary>"Up for 8 s of 28:11", for the row's tooltip.</summary>
    public string UpWords => Up <= TimeSpan.Zero
        ? "No buff in the Log, so no uptime"
        : $"Up for {(Up < TimeSpan.FromMinutes(1) ? string.Create(CultureInfo.InvariantCulture, $"{Up.TotalSeconds:0} s") : ReplayTime.Length(Up))} of {ReplayTime.Total(Of)}";
}

/// <summary>A column of a damage taken row: what was taken in it, standing <paramref name="Fill"/> of the row's height.</summary>
public sealed record DamageColumn(LogTime Start, LogTime End, long Amount, double Fill);

// What a tank's rows ask of the model: a row for each cooldown, and the damage taken.
public sealed partial class PartyTimeline
{
    // How wide a column of damage is drawn, and the least time one stands for.
    private const double DamageColumnWidth = 3;
    private static readonly TimeSpan ShortestColumn = TimeSpan.FromSeconds(1);

    // How many of a column's abilities its tooltip names.
    private const int NamedDamage = 3;

    // Each lane's columns over the whole Run, by how long a column is: the plot asks on every redraw.
    private readonly Dictionary<(int Lane, TimeSpan Length), ImmutableArray<DamageColumn>> _damage = [];

    /// <summary>A lane's cooldown rows, the longest cooldown first. A hidden spell has none.</summary>
    public ImmutableArray<CooldownRow> CooldownRows(int lane) =>
    [
        .. PressesOn(lane, TimelineRow.Cooldown)
            .GroupBy(CooldownKeyOf)
            .Select(presses => new CooldownRow(
                presses.Key,
                Named(presses.First().Ability, "Unknown ability"),
                presses.Max(press => press.CooldownLength),
                UpTime(presses),
                RunLength))
            .OrderByDescending(row => row.Length)
            .ThenBy(row => row.Name, StringComparer.Ordinal),
    ];

    /// <summary>The presses of one of a lane's cooldown rows.</summary>
    public IEnumerable<PlayerPress> Presses(int lane, TimelineRow row, string ability) =>
        PressesOn(lane, row).Where(press => CooldownKeyOf(press) == ability);

    /// <summary>The columns of a lane's damage taken that are in <paramref name="viewport"/>.</summary>
    public IReadOnlyList<DamageColumn> DamageColumns(int lane, TimelineViewport viewport) =>
        viewport.PxPerMs > 0
            ? [.. ColumnsOf(lane, ColumnLength(viewport)).Where(column => column.End > viewport.Start && column.Start < viewport.End)]
            : [];

    /// <summary>The words for the damage taken row's tooltip at <paramref name="time"/>, or null where nothing was taken.</summary>
    public MarkTooltip? DamageTooltipAt(int lane, LogTime time, TimelineViewport viewport)
    {
        if (viewport.PxPerMs <= 0 || lane < 0 || lane >= Lanes.Length)
        {
            return null;
        }

        var length = ColumnLength(viewport);
        if (ColumnsOf(lane, length).FirstOrDefault(column => time >= column.Start && time < column.End) is not { } under)
        {
            return null;
        }

        // A hidden spell's damage was taken all the same: it counts, unnamed.
        var taken = Lanes[lane].Damage
            .Where(damage => damage.Time >= under.Start && damage.Time < under.End)
            .Select(damage => (Ability: damage.IsAutoAttack ? "Melee" : Named(damage.Ability, "Unknown ability"), damage.Amount, damage.AbilityId))
            .Where(damage => !_hidden.Contains(SpellKey.Of(SpellSide.Enemy, damage.Ability, damage.AbilityId)))
            .GroupBy(damage => damage.Ability, damage => damage.Amount)
            .Select(ability => (Name: ability.Key, Amount: ability.Sum()))
            .OrderByDescending(ability => ability.Amount)
            .Take(NamedDamage)
            .Select(ability => $"{ability.Name} {Amount(ability.Amount)}");
        return new MarkTooltip(
            $"{Amount(under.Amount)} damage taken",
            string.Join('\n', taken.Prepend($"{ReplayTime.Clock(under.Start)} – {ReplayTime.Clock(under.End)}")));
    }

    private static string CooldownKeyOf(PlayerPress press) =>
        press.Ability.Length > 0 ? press.Ability : string.Create(CultureInfo.InvariantCulture, $"#{press.AbilityId}");

    // How much of the Run, from Key start, what the presses did was on: where two overlap, once.
    private TimeSpan UpTime(IEnumerable<PlayerPress> presses)
    {
        var (total, covered) = (TimeSpan.Zero, LogTime.KeyStart);
        var end = LogTime.KeyStart + RunLength;
        foreach (var press in presses.OrderBy(press => press.Time))
        {
            var from = LogTime.Max(press.Time, covered);
            var to = LogTime.Min(press.Time + press.Effect, end);
            if (to > from)
            {
                total += to - from;
                covered = to;
            }
        }

        return total;
    }

    // Whole seconds, and enough of them that a column is wide enough to draw.
    private static TimeSpan ColumnLength(TimelineViewport viewport)
    {
        var drawn = TimeSpan.FromSeconds(Math.Ceiling(viewport.LengthOf(DamageColumnWidth).TotalSeconds));
        return drawn > ShortestColumn ? drawn : ShortestColumn;
    }

    // Columns start at whole numbers of their length from dungeonstart, so that they stay put while the view moves.
    private ImmutableArray<DamageColumn> ColumnsOf(int lane, TimeSpan length)
    {
        if (lane < 0 || lane >= Lanes.Length)
        {
            return [];
        }

        if (_damage.TryGetValue((lane, length), out var columns))
        {
            return columns;
        }

        var size = (long)length.TotalMilliseconds;
        var sums = Lanes[lane].Damage
            .GroupBy(damage => damage.Time.Milliseconds / size, damage => damage.Amount)
            .Select(column => (At: column.Key, Amount: column.Sum()))
            .OrderBy(column => column.At)
            .ToList();
        var tallest = sums.Count > 0 ? sums.Max(column => column.Amount) : 0;
        return _damage[(lane, length)] =
        [
            .. sums.Select(column => new DamageColumn(
                new LogTime(column.At * size), new LogTime((column.At + 1) * size), column.Amount, (double)column.Amount / tallest)),
        ];
    }

    // "950", "600k", "1.2M".
    private static string Amount(long amount) => amount switch
    {
        >= 999_500 => string.Create(CultureInfo.InvariantCulture, $"{amount / 1_000_000.0:0.#}M"),
        >= 1000 => string.Create(CultureInfo.InvariantCulture, $"{amount / 1000.0:0}k"),
        _ => amount.ToString(CultureInfo.InvariantCulture),
    };
}
