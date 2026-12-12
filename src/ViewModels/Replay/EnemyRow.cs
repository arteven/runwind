using System.Collections.Immutable;
using Runwind.Core.Replay;
using Runwind.Core.Time;

namespace Runwind.ViewModels.Replay;

/// <summary>A cast stacked on the Enemy row itself, and which of its stacked lines it is drawn on, from 0 at the top.</summary>
public sealed record StackedCast(EnemyAbilityCast Cast, int Track);

/// <summary>
/// The Enemy row's casts after its view filter, and where each is on the row. Expanded on a Pull, that Pull's casts
/// are on its ability rows and every other one stays on the row itself, so each is drawn once. A mark starts at its cast's time
/// with an icon <c>markWidth</c> long (the caller's icon size at its zoom), and a cast bar runs on from it.
/// </summary>
public sealed class EnemyRow
{
    /// <summary>How many lines the row stacks overlapping casts on.</summary>
    public const int Tracks = 2;

    // The casts drawn on the row itself, and those on the ability rows under it.
    private readonly ImmutableArray<EnemyAbilityCast> _onRow;
    private readonly ImmutableArray<EnemyAbilityCast> _onAbilityRows;

    // The last stacking, kept while the zoom stays: the row is redrawn far more often than the zoom changes.
    private (TimeSpan MarkWidth, ImmutableArray<StackedCast> Casts) _stacked = (TimeSpan.MinValue, []);

    /// <param name="casts">Every cast of the model, in time order.</param>
    /// <param name="showAll">"Show all casts": the danger rule is ignored.</param>
    /// <param name="expandedOn">The Pull the row is expanded on, null when it has no ability rows.</param>
    public EnemyRow(ImmutableArray<EnemyAbilityCast> casts, bool showAll, Pull? expandedOn = null)
    {
        Casts = showAll ? casts : [.. casts.Where(cast => cast.ShowsByDefault)];
        ExpandedOn = expandedOn;
        _onAbilityRows = expandedOn is null ? [] : [.. Casts.Where(cast => cast.Pull?.Number == expandedOn.Number)];
        _onRow = expandedOn is null ? Casts : [.. Casts.Where(cast => cast.Pull?.Number != expandedOn.Number)];
        Abilities = [.. _onAbilityRows.Select(cast => cast.Ability).Distinct()];
    }

    /// <summary>The row before there is a model.</summary>
    public static EnemyRow Empty { get; } = new([], showAll: false);

    /// <summary>The casts the row shows, in time order.</summary>
    public ImmutableArray<EnemyAbilityCast> Casts { get; }

    /// <summary>The Pull the row is expanded on, or null.</summary>
    public Pull? ExpandedOn { get; }

    /// <summary>
    /// The abilities with a row of their own: the names of those shown with a cast in <see cref="ExpandedOn"/>,
    /// in the order each was first cast there. Ids that share a name share a row.
    /// </summary>
    public ImmutableArray<string> Abilities { get; }

    /// <summary>The casts on the row itself that any of <paramref name="from"/> to <paramref name="to"/> shows, each on its line.</summary>
    public IEnumerable<StackedCast> Stacked(LogTime from, LogTime to, TimeSpan markWidth)
    {
        if (_stacked.MarkWidth != markWidth)
        {
            _stacked = (markWidth, Stack(markWidth));
        }

        return _stacked.Casts.Where(mark => mark.Cast.Time <= to && EndOf(mark.Cast, markWidth) >= from);
    }

    /// <summary>The casts on one ability's row that any of <paramref name="from"/> to <paramref name="to"/> shows.</summary>
    public IEnumerable<EnemyAbilityCast> Visible(string ability, LogTime from, LogTime to, TimeSpan markWidth) =>
        _onAbilityRows.Where(cast => cast.Ability == ability && cast.Time <= to && EndOf(cast, markWidth) >= from);

    /// <summary>The cast drawn at <paramref name="time"/> on one line of the row itself: the one on top, or null.</summary>
    public EnemyAbilityCast? CastAt(LogTime time, TimeSpan markWidth, int track) =>
        Stacked(time - markWidth, time + markWidth, markWidth)
            .LastOrDefault(mark => mark.Track == track && Covers(mark.Cast, time, markWidth))?.Cast;

    /// <summary>The cast of <paramref name="ability"/> drawn at <paramref name="time"/>, or null.</summary>
    public EnemyAbilityCast? CastAt(string ability, LogTime time, TimeSpan markWidth) =>
        Visible(ability, time - markWidth, time + markWidth, markWidth).LastOrDefault(cast => Covers(cast, time, markWidth));

    /// <summary>The name of an ability as the row writes it.</summary>
    public static string NameOf(string ability) => ability.Length > 0 ? ability : "Unknown ability";

    public static MarkTooltip TooltipOf(EnemyAbilityCast cast)
    {
        var caster = cast.Caster.Length > 0 ? cast.Caster : "Unknown enemy";
        IEnumerable<string> lines =
        [
            ReplayTime.Clock(cast.Time),
            cast.Target.Length > 0 ? $"{caster} → {cast.Target}" : caster,
            .. cast.IsInterrupted ? ["Interrupted"] : Array.Empty<string>(),
            .. cast.Dangers.Select(reason => $"Dangerous: {Words(reason)}"),
        ];
        return new MarkTooltip(NameOf(cast.Ability), string.Join('\n', lines));
    }

    private static string Words(DangerReason reason) => reason switch
    {
        DangerReason.KillingBlow => "killing blow in this Run",
        DangerReason.NearDeath => "caused a Near-death in this Run",
        _ => throw new InvalidOperationException($"Unhandled danger reason {reason}"),
    };

    // Where a cast's mark ends: its icon, or its cast bar when that is longer.
    private static LogTime EndOf(EnemyAbilityCast cast, TimeSpan markWidth) => LogTime.Max(cast.Time + markWidth, cast.End ?? cast.Time);

    // A little either side of the mark still counts, so a thin one isn't hard to hit.
    private static bool Covers(EnemyAbilityCast cast, LogTime time, TimeSpan markWidth) =>
        time >= cast.Time - (markWidth / 6) && time <= EndOf(cast, markWidth) + (markWidth / 6);

    // Each cast takes the first line free when it begins; with none free, the one that frees up soonest.
    private ImmutableArray<StackedCast> Stack(TimeSpan markWidth)
    {
        var ends = new LogTime[Tracks];
        var stacked = ImmutableArray.CreateBuilder<StackedCast>(_onRow.Length);
        foreach (var cast in _onRow)
        {
            var track = Array.FindIndex(ends, end => end <= cast.Time);
            if (track < 0)
            {
                track = Array.IndexOf(ends, ends.Min());
            }

            ends[track] = EndOf(cast, markWidth);
            stacked.Add(new StackedCast(cast, track));
        }

        return stacked.MoveToImmutable();
    }
}
