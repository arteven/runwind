namespace Runwind.Testing;

/// <summary>Hand-made Logs for tests and design-data states, in the shape Warcraft Logs answers.</summary>
public static class SampleLogs
{
    /// <summary>Run A's report in the design boards.</summary>
    public const string RunACode = "DesignReport0001";

    /// <summary>The fight of <see cref="RunACode"/> that is Run A.</summary>
    public const int RunAFight = 7;

    /// <summary>
    /// The Pulls of a dungeon with three bosses: nine trash Pulls and a boss Pull after each third of them,
    /// in milliseconds from <c>dungeonstart</c>. The first Pull starts 0:31 after Key start, inside the Replay's opening three minutes.
    /// </summary>
    public static IReadOnlyList<WarcraftLogsReportJson.DungeonPull> RunAPulls { get; } =
    [
        Trash("Pull 1", 40, 100),
        Trash("Pull 2", 350, 410),
        Trash("Pull 3", 420, 500),
        Boss("Hoardmonger", 2001, 540, 600),
        Trash("Pull 5", 640, 700),
        Trash("Pull 6", 710, 790),
        Trash("Pull 7", 800, 880),
        Boss("Sentinel of Winter", 2002, 930, 1010),
        Trash("Pull 9", 1050, 1120),
        Trash("Pull 10", 1130, 1200),
        Trash("Pull 11", 1210, 1290),
        Boss("Nalorakk", 2003, 1340, 1440),
    ];

    // The party's actor ids in the Log, in roster order: Tank1, Healer1, Dps1, Dps2, Dps3.
    private const int Tank = 1;
    private const int Healer = 2;
    private const int Dps2 = 4;

    // Enemies and what they cast.
    private const int Matriarch = 40;
    private const int Nalorakk = 41;
    private const int Smash = 9001;
    private const int Roar = 9002;
    private const int Rend = 9003;

    // Enemies and abilities that hurt nobody enough to matter, and the other two bosses.
    private const int Hoardmonger = 42;
    private const int Sentinel = 43;
    private const int Tender = 44;
    private const int Shoot = 9101;
    private const int Mend = 9102;
    private const int Stomp = 9103;
    private const int Torment = 9104;
    private const int Maul = 9105;

    // Debuffs that hurt nobody, so no rule of the Log's own flags them.
    private const int Hex = 9201;
    private const int Spores = 9202;
    private const int Sated = SampleGameData.Sated;

    // What the party presses, by the game's own ids.
    private const int Riptide = 61295;
    private const int HealingWave = 77472;
    private const int ChainHeal = 1064;
    private const int ChainLightning = 188443;
    private const int FlameShock = 188389;
    private const int HealingStreamTotem = 5394;
    private const int WindShear = 57994;
    private const int PurifySpirit = 77130;
    private const int CleansingTotem = 383013;
    private const int PoisonCleansing = 383015;
    private const int Mangle = 33917;
    private const int BearForm = 5487;
    private const int SkullBash = 106839;
    private const int Pummel = 6552;
    private const int Backstab = 53;

    // Cooldowns, by the game's ids: OmniCD lists each (see SampleGameData's companion, the committed excerpt).
    private const int SpiritLinkTotem = 98008;
    private const int SpiritLinkAura = 325174;
    private const int Barkskin = 22812;
    private const int SurvivalInstincts = 61336;
    private const int PainSuppression = 33206;
    private const int RallyingCry = 97462;
    private const int RallyingCryBuff = 97463;

    // The healer's totems: one dispels for them, the other puts Spirit Link on the party, under an aura id of its own.
    private const int Totem = 30;
    private const int LinkTotem = 31;
    private const int Dps1 = 3;

    /// <summary>
    /// What happens to the party in Run A, in milliseconds from <c>dungeonstart</c> like <see cref="RunAPulls"/>:
    /// the healer dies twice (in Pull 3 and to Sentinel of Winter), and goes under 10% four times on Nalorakk, the lowest
    /// at 4%; the tank goes to 9% once on trash. So there are 5 Near-deaths at 10% and 1 at 5%. Plenty of hits leave health well above.
    /// </summary>
    public static IReadOnlyList<WarcraftLogsReportJson.DamageTaken> RunADamage { get; } =
    [
        Hit(100, Tank, Matriarch, Smash, 85),
        Hit(360, Healer, Matriarch, Rend, 70),
        Hit(450, Tank, Matriarch, Smash, 9.5),
        Hit(480, Healer, Matriarch, Smash, 3),
        Hit(560, Dps2, Nalorakk, Roar, 60),
        Hit(960, Healer, Nalorakk, Roar, 1),
        Hit(1350, Healer, Nalorakk, Smash, 9),
        Hit(1370, Healer, Nalorakk, Roar, 8),
        Hit(1371, Healer, Nalorakk, Roar, 6.5),
        Hit(1395, Healer, Nalorakk, Rend, 7),
        Hit(1410, Healer, Nalorakk, Smash, 4),
        Hit(1430, Tank, Nalorakk, Smash, 40),
    ];

    /// <summary>
    /// Where Run A's party is hit hard, in seconds from <c>dungeonstart</c>: twenty places, 80 s apart from 0:51 on. At seven of
    /// them (the odd ones up to the thirteenth) the damage comes twice, 2 s apart, so 27 detected Spikes merge into 20.
    /// Neither healer death (481 s and 961 s) is in one.
    /// </summary>
    public static IReadOnlyList<double> RunASpikePlaces { get; } = [.. Enumerable.Range(0, 20).Select(index => 60.0 + (80 * index))];

    /// <summary>The places of <see cref="RunASpikePlaces"/> where the damage comes twice.</summary>
    public static IReadOnlyList<int> RunASpikesHitTwice { get; } = [1, 3, 5, 7, 9, 11, 13];

    /// <summary>
    /// The damage behind <see cref="RunASpikePlaces"/>: at each place every player loses 20% of their health a second for 5 s,
    /// which is 500 in a window, the hardest the Run has, and the windows at 500 are over 5% of those with damage, so it is the 95th percentile. It leaves them at 90%, so it makes no Near-death.
    /// </summary>
    public static IReadOnlyList<WarcraftLogsReportJson.DamageTaken> RunASpikeDamage { get; } =
    [
        .. RunASpikePlaces.SelectMany((place, index) => PartyDamage(place, index, 0)),
        .. RunASpikesHitTwice.SelectMany(index => PartyDamage(RunASpikePlaces[index] + 7, index, 1)),
    ];

    /// <summary>The deaths in Run A, timed like <see cref="RunADamage"/>: both are the healer's.</summary>
    public static IReadOnlyList<WarcraftLogsReportJson.Death> RunADeaths { get; } =
    [
        new(481_000, Healer, Matriarch, Smash),
        new(961_000, Healer, Nalorakk, Roar),
    ];

    /// <summary>
    /// What the enemies cast in Run A, timed like <see cref="RunAPulls"/>: 769 casts, 288 on the three boss Pulls,
    /// 479 on the nine trash Pulls and 2 between Pulls. The Log promotes <c>Crushing Smash</c>, <c>Primal Roar</c> and
    /// <c>Savage Rend</c> at 10%, and no longer Rend at 5%. Some casts of Mend and Smash are interrupted.
    /// </summary>
    public static IReadOnlyList<WarcraftLogsReportJson.EnemyCasting> RunAEnemyCasts { get; } =
    [
        .. TrashCasts(),
        .. BossCasts(),

        // Between Pulls: one that the Log promotes and one that it doesn't.
        new(200_000, Matriarch, Smash) { CastMs = 2000, TargetId = Tank },
        new(1_300_000, Tender, Shoot) { TargetId = Healer },
    ];

    /// <summary>
    /// What the party presses in Run A, timed like <see cref="RunAPulls"/>. Healer1 casts every 2.4 s of every Pull and
    /// uses mana; in Pull 1 they press Riptide twice within a second, and in Pull 3 they miss one Wind Shear. Their
    /// mana falls through a Pull and comes back between Pulls. Tank1 presses with rage, shifting once with mana, and
    /// Dps1 with energy.
    /// </summary>
    public static IReadOnlyList<WarcraftLogsReportJson.PlayerCasting> RunAPlayerCasts { get; } =
    [
        .. RunAPulls.SelectMany(HealerCasts).Where(cast => !RunADeaths.Any(death => cast.AtMs > death.AtMs && cast.AtMs < death.AtMs + 15_000)),
        new(40_800, Healer, Riptide) { TargetId = Tank, Mana = 98 },
        new(425_000, Healer, WindShear) { TargetId = Tender, Mana = 70 },
        .. RunAInterrupts().Select(cast => new WarcraftLogsReportJson.PlayerCasting(cast.AtMs + cast.InterruptedAfterMs!.Value - 30, cast.InterruptedBy!.Value, cast.InterruptedWith)
        {
            TargetId = cast.SourceId,
            Mana = cast.InterruptedBy == Healer ? 66 : null,
            Resource = cast.InterruptedBy == Healer ? 0 : 1,
        }),
        new(440_000, Healer, PurifySpirit) { TargetId = Tank, Mana = 58 },

        // The cooldowns: the healer's Spirit Link Totem on a boss, and the tank's two defensives. Nobody casts an external.
        new(570_000, Healer, SpiritLinkTotem) { Mana = 40 },
        new(355_000, Tank, Barkskin) { Resource = 1 },
        new(470_000, Tank, SurvivalInstincts) { Resource = 1 },
        new(690_000, Healer, PurifySpirit) { TargetId = Tank, Mana = 55 },
        new(659_000, Healer, CleansingTotem) { Mana = 57 },
        .. Enumerable.Range(0, 60).Select(index => new WarcraftLogsReportJson.PlayerCasting(45_000 + (index * 20_000), Tank, Mangle) { TargetId = Matriarch, Resource = 1 }),
        new(30_000, Tank, BearForm) { Mana = 100 },
        .. Enumerable.Range(0, 60).Select(index => new WarcraftLogsReportJson.PlayerCasting(46_000 + (index * 20_000), Dps1, Backstab) { TargetId = Matriarch, Resource = 3 }),
    ];

    /// <summary>
    /// The dispels of Run A: Healer1 twice off Tank1 themselves, and off themselves through their totem, which pulses
    /// three times over 5 s.
    /// </summary>
    public static IReadOnlyList<WarcraftLogsReportJson.Dispelling> RunADispels { get; } =
    [
        new(440_000, Healer, PurifySpirit, Tank, Hex),
        new(659_000, Totem, PoisonCleansing, Healer, Spores),
        new(661_000, Totem, PoisonCleansing, Healer, Spores),
        new(664_000, Totem, PoisonCleansing, Healer, Spores),
        new(690_000, Healer, PurifySpirit, Tank, Hex),
    ];

    /// <summary>
    /// When Run A's party gets Lust, in seconds from <c>dungeonstart</c>. The second is the design board's "Lust 11:42".
    /// </summary>
    public static IReadOnlyList<double> RunALusts { get; } = [40, 711.5, 1350];

    /// <summary>
    /// The debuffs of Run A: Savage Rend on Healer1 from each trash cast of it, 5 s long, which the Log promotes; ones
    /// it does not, which were dispelled; and Sated on all five at each of <see cref="RunALusts"/>.
    /// </summary>
    public static IReadOnlyList<WarcraftLogsReportJson.Debuffing> RunADebuffs { get; } =
    [
        .. RunAEnemyCasts.Where(cast => cast.AbilityId == Rend).Select(cast => new WarcraftLogsReportJson.Debuffing(cast.AtMs, Healer, Matriarch, Rend, 5000)),
        new(436_000, Tank, Tender, Hex, 4000),
        new(652_000, Healer, Tender, Spores, 9000),
        new(686_000, Tank, Tender, Hex, 4000),

        // As a Log has it: each player is the source of their own, a few milliseconds apart.
        .. RunALusts.SelectMany(lust => Enumerable.Range(1, 5).Select(player =>
            new WarcraftLogsReportJson.Debuffing((long)(lust * 1000) + ((player - 1) * 3), player, player, Sated, 600_000))),
    ];

    /// <summary>
    /// The buffs of Run A's cooldowns: Barkskin (8 s) and Survival Instincts (6 s), on Tank1 themselves, and Spirit Link
    /// Totem's 6 s on all five, which the totem puts there. Dps1 steps out of it after 1 s and back in a second later.
    /// </summary>
    public static IReadOnlyList<WarcraftLogsReportJson.Buffing> RunABuffs { get; } =
    [
        new(355_010, Tank, Tank, Barkskin, 8000),
        new(470_010, Tank, Tank, SurvivalInstincts, 6000),
        .. Enumerable.Range(1, 5).Where(player => player != Dps1).Select(player => new WarcraftLogsReportJson.Buffing(570_080, player, LinkTotem, SpiritLinkAura, 6000)),
        new(570_080, Dps1, LinkTotem, SpiritLinkAura, 1000),
        new(572_080, Dps1, LinkTotem, SpiritLinkAura, 4000),
    ];

    /// <summary>
    /// Run A with two cooldowns of others added: a Rallying Cry from Dps2 at 11:55 that all five players get for 10 s, and a
    /// Pain Suppression from Dps1 on Tank1 at 10:00 for 8 s. The buffs come a few milliseconds after the casts.
    /// </summary>
    public static WarcraftLogsReportJson WithRallyingCryAndPainSuppression(WarcraftLogsReportJson run) => run with
    {
        Abilities = [.. run.Abilities, (RallyingCry, "Rallying Cry"), (RallyingCryBuff, "Rallying Cry"), (PainSuppression, "Pain Suppression")],
        PlayerCasts =
        [
            .. run.PlayerCasts,
            new(715_000, Dps2, RallyingCry) { Resource = 1 },
            new(600_000, Dps1, PainSuppression) { TargetId = Tank, Resource = 3 },
        ],
        Buffs =
        [
            .. run.Buffs,
            .. Enumerable.Range(1, 5).Select(player => new WarcraftLogsReportJson.Buffing(715_000 + ((player - 1) * 3), player, Dps2, RallyingCryBuff, 10_000)),
            new(600_020, Tank, Dps1, PainSuppression, 8000),
        ],
    };

    // Healer1's rotation through one Pull.
    private static IEnumerable<WarcraftLogsReportJson.PlayerCasting> HealerCasts(WarcraftLogsReportJson.DungeonPull pull)
    {
        var rotation = new (int Ability, int CastMs, int Target)[]
        {
            (Riptide, 0, Tank), (HealingWave, 1800, Tank), (ChainLightning, 1500, Matriarch),
            (HealingStreamTotem, 0, -1), (ChainHeal, 2000, Healer), (FlameShock, 0, Matriarch),
        };
        var count = (int)((pull.EndMs - pull.StartMs) / 2400);
        return Enumerable.Range(0, count).Select(index =>
        {
            var (ability, castMs, target) = rotation[index % rotation.Length];
            return new WarcraftLogsReportJson.PlayerCasting(pull.StartMs + (index * 2400L), Healer, ability)
            {
                CastMs = castMs,
                TargetId = target,
                Mana = Math.Max(20, 100 - (index * 2.5)),
            };
        });
    }

    // The enemy casts of Run A that someone interrupted.
    private static IEnumerable<WarcraftLogsReportJson.EnemyCasting> RunAInterrupts() => RunAEnemyCasts.Where(cast => cast.InterruptedAfterMs is not null);

    /// <summary>The report for Run A: one fight, <see cref="RunAFight"/>, with <see cref="RunAPulls"/>.</summary>
    /// <param name="playerNames">False for a report that names no players, as in a Log saved before Runwind fetched them.</param>
    public static WarcraftLogsReportJson RunA(string dungeon, int level, long keystoneTimeMs, bool playerNames = true) => new()
    {
        Code = RunACode,
        Players = playerNames ? [(Tank, "Tank1"), (Healer, "Healer1"), (3, "Dps1"), (Dps2, "Dps2"), (5, "Dps3")] : [],
        Enemies = [(Nalorakk, "Nalorakk"), (Hoardmonger, "The Hoardmonger"), (Sentinel, "Sentinel of Winter")],
        Adds = [(Matriarch, "Territorial Matriarch"), (Tender, "Earthwhisper Tender")],
        Abilities =
        [
            (Smash, "Crushing Smash"), (Roar, "Primal Roar"), (Rend, "Savage Rend"), (Shoot, "Shoot"),
            (Mend, "Healing Breeze"), (Stomp, "Earthshatter Slam"), (Torment, "Glacial Torment"), (Maul, "Echoing Maul"),
            (Hex, "Hex of Frailty"), (Spores, "Toxic Spores"), (Riptide, "Riptide"), (HealingWave, "Healing Wave"),
            (ChainHeal, "Chain Heal"), (ChainLightning, "Chain Lightning"), (FlameShock, "Flame Shock"),
            (HealingStreamTotem, "Healing Stream Totem"), (WindShear, "Wind Shear"), (PurifySpirit, "Purify Spirit"),
            (CleansingTotem, "Poison Cleansing Totem"), (PoisonCleansing, "Poison Cleansing"), (Mangle, "Mangle"),
            (BearForm, "Bear Form"), (SkullBash, "Skull Bash"), (Pummel, "Pummel"), (Backstab, "Backstab"),
            (Sated, "Sated"), (SpiritLinkTotem, "Spirit Link Totem"), (Barkskin, "Barkskin"),
            (SurvivalInstincts, "Survival Instincts"), (SpiritLinkAura, "Spirit Link Totem"),
        ],
        Pets = [(Totem, "Poison Cleansing Totem"), (LinkTotem, "Spirit Link Totem")],
        PetOwners = new Dictionary<int, int> { [Totem] = Healer, [LinkTotem] = Healer },
        PlayerCasts = RunAPlayerCasts,
        Dispels = RunADispels,
        Debuffs = RunADebuffs,
        Buffs = RunABuffs,
        EnemyCasts = RunAEnemyCasts,
        Damage = [.. RunADamage, .. RunASpikeDamage],
        Deaths = RunADeaths,
        Fights =
        [
            new WarcraftLogsReportJson.Fight(
                RunAFight,
                KeystoneLevel: level,
                KeystoneTime: keystoneTimeMs,
                Zone: dungeon,
                Start: 60000,
                End: 60000 + 1_700_000,
                Pulls: RunAPulls),
        ],
    };

    // 479 casts, spread evenly over each trash Pull: the first two hold one more than the other seven.
    private static IEnumerable<WarcraftLogsReportJson.EnemyCasting> TrashCasts() =>
        RunAPulls.Where(pull => pull.EncounterId == 0).SelectMany((pull, number) => Spread(pull, number < 2 ? 54 : 53, (index, at) => (index % 8) switch
        {
            2 => new(at, Matriarch, Smash) { CastMs = 2000, TargetId = Tank, InterruptedAfterMs = index % 24 == 10 ? 1200 : null, InterruptedBy = Tank, InterruptedWith = SkullBash },
            4 => new(at, Tender, Mend) { CastMs = 2500, InterruptedAfterMs = index % 16 == 4 ? 900 : null, InterruptedBy = number % 2 == 0 ? Healer : Tank, InterruptedWith = number % 2 == 0 ? WindShear : SkullBash },
            6 => new(at, Matriarch, Rend) { TargetId = Healer },
            _ => new(at, Tender, Shoot) { TargetId = Dps2, Instance = 1 + (index % 3) },
        }));

    // 96 casts on each boss Pull: two in three are the boss's own, the rest its adds'.
    private static IEnumerable<WarcraftLogsReportJson.EnemyCasting> BossCasts()
    {
        var bosses = new[]
        {
            (Boss: Hoardmonger, First: Stomp, Second: Shoot),
            (Boss: Sentinel, First: Torment, Second: Stomp),
            (Boss: Nalorakk, First: Roar, Second: Maul),
        };
        return RunAPulls.Where(pull => pull.EncounterId != 0).SelectMany((pull, number) => Spread(pull, 96, (index, at) => (index % 12) switch
        {
            0 or 6 => new(at, bosses[number].Boss, bosses[number].First) { CastMs = 3000 },
            3 or 9 => new(at, bosses[number].Boss, bosses[number].Second) { TargetId = Tank },
            2 or 5 or 8 or 11 => new(at, Tender, Shoot) { TargetId = Healer },
            _ => new(at, bosses[number].Boss, Stomp),
        }));
    }

    private static IEnumerable<WarcraftLogsReportJson.EnemyCasting> Spread(WarcraftLogsReportJson.DungeonPull pull, int count, Func<int, long, WarcraftLogsReportJson.EnemyCasting> casting) =>
        Enumerable.Range(0, count).Select(index => casting(index, pull.StartMs + (long)((index + 0.5) * (pull.EndMs - pull.StartMs) / count)));

    // Five seconds of every player losing a fifth of their health a second, to one of the three abilities.
    private static IEnumerable<WarcraftLogsReportJson.DamageTaken> PartyDamage(double fromSeconds, int place, int again) =>
        from second in Enumerable.Range(0, 5)
        from player in Enumerable.Range(1, 5)
        select new WarcraftLogsReportJson.DamageTaken(
            (long)(((fromSeconds + second) * 1000) + 500),
            player,
            place < 10 ? Matriarch : Nalorakk,
            new[] { Smash, Roar, Rend }[(place + again) % 3],
            HitPoints: 900_000,
            Amount: 200_000);

    private static WarcraftLogsReportJson.DamageTaken Hit(int seconds, int player, int source, int ability, double percentLeft) =>
        new(seconds * 1000L, player, source, ability, (long)(percentLeft * 10_000));

    private static WarcraftLogsReportJson.DungeonPull Trash(string name, int startSeconds, int endSeconds) => new(name, 0, startSeconds * 1000L, endSeconds * 1000L);

    private static WarcraftLogsReportJson.DungeonPull Boss(string name, int encounterId, int startSeconds, int endSeconds) => new(name, encounterId, startSeconds * 1000L, endSeconds * 1000L);
}
