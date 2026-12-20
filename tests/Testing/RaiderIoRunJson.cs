using System.Text;
using System.Text.Json.Nodes;
using Runwind.Core.Runs;

namespace Runwind.Testing;

/// <summary>
/// Builds a response body in the shape of Raider.IO's run-details call, for tests and design-data
/// states that need a Run with chosen facts. Only the fields Runwind reads are written; the
/// committed fixtures hold the full real shape.
/// </summary>
public sealed class RaiderIoRunJson
{
    public string Season { get; init; } = "season-test-1";

    public long Id { get; init; } = 1;

    public string Dungeon { get; init; } = "Den of Nalorakk";

    /// <summary>The dungeon's map id, which the game calls its challenge-mode map.</summary>
    public int ChallengeMapId { get; init; } = SampleMdt.DenOfNalorakk;

    public int Level { get; init; } = 24;

    public string Region { get; init; } = "US";

    public DateTimeOffset CompletedAt { get; init; } = new(2026, 12, 5, 20, 30, 0, TimeSpan.Zero);

    public TimeSpan ClearTime { get; init; } = new(0, 28, 27);

    public TimeSpan Timer { get; init; } = new(0, 33, 0);

    /// <summary>0 for depleted, 1 to 3 for timed.</summary>
    public int Chests { get; init; } = 1;

    public IReadOnlyList<Player> Roster { get; init; } =
    [
        new("Tank1", "tank", "Protection", "Paladin"),
        new("Healer1", "healer", "Restoration", "Shaman"),
        new("Dps1", "dps", "Havoc", "Demon Hunter"),
        new("Dps2", "dps", "Frost", "Mage"),
        new("Dps3", "dps", "Marksmanship", "Hunter"),
    ];

    public IReadOnlyList<Video> Videos { get; init; } = [];

    /// <summary>Characters that logged the Run (Raider.IO's <c>loggedSources</c>).</summary>
    public IReadOnlyList<string> Loggers { get; init; } = [];

    public RunOrigin.RaiderIo Origin => new(Season, Id);

    /// <summary>The same Run as a link, in the <c>raiderio.com</c> form.</summary>
    public string Link => $"https://raiderio.com/mythic-plus-runs/{Season}/{Id}-{Level}-{Dungeon.ToLowerInvariant().Replace(' ', '-')}";

    /// <summary>The same Run as an old <c>raider.io</c> link.</summary>
    public string OldLink => Link.Replace("raiderio.com", "raider.io", StringComparison.Ordinal);

    public byte[] ToBytes() => Encoding.UTF8.GetBytes(ToNode().ToJsonString());

    /// <summary>The raw files of a Run opened from this response: its Raider.IO snapshot.</summary>
    public IReadOnlyList<RawFile> ToFiles() => [new RawFile(RaiderIoRunFactsReader.SnapshotFileName, ToBytes())];

    public JsonObject ToNode() => new()
    {
        ["season"] = Season,
        ["status"] = "finished",
        ["dungeon"] = new JsonObject { ["name"] = Dungeon, ["map_challenge_mode_id"] = ChallengeMapId },
        ["keystone_run_id"] = Id,
        ["mythic_level"] = Level,
        ["clear_time_ms"] = (long)ClearTime.TotalMilliseconds,
        ["keystone_time_ms"] = (long)Timer.TotalMilliseconds,
        ["completed_at"] = CompletedAt.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", System.Globalization.CultureInfo.InvariantCulture),
        ["num_chests"] = Chests,
        ["videos"] = new JsonArray([.. Videos.Select(video => (JsonNode)new JsonObject
        {
            ["videoType"] = video.Type,
            ["videoId"] = video.VideoId,
            ["startVideoTimeSeconds"] = video.StartSeconds,
            ["character"] = new JsonObject { ["name"] = video.Pov },
        })]),
        ["roster"] = new JsonArray([.. Roster.Select(player => (JsonNode)new JsonObject
        {
            ["role"] = player.Role,
            ["character"] = new JsonObject
            {
                ["name"] = player.Name,
                ["class"] = new JsonObject { ["name"] = player.Class, ["slug"] = player.Class.ToLowerInvariant().Replace(' ', '-') },
                ["spec"] = new JsonObject { ["name"] = player.Spec },
                ["region"] = new JsonObject { ["short_name"] = Region, ["slug"] = Region.ToLowerInvariant() },
                ["realm"] = new JsonObject { ["slug"] = player.Realm },
            },
        })]),
        ["loggedSources"] = new JsonArray([.. Loggers.Select(name => (JsonNode)new JsonObject { ["characterName"] = name })]),
    };

    /// <param name="Role">"tank", "healer" or "dps".</param>
    public sealed record Player(string Name, string Role, string Spec, string Class)
    {
        /// <summary>The slug of the character's realm.</summary>
        public string Realm { get; init; } = "hyjal";
    }

    /// <param name="Type">"twitch" or "youtube".</param>
    public sealed record Video(string Type, string VideoId, string Pov, double? StartSeconds = null);
}
