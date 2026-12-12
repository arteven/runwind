using System.Text;
using System.Text.Json.Nodes;

namespace Runwind.Testing;

/// <summary>
/// Builds the bodies of Warcraft Logs' GraphQL answers for a report with chosen fights, for tests
/// and design-data states. Only the fields Runwind reads are written; the committed fixtures hold
/// the full real shape.
/// </summary>
public sealed class WarcraftLogsReportJson
{
    public string Code { get; init; } = "AbCdEfGh12345678";

    public IReadOnlyList<Fight> Fights { get; init; } = [];

    public JsonObject FightsAnswer() => Report(new JsonObject
    {
        ["fights"] = new JsonArray([.. Fights.Select(fight => (JsonNode)fight.ToNode())]),
    });

    public JsonObject FightHeaderAnswer(int fightId) => Report(new JsonObject
    {
        ["code"] = Code,
        ["fights"] = new JsonArray([.. Fights.Where(fight => fight.Id == fightId).Select(fight =>
        {
            var node = fight.ToNode();
            node["dungeonPulls"] = new JsonArray([.. fight.Pulls.Select(pull => (JsonNode)pull.ToNode(fight.Start))]);
            return (JsonNode)node;
        })]),
    });

    public static JsonObject AbilitiesAnswer() => Report(new JsonObject
    {
        ["masterData"] = new JsonObject { ["abilities"] = new JsonArray(new JsonObject { ["gameID"] = 1, ["name"] = "Melee", ["icon"] = "ability_meleedamage.jpg", ["type"] = "1" }) },
    });

    public static JsonObject EventsAnswer(long? nextPage) => Report(new JsonObject
    {
        ["events"] = new JsonObject { ["data"] = new JsonArray(), ["nextPageTimestamp"] = nextPage },
    });

    /// <summary>What Warcraft Logs answers (with a 200) to a private report.</summary>
    public static JsonObject PrivateAnswer() => Errors("You do not have permission to view this report.");

    /// <summary>What Warcraft Logs answers (with a 200) to a report that doesn't exist.</summary>
    public static JsonObject NotFoundAnswer() => Errors("This report does not exist.");

    public static byte[] Bytes(JsonObject node) => Encoding.UTF8.GetBytes(node.ToJsonString());

    private static JsonObject Report(JsonObject report) => new()
    {
        ["data"] = new JsonObject
        {
            ["rateLimitData"] = new JsonObject { ["pointsSpentThisHour"] = 12.5, ["limitPerHour"] = 3600, ["pointsResetIn"] = 1800 },
            ["reportData"] = new JsonObject { ["report"] = report },
        },
    };

    private static JsonObject Errors(string message) => new()
    {
        ["errors"] = new JsonArray(new JsonObject { ["message"] = message }),
        ["data"] = new JsonObject { ["reportData"] = null },
    };

    /// <summary>A fight of the report. The defaults are a Mythic+ fight of Den of Nalorakk +24 cleared in 28:27.</summary>
    public sealed record Fight(
        int Id,
        int? Difficulty = 10,
        int? KeystoneLevel = 24,
        long? KeystoneTime = 1707000,
        string Zone = "Den of Nalorakk",
        long Start = 60000,
        long End = 1900000,
        IReadOnlyList<DungeonPull>? Pulls = null)
    {
        /// <summary>The Pulls the fight header lists (<c>dungeonPulls</c>). None unless given.</summary>
        public IReadOnlyList<DungeonPull> Pulls { get; init; } = Pulls ?? [];

        public JsonObject ToNode() => new()
        {
            ["id"] = Id,
            ["name"] = Zone,
            ["difficulty"] = Difficulty,
            ["keystoneLevel"] = KeystoneLevel,
            ["keystoneTime"] = KeystoneTime,
            ["startTime"] = Start,
            ["endTime"] = End,
            ["gameZone"] = new JsonObject { ["id"] = 1, ["name"] = Zone },
        };
    }

    /// <summary>
    /// A Pull of a fight's <c>dungeonPulls</c>, timed in milliseconds from the fight's start (the
    /// answer itself counts from the report's start). An <paramref name="EncounterId"/> of 0 is trash.
    /// </summary>
    public sealed record DungeonPull(string Name, int EncounterId, long StartMs, long EndMs)
    {
        /// <summary>The enemies the Pull lists (<c>enemyNPCs</c>) as (actor id, game id). None unless given.</summary>
        public IReadOnlyList<(int Id, int GameId)> Enemies { get; init; } = [];

        public JsonObject ToNode(long fightStart) => new()
        {
            ["id"] = 1,
            ["name"] = Name,
            ["encounterID"] = EncounterId,
            ["startTime"] = fightStart + StartMs,
            ["endTime"] = fightStart + EndMs,
            ["enemyNPCs"] = new JsonArray([.. Enemies.Select(enemy => (JsonNode)new JsonObject { ["id"] = enemy.Id, ["gameID"] = enemy.GameId })]),
        };
    }
}
