using System.Collections.Immutable;
using Runwind.Core.GameData;
using Runwind.Core.Time;

namespace Runwind.Core.Replay;

/// <summary>What an interrupt or dispel took off whom. Names are empty when the Log has none.</summary>
public sealed record Removal(string What, string From);

/// <summary>
/// One mark's worth of what a player pressed: presses of the same ability close together are one. <paramref name="Time"/>
/// is when the first began. <paramref name="Ability"/> is a name, empty when the Log has none.
/// </summary>
public sealed record PlayerPress(LogTime Time, string Ability)
{
    /// <summary>The Log's id of the ability of the first press, or 0 when the Log has none.</summary>
    public int AbilityId { get; init; }

    /// <summary>Who the first press was on, empty for nobody.</summary>
    public string Target { get; init; } = string.Empty;

    /// <summary>How long the first press's cast bar ran; zero for an instant one.</summary>
    public TimeSpan CastTime { get; init; }

    /// <summary>
    /// How many casts this mark stands for. 0 for an interrupt or dispel the Log gives no cast of the player's own for,
    /// as of a pet's.
    /// </summary>
    public int Casts { get; init; }

    /// <summary>
    /// What it is for: an interrupt or a dispel when it was one, and otherwise what game data lists its ability as,
    /// however soon that comes back. Null for what game data doesn't list, and for every press without it.
    /// </summary>
    public AbilityCategory? Category { get; init; }

    /// <summary>Whether any cast of its spell in this Run, by anyone, was on a party member.</summary>
    public bool OnParty { get; init; }

    /// <summary>
    /// What kind of cooldown it is, when it is one: its ability is listed by game data as a defensive, external, healing or
    /// raid cooldown and takes at least the model's cooldown threshold to come back. Null for any other press.
    /// </summary>
    public AbilityCategory? Cooldown { get; init; }

    /// <summary>How long a cooldown takes to come back, as game data has it. Zero for a press that is no cooldown.</summary>
    public TimeSpan CooldownLength { get; init; }

    /// <summary>
    /// How long what a cooldown did lasted, from the moment of the press: the longest of the buffs it put on anyone. Zero for a
    /// press that is no cooldown, or one with no buff in the Log.
    /// </summary>
    public TimeSpan Effect { get; init; }

    /// <summary>The casts it stopped.</summary>
    public ImmutableArray<Removal> Interrupted { get; init; } = [];

    /// <summary>The buffs and debuffs it removed.</summary>
    public ImmutableArray<Removal> Dispelled { get; init; } = [];

    /// <summary>
    /// Whether its ability interrupts: it stopped a cast here or elsewhere in this Run. So a press that stopped
    /// nothing is known to be a missed interrupt.
    /// </summary>
    public bool IsInterrupt { get; init; }

    /// <summary>Whether it is an interrupt that stopped nothing.</summary>
    public bool IsMissedInterrupt => IsInterrupt && Interrupted.IsEmpty;
}

/// <summary>
/// A cooldown of someone else that a party member received: an external, or a raid cooldown, whose buff went on them.
/// <paramref name="Source"/> is the name of the player who cast it, and <paramref name="Ability"/> is a name, empty when the
/// Log has none. The caster's lane has the press itself, as given.
/// </summary>
public sealed record ReceivedCooldown(LogTime Time, LogTime End, string Source, int AbilityId, string Ability, AbilityCategory Category);

/// <summary>A debuff on a party member, with why the ability behind it is dangerous in this Run, if it is.</summary>
public sealed record LaneDebuff(PlayerDebuff Debuff, ImmutableArray<DangerReason> Dangers)
{
    /// <summary>The name of the player who dispelled it, empty when nobody did.</summary>
    public string DispelledBy { get; init; } = string.Empty;

    /// <summary>How it can be dispelled, as game data says; none without it.</summary>
    public DispelType Dispel { get; init; }

    /// <summary>Whether the Debuffs row shows it: it can be dispelled, or its ability is dangerous.</summary>
    public bool ShowsByDefault => Dispel != DispelType.None || !Dangers.IsEmpty;
}

/// <summary>How full a player's mana was at a moment, from 0 to 1.</summary>
public sealed record ManaPoint(LogTime Time, double Fraction);

/// <summary>What <see cref="RunModel.Build"/> puts on a lane beside its deaths and Near-deaths. Pure.</summary>
internal static class LaneDetails
{
    /// <summary>Presses of one ability this close to the first of them are one mark.</summary>
    public static readonly TimeSpan SamePress = TimeSpan.FromSeconds(1.5);

    // A debuff comes off with the dispel that removed it, give or take the Log's own timing.
    private static readonly TimeSpan DispelSlack = TimeSpan.FromSeconds(1);

    /// <summary>
    /// The presses of the player with the Log ids <paramref name="ids"/>: their casts, each with what it interrupted or
    /// dispelled. What a totem did, however often it pulsed, is on the cast that placed it, which the Log gives the
    /// totem's name. An interrupt or dispel no cast accounts for (a pet's) is a press of its own.
    /// </summary>
    /// <param name="interrupts">The names of the abilities that interrupted something in the Run.</param>
    /// <param name="onParty">The spells cast on a party member somewhere in the Run (see <see cref="SpellsOnParty"/>).</param>
    /// <param name="cooldowns">What says which presses are cooldowns and what each ability is for; none for no game data.</param>
    public static ImmutableArray<PlayerPress> Presses(
        CombatEvents events,
        IReadOnlySet<int> ids,
        IReadOnlySet<string> interrupts,
        IReadOnlySet<(string Ability, int Id)> onParty,
        CooldownRules? cooldowns = null)
    {
        var presses = events.PlayerCasts
            .Where(cast => ids.Contains(cast.PlayerId))
            .OrderBy(cast => cast.Time)
            .Select(cast => new PlayerPress(cast.Time, cast.Ability) { AbilityId = cast.AbilityId, Target = cast.Target, CastTime = cast.CastTime, Casts = 1 })
            .Select(press => cooldowns?.Mark(press, ids) ?? press)
            .ToList();
        var named = presses.Select((press, index) => (press, index)).ToLookup(item => item.press.Ability, item => item.index);

        foreach (var done in events.InterruptsAndDispels.Where(done => ids.Contains(done.PlayerId)).OrderBy(done => done.Time))
        {
            var removal = new Removal(done.Removed, done.From);

            // How far the event is from when the cast went off: the nearest cast of the name, near enough.
            TimeSpan Off(int index) => (done.Time - (presses[index].Time + presses[index].CastTime)).Duration();

            // A totem's pulses come long after its cast, so the last cast of its name by then is theirs, however long ago.
            var by = done.Pet.Length == 0 ? [] : named[done.Pet].Where(index => presses[index].Time <= done.Time).TakeLast(1).ToList();
            if (by.Count == 0 && done.Ability.Length > 0)
            {
                by = named[done.Ability].Where(index => Off(index) <= SamePress).OrderBy(Off).Take(1).ToList();
            }

            if (by.Count > 0)
            {
                presses[by[0]] = With(presses[by[0]], done.Kind, removal);
            }
            else
            {
                presses.Add(With(new PlayerPress(done.Time, done.Ability) { AbilityId = done.AbilityId }, done.Kind, removal));
            }
        }

        return
        [
            .. Collapse(presses, interrupts).Select(press => press with
            {
                OnParty = onParty.Contains(SpellOf(press.Ability, press.AbilityId)),

                // What it did says more than what it is listed as. Without game data no press is told apart.
                Category = cooldowns is null ? null
                    : !press.Dispelled.IsEmpty ? AbilityCategory.Dispel
                    : press.IsInterrupt ? AbilityCategory.Interrupt
                    : press.Category,
            }),
        ];
    }

    /// <summary>The spells some cast of which in this Run was on one of the party, by name.</summary>
    public static IReadOnlySet<(string Ability, int Id)> SpellsOnParty(CombatEvents events, IEnumerable<string> party)
    {
        var members = party.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return events.PlayerCasts
            .Where(cast => members.Contains(cast.Target))
            .Select(cast => SpellOf(cast.Ability, cast.AbilityId))
            .ToHashSet();
    }

    // Which spell: its name, and an ability with no name is told apart by its id.
    private static (string Ability, int Id) SpellOf(string ability, int abilityId) => (ability, ability.Length > 0 ? 0 : abilityId);

    private static PlayerPress With(PlayerPress press, InterruptOrDispelKind kind, Removal removal) => kind switch
    {
        InterruptOrDispelKind.Interrupt => press with { Interrupted = press.Interrupted.Add(removal) },
        InterruptOrDispelKind.Dispel => press with { Dispelled = press.Dispelled.Add(removal) },
        _ => throw new InvalidOperationException($"Unhandled kind {kind}"),
    };

    // The same ability within SamePress of the first press of a mark is that mark. Counting from the first, not the
    // last, keeps a long run of one ability from becoming a single mark.
    private static ImmutableArray<PlayerPress> Collapse(List<PlayerPress> presses, IReadOnlySet<string> interrupts)
    {
        var marks = new List<PlayerPress>(presses.Count);
        var latest = new Dictionary<(string Ability, int Id), int>();
        foreach (var press in presses.OrderBy(press => press.Time))
        {
            var key = SpellOf(press.Ability, press.AbilityId);
            if (latest.TryGetValue(key, out var index) && press.Time - marks[index].Time <= SamePress)
            {
                var mark = marks[index];
                marks[index] = mark with
                {
                    Casts = mark.Casts + press.Casts,
                    Interrupted = mark.Interrupted.AddRange(press.Interrupted),
                    Dispelled = mark.Dispelled.AddRange(press.Dispelled),
                };
                continue;
            }

            latest[key] = marks.Count;
            marks.Add(press);
        }

        return [.. marks.Select(mark => mark with { IsInterrupt = !mark.Interrupted.IsEmpty || interrupts.Contains(mark.Ability) })];
    }

    /// <summary>The debuffs on the player with the Log ids <paramref name="ids"/>, in the order they went on.</summary>
    public static ImmutableArray<LaneDebuff> Debuffs(
        CombatEvents events,
        IReadOnlySet<int> ids,
        DangerousAbilities dangers,
        IReadOnlyDictionary<int, string> players,
        IReadOnlyDictionary<int, GameSpell> spells)
    {
        var dispels = events.InterruptsAndDispels
            .Where(done => done.Kind == InterruptOrDispelKind.Dispel && ids.Contains(done.FromId))
            .ToLookup(done => done.RemovedId);
        return
        [
            .. events.Debuffs
                .Where(debuff => ids.Contains(debuff.PlayerId))
                .OrderBy(debuff => debuff.Start)
                .Select(debuff => new LaneDebuff(debuff, dangers.ReasonsFor(debuff))
                {
                    Dispel = spells.TryGetValue(debuff.AbilityId, out var spell) ? spell.Dispel : DispelType.None,
                    DispelledBy = dispels[debuff.AbilityId]
                        .Where(done => (done.Time - debuff.End).Duration() <= DispelSlack)
                        .Select(done => players.GetValueOrDefault(done.PlayerId, string.Empty))
                        .FirstOrDefault(string.Empty),
                }),
        ];
    }

    /// <summary>
    /// The mana of the player with the Log ids <paramref name="ids"/> over the Run, when mana is what they use: what
    /// more than half of their casts were made with. A druid who shifts now and then, a tank or a rogue has none.
    /// </summary>
    public static ImmutableArray<ManaPoint> Mana(CombatEvents events, IReadOnlySet<int> ids)
    {
        var readings = events.Resources.Where(reading => ids.Contains(reading.PlayerId)).OrderBy(reading => reading.Time).ToList();
        ImmutableArray<ManaPoint> mana = [.. readings.Where(reading => reading.Mana is not null).Select(reading => new ManaPoint(reading.Time, reading.Mana!.Value))];
        return mana.Length * 2 > readings.Count ? mana : [];
    }
}
