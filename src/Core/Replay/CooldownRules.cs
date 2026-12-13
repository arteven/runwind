using System.Collections.Immutable;
using Runwind.Core.GameData;
using Runwind.Core.Time;

namespace Runwind.Core.Replay;

/// <summary>
/// What makes a press a cooldown mark: game data lists its ability as a defensive, external, healing or raid cooldown, and it takes
/// at least the threshold to come back. One rule for every mark: the compact lanes' defensives and externals, and the
/// healer's cooldown rows. Pure.
/// </summary>
internal sealed class CooldownRules
{
    // A buff belongs to a press that began a little before it, or while the press's own cast bar ran, and ends a little after.
    private static readonly TimeSpan BuffBefore = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan BuffAfter = TimeSpan.FromSeconds(2);

    private readonly GameDataCatalog _catalog;
    private readonly CooldownThreshold _threshold;
    private readonly ILookup<(int Source, int Ability), PlayerBuff> _buffs;

    public CooldownRules(GameDataCatalog catalog, CooldownThreshold threshold, CombatEvents events)
    {
        _catalog = catalog;
        _threshold = threshold;
        _buffs = events.Buffs.ToLookup(buff => (buff.SourceId, buff.AbilityId));
    }

    /// <summary>
    /// The press made a cooldown mark if it is one: with its category, and how long what it did lasted, by the buffs the
    /// players it was cast by put on anyone. Any other press as it is.
    /// </summary>
    /// <param name="casters">The Log's ids of the player the press is of.</param>
    public PlayerPress Mark(PlayerPress press, IReadOnlySet<int> casters)
    {
        if (!Counts(press.AbilityId, out var ability))
        {
            return press;
        }

        var (from, to) = (press.Time - BuffBefore, press.Time + press.CastTime + BuffAfter);
        var effect = casters
            .SelectMany(caster => Ids(ability, press.AbilityId).SelectMany(id => _buffs[(caster, id)]))
            .Where(buff => buff.Start >= from && buff.Start <= to)
            .Select(buff => buff.End - press.Time)
            .DefaultIfEmpty(TimeSpan.Zero)
            .Max();
        return press with { Cooldown = ability.Category, Effect = effect };
    }

    /// <summary>
    /// What the players <paramref name="receivers"/> were given by others: the buffs of externals and raid cooldowns that went
    /// on them, which someone not of them put there.
    /// </summary>
    /// <param name="names">The players' names by the Log's ids.</param>
    public ImmutableArray<ReceivedCooldown> Received(CombatEvents events, IReadOnlySet<int> receivers, IReadOnlyDictionary<int, string> names)
    {
        var received = ImmutableArray.CreateBuilder<ReceivedCooldown>();
        foreach (var buff in events.Buffs)
        {
            if (receivers.Contains(buff.PlayerId)
                && !receivers.Contains(buff.SourceId)
                && Counts(buff.AbilityId, out var ability)
                && ability.Category is AbilityCategory.External or AbilityCategory.Raid)
            {
                received.Add(new ReceivedCooldown(buff.Start, buff.End, names.GetValueOrDefault(buff.SourceId, string.Empty), buff.AbilityId, buff.Ability, ability.Category));
            }
        }

        return received.ToImmutable();
    }

    /// <summary>The ids of the abilities game data lists as cooldowns among those of <paramref name="events"/>' buffs and casts.</summary>
    public bool Counts(int abilityId, out PlayerAbility ability)
    {
        ability = null!;
        if (abilityId <= 0 || _catalog.Ability(abilityId) is not { } found || !_threshold.Reaches(_catalog.CooldownOf(found)))
        {
            return false;
        }

        ability = found;
        return true;
    }

    // The ids the Log may know a cooldown's effect by: the id of the press, its cast, and its aura.
    private static IEnumerable<int> Ids(PlayerAbility ability, int pressed) =>
        new[] { pressed, ability.SpellId, ability.BuffId }.Where(id => id != 0).Distinct();
}
