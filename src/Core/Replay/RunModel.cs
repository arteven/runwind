using System.Collections.Immutable;
using Runwind.Core.GameData;
using Runwind.Core.Runs;
using Runwind.Core.Time;

namespace Runwind.Core.Replay;

/// <summary>What kind of Pull: the fight with a boss, or trash.</summary>
public enum PullKind
{
    Trash,
    Boss,
}

/// <summary>One Pull of the Run, numbered from 1 in the order they began, with the enemy actors the Log lists for it.</summary>
public sealed record Pull(int Number, PullKind Kind, string Name, LogTime Start, LogTime End, ImmutableArray<EnemyActor> Actors)
{
    public TimeSpan Length => End - Start;
}

/// <summary>Something <see cref="RunModel.Build"/> found wrong with its input and worked around, so the caller can log it.</summary>
/// <param name="Count">How many items it affected.</param>
public sealed record BuildWarning(string Message, int Count);

/// <summary>
/// Everything the Replay knows about a Run, derived from its facts and its Log. Immutable: a new one
/// replaces the old whole, and it is never stored (ADR 0001).
/// </summary>
/// <param name="Party">One lane for each member of the Run's roster, in roster order.</param>
/// <param name="Spikes">When the party took heavy damage all at once, in time order, near ones merged.</param>
/// <param name="NearDeathAt">The threshold the Near-deaths in <paramref name="Party"/> were found with.</param>
public sealed record RunModel(
    string Dungeon,
    int Level,
    Outcome Outcome,
    LogTime End,
    ImmutableArray<Pull> Pulls,
    ImmutableArray<PartyLane> Party,
    ImmutableArray<Spike> Spikes,
    NearDeathThreshold NearDeathAt,
    ImmutableArray<BuildWarning> Warnings)
{
    /// <summary>
    /// Damage this close together belongs to the same low stretch of health, which is one Near-death at its
    /// lowest point. A death this soon after a hit makes that hit the run-up to it, not a Near-death.
    /// </summary>
    public static readonly TimeSpan LowStretchGap = TimeSpan.FromSeconds(5);

    /// <summary>
    /// How far outside a Pull's marked start and end a cast still belongs to it: enemies are casting as the Pull
    /// is engaged, and finish as it ends.
    /// </summary>
    public static readonly TimeSpan PullEdgeSlack = TimeSpan.FromSeconds(1.5);

    /// <summary>The threshold the cooldown marks in <see cref="Party"/> were found with.</summary>
    public CooldownThreshold CooldownFrom { get; init; } = CooldownThreshold.Default;

    /// <summary>Every cast of an Enemy ability in the Run, in the order they began, whether or not it shows by default.</summary>
    public ImmutableArray<EnemyAbilityCast> EnemyCasts { get; init; } = [];

    /// <summary>When the party had Lust, in time order. Only game data tells: without it there are none.</summary>
    public ImmutableArray<LustWindow> LustWindows { get; init; } = [];

    /// <summary>
    /// What the game data that went into the model can tell. Without danger flags only the Log says which abilities
    /// are dangerous, and without cooldown categories no press is a cooldown.
    /// </summary>
    public GameDataKinds GameData { get; init; }

    /// <summary>What game data says of the abilities this Run has in it, by the Log's ids.</summary>
    public ImmutableDictionary<int, GameSpell> Spells { get; init; } = ImmutableDictionary<int, GameSpell>.Empty;

    /// <summary>The icons of the abilities the Log names, by their ids: what the Replay fetches and marks draw.</summary>
    public ImmutableDictionary<int, IconName> Icons { get; init; } = ImmutableDictionary<int, IconName>.Empty;

    /// <summary>
    /// The model of a Run. Pure: the same input always gives an equal model, and it reads no file,
    /// clock or setting, so it can run on any thread. Pulls come out in the order they began, with
    /// the ones that make no sense (they end before they start, or lie outside the Log) left out
    /// and reported in <see cref="Warnings"/>.
    /// </summary>
    /// <param name="catalog">Game data, when it has been downloaded; whatever of it there is.</param>
    /// <param name="nearDeathAt">How low health must fall to be a Near-death. The default when null. A model parameter, not a view filter: a new one needs a new model.</param>
    /// <param name="cooldownFrom">How long an ability must take to come back for its presses to be cooldown marks. The default when null. A model parameter too.</param>
    /// <param name="dangerRules">What makes an Enemy ability dangerous. With none, nothing is.</param>
    public static RunModel Build(
        RunFacts facts,
        CombatEvents events,
        GameDataCatalog? catalog,
        NearDeathThreshold? nearDeathAt = null,
        IEnumerable<IDangerRule>? dangerRules = null,
        CooldownThreshold? cooldownFrom = null)
    {
        var threshold = nearDeathAt ?? NearDeathThreshold.Default;
        var cooldownThreshold = cooldownFrom ?? CooldownThreshold.Default;
        var warnings = new List<BuildWarning>();
        var kept = new List<CombatPull>();
        var unusable = 0;
        foreach (var pull in events.Pulls)
        {
            if (pull.End <= pull.Start || pull.Start < LogTime.Zero || pull.Start >= events.End)
            {
                unusable++;
                continue;
            }

            kept.Add(pull with { End = LogTime.Min(pull.End, events.End) });
        }

        if (unusable > 0)
        {
            warnings.Add(new BuildWarning("Pulls with no usable time were left out", unusable));
        }

        var pulls = kept
            .OrderBy(pull => pull.Start)
            .ThenBy(pull => pull.End)
            .Select((pull, index) => new Pull(index + 1, pull.IsBoss ? PullKind.Boss : PullKind.Trash, pull.Name, pull.Start, pull.End, pull.Actors))
            .ToImmutableArray();

        var party = facts.Roster.Select(member => Lane(member, events, threshold)).ToImmutableArray();
        var nameless = party.Count(lane => lane.Gap == LaneGap.NoPlayerNames);
        if (nameless > 0)
        {
            warnings.Add(new BuildWarning("The Log holds no player names, so there are no deaths or Near-deaths", nameless));
        }

        var unnamed = party.Count(lane => lane.Gap == LaneGap.NotInLog);
        if (unnamed > 0)
        {
            warnings.Add(new BuildWarning("Party members the Log does not name have no deaths or Near-deaths", unnamed));
        }

        var dangers = new DangerousAbilities(dangerRules ?? [], new DangerContext(events, party, catalog) { MapId = facts.MapId });
        var abilityIds = AbilityIdsIn(events, catalog);
        var spells = SpellsIn(abilityIds, catalog);
        var cooldowns = catalog is not null && catalog.Provides.HasFlag(GameDataKinds.CooldownCategories) ? new CooldownRules(catalog, cooldownThreshold, events) : null;
        party = WithDetails(party, events, dangers, spells, cooldowns);
        var casts = events.EnemyCasts
            .OrderBy(cast => cast.Time)
            .Select(cast => new EnemyAbilityCast(cast, PullOf(pulls, cast), dangers.ReasonsFor(cast)) { Details = DetailsOf(catalog, dangers.IdsOf(cast), facts.MapId) })
            .ToImmutableArray();

        return new RunModel(facts.Dungeon, facts.Level, facts.Outcome, events.End, pulls, party, SpikeRule.Find(events), threshold, [.. warnings])
        {
            EnemyCasts = casts,
            LustWindows = LustRule.Find(events, catalog),
            CooldownFrom = cooldownThreshold,
            GameData = catalog?.Provides ?? GameDataKinds.None,
            Spells = spells,
            Icons = IconsOf(events, abilityIds, catalog),
        };
    }

    // What the catalog knows of the abilities the Run has in it: the model keeps that much of it and no more.
    private static ImmutableDictionary<int, GameSpell> SpellsIn(HashSet<int> ids, GameDataCatalog? catalog)
    {
        if (catalog is null)
        {
            return ImmutableDictionary<int, GameSpell>.Empty;
        }

        var known = ImmutableDictionary.CreateBuilder<int, GameSpell>();
        foreach (var id in ids)
        {
            if (id > 0 && catalog.Spell(id) is { } spell)
            {
                known[id] = spell;
            }
        }

        return known.ToImmutable();
    }

    // The Log's icons, and the game data's for the abilities it names none for: a Log of Runwind's own, a combat log, holds
    // no icon names. The Log's wins where both name one.
    private static ImmutableDictionary<int, IconName> IconsOf(CombatEvents events, HashSet<int> ids, GameDataCatalog? catalog)
    {
        if (catalog is null)
        {
            return events.Icons;
        }

        var icons = events.Icons.ToBuilder();
        foreach (var id in ids.Where(id => id > 0 && !icons.ContainsKey(id)))
        {
            if (catalog.IconOf(id) is { } icon)
            {
                icons[id] = icon;
            }
        }

        return icons.ToImmutable();
    }

    // The abilities the Run shows: what is cast, what hurts and kills, and the buffs of cooldowns.
    private static HashSet<int> AbilityIdsIn(CombatEvents events, GameDataCatalog? catalog)
    {
        var ids = new HashSet<int>(events.EnemyCasts.Select(cast => cast.AbilityId));
        ids.UnionWith(events.PlayerCasts.Select(cast => cast.AbilityId));
        ids.UnionWith(events.Debuffs.Select(debuff => debuff.AbilityId));
        ids.UnionWith(events.Deaths.Select(death => death.AbilityId));
        ids.UnionWith(events.Hits.Select(hit => hit.AbilityId));

        // The buffs of cooldowns are the ones a lane draws, so the ones game data lists as such: the rest are too many to keep.
        if (catalog is not null)
        {
            ids.UnionWith(events.Buffs.Select(buff => buff.AbilityId).Where(id => catalog.Ability(id)?.Category.CanBeCooldown() == true));
        }

        return ids;
    }

    // What the catalog's enemies say of a cast's spell, under every id it goes by: catalogues list some spells by the id of
    // their cast and others by the id of their damage or debuff.
    private static EnemyAbilityDetails? DetailsOf(GameDataCatalog? catalog, IEnumerable<int> ids, int mapId) => catalog is null
        ? null
        : EnemyAbilityDetails.Merge(ids.Select(id => catalog.EnemyAbility(id, mapId)).OfType<EnemyAbilityDetails>());

    // The Pull a cast belongs to, of those it falls in with their edges widened: one it is inside before any it is
    // only near. A boss's cast that is inside none is a boss Pull's, begun as the boss is engaged. Then the nearest,
    // the first of equals.
    private static Pull? PullOf(ImmutableArray<Pull> pulls, EnemyCast cast) =>
        pulls.Where(pull => Outside(pull, cast.Time) <= PullEdgeSlack)
            .MinBy(pull => (Outside(pull, cast.Time) > TimeSpan.Zero, !(cast.ByBoss && pull.Kind == PullKind.Boss), Outside(pull, cast.Time)));

    // How far before a Pull's start or after its end a time is; zero within the Pull.
    private static TimeSpan Outside(Pull pull, LogTime time) =>
        time < pull.Start ? pull.Start - time : time > pull.End ? time - pull.End : TimeSpan.Zero;

    // What each lane holds beside deaths and Near-deaths: what was pressed, the debuffs, the damage taken and the mana.
    private static ImmutableArray<PartyLane> WithDetails(ImmutableArray<PartyLane> party, CombatEvents events, DangerousAbilities dangers, ImmutableDictionary<int, GameSpell> spells, CooldownRules? cooldowns)
    {
        var interrupts = events.InterruptsAndDispels
            .Where(done => done.Kind == InterruptOrDispelKind.Interrupt)
            .Select(done => done.Ability)
            .Where(ability => ability.Length > 0)
            .ToHashSet(StringComparer.Ordinal);
        var players = events.Players.DistinctBy(player => player.Id).ToDictionary(player => player.Id, player => player.Name);
        var onParty = LaneDetails.SpellsOnParty(events, party.Select(lane => lane.Member.Name));
        return
        [
            .. party.Select(lane =>
            {
                var ids = IdsOf(lane.Member, events);
                return lane with
                {
                    Presses = LaneDetails.Presses(events, ids, interrupts, onParty, cooldowns),
                    Received = cooldowns?.Received(events, ids, players) ?? [],
                    Debuffs = LaneDetails.Debuffs(events, ids, dangers, players, spells),
                    Damage = [.. events.Damage.Where(damage => ids.Contains(damage.PlayerId)).OrderBy(damage => damage.Time)],
                    Mana = LaneDetails.Mana(events, ids),
                };
            }),
        ];
    }

    // The Log's ids for a party member: the roster names them, the Log's players carry the ids.
    private static HashSet<int> IdsOf(RosterMember member, CombatEvents events) => events.Players
        .Where(player => string.Equals(player.Name, member.Name, StringComparison.OrdinalIgnoreCase))
        .Select(player => player.Id)
        .ToHashSet();

    // A player's deaths, and the Near-deaths that did not end in one. The Log names players; the roster says which are the party.
    private static PartyLane Lane(RosterMember member, CombatEvents events, NearDeathThreshold threshold)
    {
        var ids = IdsOf(member, events);
        if (ids.Count == 0)
        {
            return new PartyLane(member, events.Players.IsEmpty ? LaneGap.NoPlayerNames : LaneGap.NotInLog, []);
        }

        var deaths = events.Deaths.Where(death => ids.Contains(death.PlayerId)).OrderBy(death => death.Time).ToList();
        var found = new List<PartyEvent>(deaths.Select(death => new PartyEvent.Death(member.Name, death.Time, death.Source, death.Ability) { AbilityId = death.AbilityId }));

        var low = events.Hits
            .Where(hit => ids.Contains(hit.PlayerId) && threshold.Reaches(hit.HitPoints, hit.MaxHitPoints))
            .OrderBy(hit => hit.Time)
            .ToList();
        for (var index = 0; index < low.Count; index++)
        {
            var hit = low[index];
            var dies = deaths.Any(death => death.Time >= hit.Time && death.Time <= hit.Time + LowStretchGap);
            if (!dies && IsLowestOfItsStretch(low, index, deaths))
            {
                found.Add(new PartyEvent.NearDeath(member.Name, hit.Time, hit.Source, hit.Ability, Math.Round(100.0 * hit.HealthFraction, 1)) { AbilityId = hit.AbilityId });
            }
        }

        return new PartyLane(member, LaneGap.None, [.. found.OrderBy(item => item.Time)]);
    }

    // The stretch of a hit is the damage around it that left health at or under its own, each within
    // LowStretchGap of the next and with no death between. Only the lowest of it, the first of equals, is a
    // moment of its own. The threshold has no part in this, so a higher one only ever adds Near-deaths.
    private static bool IsLowestOfItsStretch(List<PlayerHit> low, int index, List<PlayerDeath> deaths)
    {
        var hit = low[index];
        bool SameStretch(PlayerHit other, PlayerHit next) =>
            (next.Time - other.Time).Duration() <= LowStretchGap
            && !deaths.Any(death => death.Time >= LogTime.Min(other.Time, next.Time) && death.Time < LogTime.Max(other.Time, next.Time));

        // Backwards, the nearest hit at least as low decides it: an earlier one of the stretch wins.
        for (var before = index - 1; before >= 0; before--)
        {
            if (low[before].HealthFraction <= hit.HealthFraction)
            {
                if (SameStretch(low[before], hit))
                {
                    return false;
                }

                break;
            }
        }

        var last = hit;
        for (var after = index + 1; after < low.Count; after++)
        {
            if (low[after].HealthFraction > hit.HealthFraction)
            {
                continue;
            }

            if (!SameStretch(last, low[after]))
            {
                break;
            }

            if (low[after].HealthFraction < hit.HealthFraction)
            {
                return false;
            }

            last = low[after];
        }

        return true;
    }

    /// <summary>How long the Run lasts on the Replay's clock, counted from Key start.</summary>
    public TimeSpan Duration => End - LogTime.KeyStart;
}

