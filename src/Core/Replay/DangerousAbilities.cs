using System.Collections.Immutable;

namespace Runwind.Core.Replay;

/// <summary>
/// What the danger rules' flags come to for a Run's casts and debuffs. A flagged id is every cast of that id; and where it
/// is the id of damage or of a debuff, as a hit's is when the cast that caused it has another, it is also every cast of the
/// same spell name from an enemy that dealt it. The match uses the Log alone, and may find casts of several ids, or none.
/// What has only flags that corroborate (<see cref="DangerFlag.OnlyCorroborates"/>) is not dangerous.
/// </summary>
internal sealed class DangerousAbilities
{
    private readonly Dictionary<int, HashSet<DangerReason>> _byId = [];
    private readonly Dictionary<(int Caster, string Ability), HashSet<DangerReason>> _byName = [];

    // Why the casts of each name from each caster are dangerous: what a debuff they leave is dangerous for too.
    private readonly Dictionary<(int Caster, string Ability), HashSet<DangerReason>> _byCast = [];

    // The reasons some rule gave as too weak on their own.
    private readonly HashSet<DangerReason> _corroborating = [];

    // The ids each enemy dealt damage or left a debuff with, under each spell name.
    private readonly ILookup<(int Caster, string Ability), int> _dealtAs;

    public DangerousAbilities(IEnumerable<IDangerRule> rules, DangerContext context)
    {
        var dealers = Dealers(context.Events);
        _dealtAs = dealers
            .SelectMany(ids => ids.Select(dealer => (Dealer: dealer, Id: ids.Key)))
            .ToLookup(dealt => dealt.Dealer, dealt => dealt.Id);
        foreach (var flag in rules.SelectMany(rule => rule.Flag(context)))
        {
            if (flag.OnlyCorroborates)
            {
                _corroborating.Add(flag.Reason);
            }

            Add(_byId, flag.AbilityId, flag.Reason);
            foreach (var dealer in dealers[flag.AbilityId])
            {
                Add(_byName, dealer, flag.Reason);
            }
        }

        foreach (var cast in context.Events.EnemyCasts.Where(cast => cast.Ability.Length > 0))
        {
            foreach (var reason in Flagged(cast.AbilityId, cast.CasterId, cast.Ability))
            {
                Add(_byCast, (cast.CasterId, cast.Ability), reason);
            }
        }
    }

    /// <summary>Why <paramref name="cast"/> is dangerous, each reason once; empty when it is not.</summary>
    public ImmutableArray<DangerReason> ReasonsFor(EnemyCast cast) => Counted(Flagged(cast.AbilityId, cast.CasterId, cast.Ability));

    /// <summary>
    /// The ids <paramref name="cast"/>'s spell goes by in this Run: its own, and those of the same name its caster dealt
    /// damage or left a debuff with.
    /// </summary>
    public IEnumerable<int> IdsOf(EnemyCast cast) => _dealtAs[(cast.CasterId, cast.Ability)].Prepend(cast.AbilityId).Distinct();

    /// <summary>
    /// Why the ability behind <paramref name="debuff"/> is dangerous, each reason once; empty when it is not. Its own id may
    /// be flagged, or the Enemy ability that left it: the casts of the same name from the same caster.
    /// </summary>
    public ImmutableArray<DangerReason> ReasonsFor(PlayerDebuff debuff) => Counted(
        Flagged(debuff.AbilityId, debuff.SourceId, debuff.Ability)
            .Union(_byCast.GetValueOrDefault((debuff.SourceId, debuff.Ability), [])));

    // Every rule's flag, whether or not it is enough on its own.
    private IEnumerable<DangerReason> Flagged(int abilityId, int source, string ability) =>
        _byId.GetValueOrDefault(abilityId, []).Union(_byName.GetValueOrDefault((source, ability), []));

    // Flags that only corroborate are no reasons without one that doesn't.
    private ImmutableArray<DangerReason> Counted(IEnumerable<DangerReason> flagged)
    {
        ImmutableArray<DangerReason> reasons = [.. flagged.Order()];
        return reasons.All(_corroborating.Contains) ? [] : reasons;
    }

    // Who did damage or left a debuff with each ability id, and what the Log calls it.
    private static ILookup<int, (int Caster, string Ability)> Dealers(CombatEvents events) => events.Hits
        .Select(hit => (hit.AbilityId, hit.SourceId, hit.Ability))
        .Concat(events.Damage.Select(damage => (damage.AbilityId, damage.SourceId, damage.Ability)))
        .Concat(events.Deaths.Select(death => (death.AbilityId, death.SourceId, death.Ability)))
        .Concat(events.Debuffs.Select(debuff => (debuff.AbilityId, debuff.SourceId, debuff.Ability)))
        .Where(dealt => dealt.Ability.Length > 0)
        .Distinct()
        .ToLookup(dealt => dealt.AbilityId, dealt => (dealt.SourceId, dealt.Ability));

    private static void Add<TKey>(Dictionary<TKey, HashSet<DangerReason>> reasons, TKey key, DangerReason reason)
        where TKey : notnull
    {
        if (!reasons.TryGetValue(key, out var found))
        {
            reasons[key] = found = [];
        }

        found.Add(reason);
    }
}
