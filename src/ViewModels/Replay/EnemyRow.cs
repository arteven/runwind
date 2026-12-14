using System.Collections.Immutable;
using Runwind.Core.GameData;
using Runwind.Core.Replay;
using Runwind.Core.Settings;
using Runwind.Core.Time;

namespace Runwind.ViewModels.Replay;

/// <summary>
/// The Enemy row's casts after its view filter, and where each is on the row. Expanded on a Pull, that Pull's casts
/// are on its ability rows and every other one stays on the row itself, so each is drawn once.
/// </summary>
public sealed class EnemyRow
{
    // The casts drawn on the row itself, and those on the ability rows under it.
    private readonly ImmutableArray<EnemyAbilityCast> _onRow;
    private readonly ImmutableArray<EnemyAbilityCast> _onAbilityRows;
    private readonly ImmutableDictionary<int, GameSpell> _spells;

    /// <param name="casts">Every cast of the model, in time order.</param>
    /// <param name="showAll">"Show all casts": the danger rule is ignored.</param>
    /// <param name="expandedOn">The Pull the row is expanded on, null when it has no ability rows.</param>
    /// <param name="spells">What game data says of the abilities, none without it.</param>
    /// <param name="hidden">The spells hidden everywhere: their casts are left out, also with <paramref name="showAll"/>.</param>
    public EnemyRow(ImmutableArray<EnemyAbilityCast> casts, bool showAll, Pull? expandedOn = null, ImmutableDictionary<int, GameSpell>? spells = null, IReadOnlyCollection<SpellKey>? hidden = null)
    {
        _spells = spells ?? ImmutableDictionary<int, GameSpell>.Empty;
        var hiddenSpells = hidden?.ToHashSet() ?? [];
        Casts = [.. casts.Where(cast => (showAll || cast.ShowsByDefault) && !hiddenSpells.Contains(SpellKeys.Of(cast)))];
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

    /// <summary>How many ability rows the Pull with the most abilities shown would have.</summary>
    public int MostAbilitiesOfAPull => Casts
        .Where(cast => cast.Pull is not null)
        .GroupBy(cast => cast.Pull!.Number, cast => cast.Ability)
        .Select(pull => pull.Distinct().Count())
        .DefaultIfEmpty()
        .Max();

    /// <summary>The casts drawn on the row itself, in time order: every one but those on the ability rows.</summary>
    public ImmutableArray<EnemyAbilityCast> OnRow => _onRow;

    /// <summary>The casts on one ability's row, in time order.</summary>
    public IEnumerable<EnemyAbilityCast> OnAbilityRow(string ability) => _onAbilityRows.Where(cast => cast.Ability == ability);

    /// <summary>The name of an ability as the row writes it.</summary>
    public static string NameOf(string ability) => ability.Length > 0 ? ability : "Unknown ability";

    public MarkTooltip TooltipOf(EnemyAbilityCast cast)
    {
        var caster = cast.Caster.Length > 0 ? cast.Caster : "Unknown enemy";
        IEnumerable<string> lines =
        [
            ReplayTime.Clock(cast.Time),
            cast.Target.Length > 0 ? $"{caster} → {cast.Target}" : caster,
            .. cast.IsInterrupted ? ["Interrupted"] : Array.Empty<string>(),
            .. cast.Dangers.Select(reason => $"Dangerous: {DangerWords.Of(reason)}"),
            .. EnemyDetailWords.Of(cast.Details),
        ];
        var spell = _spells.GetValueOrDefault(cast.Cast.AbilityId);
        // An interrupted cast's bar stopped short of the cast time.
        var seen = cast.IsInterrupted ? null : cast.End - cast.Time;
        return new MarkTooltip(NameOf(cast.Ability), string.Join('\n', lines.Concat(SpellWords.Facts(spell, withCastTime: true, seen))))
        {
            Description = SpellWords.Description(spell),
        };
    }
}
