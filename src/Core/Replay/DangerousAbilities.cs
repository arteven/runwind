using System.Collections.Immutable;

namespace Runwind.Core.Replay;

/// <summary>
/// What the danger rules' flags come to for a Run's casts. A flagged id is every cast of that id; and where it is
/// the id of damage, as a hit's is when the cast that caused it has another, it is also every cast of the same spell
/// name from an enemy that dealt it. The match uses the Log alone, and may find casts of several ids, or none.
/// </summary>
internal sealed class DangerousAbilities
{
    private readonly Dictionary<int, HashSet<DangerReason>> _byId = [];
    private readonly Dictionary<(int Caster, string Ability), HashSet<DangerReason>> _byName = [];

    public DangerousAbilities(IEnumerable<IDangerRule> rules, DangerContext context)
    {
        var dealers = Dealers(context.Events);
        foreach (var flag in rules.SelectMany(rule => rule.Flag(context)))
        {
            Add(_byId, flag.AbilityId, flag.Reason);
            foreach (var dealer in dealers[flag.AbilityId])
            {
                Add(_byName, dealer, flag.Reason);
            }
        }
    }

    /// <summary>Why <paramref name="cast"/> is dangerous, each reason once; empty when it is not.</summary>
    public ImmutableArray<DangerReason> ReasonsFor(EnemyCast cast) => ReasonsFor(cast.AbilityId, cast.CasterId, cast.Ability);

    /// <summary>
    /// Why the ability is dangerous as <paramref name="source"/> uses it, whether a cast or the debuff it leaves; each
    /// reason once, empty when it is not.
    /// </summary>
    public ImmutableArray<DangerReason> ReasonsFor(int abilityId, int source, string ability) =>
    [
        .. _byId.GetValueOrDefault(abilityId, [])
            .Union(_byName.GetValueOrDefault((source, ability), []))
            .Order(),
    ];

    // Who did damage with each ability id, and what the Log calls it.
    private static ILookup<int, (int Caster, string Ability)> Dealers(CombatEvents events) => events.Hits
        .Select(hit => (hit.AbilityId, hit.SourceId, hit.Ability))
        .Concat(events.Damage.Select(damage => (damage.AbilityId, damage.SourceId, damage.Ability)))
        .Concat(events.Deaths.Select(death => (death.AbilityId, death.SourceId, death.Ability)))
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
