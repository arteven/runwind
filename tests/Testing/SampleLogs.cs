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

    /// <summary>The deaths in Run A, timed like <see cref="RunADamage"/>: both are the healer's.</summary>
    public static IReadOnlyList<WarcraftLogsReportJson.Death> RunADeaths { get; } =
    [
        new(481_000, Healer, Matriarch, Smash),
        new(961_000, Healer, Nalorakk, Roar),
    ];

    /// <summary>The report for Run A: one fight, <see cref="RunAFight"/>, with <see cref="RunAPulls"/>.</summary>
    /// <param name="playerNames">False for a report that names no players, as in a Log saved before Runwind fetched them.</param>
    public static WarcraftLogsReportJson RunA(string dungeon, int level, long keystoneTimeMs, bool playerNames = true) => new()
    {
        Code = RunACode,
        Players = playerNames ? [(Tank, "Tank1"), (Healer, "Healer1"), (3, "Dps1"), (Dps2, "Dps2"), (5, "Dps3")] : [],
        Enemies = [(Matriarch, "Territorial Matriarch"), (Nalorakk, "Nalorakk")],
        Abilities = [(Smash, "Crushing Smash"), (Roar, "Primal Roar"), (Rend, "Savage Rend")],
        Damage = RunADamage,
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

    private static WarcraftLogsReportJson.DamageTaken Hit(int seconds, int player, int source, int ability, double percentLeft) =>
        new(seconds * 1000L, player, source, ability, (long)(percentLeft * 10_000));

    private static WarcraftLogsReportJson.DungeonPull Trash(string name, int startSeconds, int endSeconds) => new(name, 0, startSeconds * 1000L, endSeconds * 1000L);

    private static WarcraftLogsReportJson.DungeonPull Boss(string name, int encounterId, int startSeconds, int endSeconds) => new(name, encounterId, startSeconds * 1000L, endSeconds * 1000L);
}
