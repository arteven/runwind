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
    /// which is 500 in a window against the threshold's 450. It leaves them at 90%, so it makes no Near-death.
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
        ],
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
            2 => new(at, Matriarch, Smash) { CastMs = 2000, TargetId = Tank, InterruptedAfterMs = index % 24 == 10 ? 1200 : null },
            4 => new(at, Tender, Mend) { CastMs = 2500, InterruptedAfterMs = index % 16 == 4 ? 900 : null },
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
