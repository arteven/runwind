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

    /// <summary>The report for Run A: one fight, <see cref="RunAFight"/>, with <see cref="RunAPulls"/>.</summary>
    public static WarcraftLogsReportJson RunA(string dungeon, int level, long keystoneTimeMs) => new()
    {
        Code = RunACode,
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

    private static WarcraftLogsReportJson.DungeonPull Trash(string name, int startSeconds, int endSeconds) => new(name, 0, startSeconds * 1000L, endSeconds * 1000L);

    private static WarcraftLogsReportJson.DungeonPull Boss(string name, int encounterId, int startSeconds, int endSeconds) => new(name, encounterId, startSeconds * 1000L, endSeconds * 1000L);
}
