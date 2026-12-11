using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Runwind.Core.Runs;
using Runwind.Core.Time;

namespace Runwind.Core.Library;

/// <summary>One step of the schema: turns a <c>run.json</c> of version <see cref="From"/> into one of <c>From + 1</c>.</summary>
public sealed record RunFileUpgrade(int From, Func<JsonObject, JsonObject> Apply);

/// <summary>
/// Reads and writes <c>run.json</c>. A file written by an older schema is upgraded, one step at a
/// time, when it is read. A file from a newer app is refused rather than guessed at.
/// </summary>
public sealed class RunFileCodec
{
    /// <summary>The schema this build writes.</summary>
    public const int CurrentVersion = 1;

    /// <summary>The codec the app uses. Version 1 is the first schema, so it has nothing to upgrade yet.</summary>
    public static RunFileCodec Current { get; } = new(CurrentVersion, []);

    private readonly int _currentVersion;
    private readonly Dictionary<int, RunFileUpgrade> _upgrades;

    /// <param name="currentVersion">The schema this codec writes and reads into.</param>
    /// <param name="upgrades">One step per older version, each taking a file to the next version.</param>
    public RunFileCodec(int currentVersion, IReadOnlyList<RunFileUpgrade> upgrades)
    {
        _currentVersion = currentVersion;
        _upgrades = upgrades.ToDictionary(upgrade => upgrade.From);
    }

    public byte[] Encode(RunRecord run)
    {
        var summary = run.Summary;
        var root = new JsonObject
        {
            ["schemaVersion"] = _currentVersion,
            ["id"] = run.Id.Value,
            ["origin"] = EncodeOrigin(run.Origin),
            ["summary"] = new JsonObject
            {
                ["dungeon"] = summary.Dungeon,
                ["level"] = summary.Level,
                ["region"] = summary.Region,
                ["completedAt"] = summary.CompletedAt.ToString("O", CultureInfo.InvariantCulture),
                ["clearTimeMs"] = (long)summary.ClearTime.TotalMilliseconds,
                ["timerMs"] = (long)summary.Timer.TotalMilliseconds,
                ["result"] = EncodeResult(summary.Result),
                ["roster"] = new JsonArray([.. summary.Roster.Select(EncodeMember)]),
                ["hasLog"] = summary.HasLog,
            },
            ["footage"] = new JsonArray([.. run.Footage.Select(EncodeFootage)]),
        };

        return Encoding.UTF8.GetBytes(root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
    }

    public RunFileRead Decode(ReadOnlySpan<byte> bytes)
    {
        JsonObject root;
        try
        {
            root = JsonNode.Parse(bytes) as JsonObject ?? throw new FormatException("not a JSON object");
        }
        catch (Exception ex) when (ex is JsonException or FormatException)
        {
            return new RunFileRead.Unreadable($"Not valid JSON: {ex.Message}");
        }

        var version = root["schemaVersion"]?.GetValueKind() == JsonValueKind.Number ? root["schemaVersion"]!.GetValue<int>() : 0;
        if (version > _currentVersion)
        {
            return new RunFileRead.TooNew(version);
        }

        var from = version;
        try
        {
            while (version < _currentVersion)
            {
                if (!_upgrades.TryGetValue(version, out var upgrade))
                {
                    return new RunFileRead.Unreadable($"No upgrade from schema version {version}");
                }

                root = upgrade.Apply(root);
                version++;
                root["schemaVersion"] = version;
            }

            return new RunFileRead.Read(DecodeRecord(root), Upgraded: from != _currentVersion, from);
        }
        catch (Exception ex) when (ex is FormatException or InvalidOperationException or KeyNotFoundException or JsonException or NullReferenceException)
        {
            return new RunFileRead.Unreadable($"Not a Run file: {ex.Message}");
        }
    }

    private static RunRecord DecodeRecord(JsonObject root)
    {
        var summary = Object(root, "summary");
        var origin = DecodeOrigin(Object(root, "origin"));
        var id = RunId.TryParse(Str(root, "id"), out var parsed) ? parsed : throw new FormatException("id is not a Run id");
        return new RunRecord(
            id,
            origin,
            new RunSummary(
                Str(summary, "dungeon"),
                Int(summary, "level"),
                Str(summary, "region"),
                DateTimeOffset.Parse(Str(summary, "completedAt"), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                TimeSpan.FromMilliseconds(Long(summary, "clearTimeMs")),
                TimeSpan.FromMilliseconds(Long(summary, "timerMs")),
                DecodeResult(Object(summary, "result")),
                [.. Array(summary, "roster").Select(DecodeMember)],
                summary["hasLog"]?.GetValue<bool>() ?? false),
            [.. Array(root, "footage").Select(DecodeFootage)]);
    }

    private static JsonObject EncodeOrigin(RunOrigin origin) => origin switch
    {
        RunOrigin.RaiderIo raiderIo => new JsonObject { ["type"] = "raiderio", ["season"] = raiderIo.Season, ["id"] = raiderIo.Id },
        _ => throw new InvalidOperationException($"Cannot save a Run of origin {origin.GetType().Name}."),
    };

    private static RunOrigin DecodeOrigin(JsonObject origin) => Str(origin, "type") switch
    {
        "raiderio" => new RunOrigin.RaiderIo(Str(origin, "season"), Long(origin, "id")),
        var type => throw new FormatException($"unknown origin type '{type}'"),
    };

    private static JsonObject EncodeResult(RunResult result) => result switch
    {
        RunResult.Timed timed => new JsonObject { ["kind"] = "timed", ["upgrades"] = timed.Upgrades },
        RunResult.Depleted => new JsonObject { ["kind"] = "depleted" },
        _ => throw new InvalidOperationException($"Cannot save a result of {result.GetType().Name}."),
    };

    private static RunResult DecodeResult(JsonObject result) => Str(result, "kind") switch
    {
        "timed" => new RunResult.Timed(Int(result, "upgrades")),
        "depleted" => new RunResult.Depleted(),
        var kind => throw new FormatException($"unknown result '{kind}'"),
    };

    private static JsonObject EncodeMember(RosterMember member) => new()
    {
        ["name"] = member.Name,
        ["role"] = member.Role.ToString().ToLowerInvariant(),
        ["spec"] = member.Spec,
        ["className"] = member.ClassName,
        ["classSlug"] = member.ClassSlug,
    };

    private static RosterMember DecodeMember(JsonObject member) => new(
        Str(member, "name"),
        Str(member, "role") switch
        {
            "tank" => PartyRole.Tank,
            "healer" => PartyRole.Healer,
            "dps" => PartyRole.Dps,
            var role => throw new FormatException($"unknown role '{role}'"),
        },
        Str(member, "spec"),
        Str(member, "className"),
        Str(member, "classSlug"));

    private static JsonObject EncodeFootage(FootageOffer offer)
    {
        var node = new JsonObject
        {
            ["platform"] = offer.Platform.ToString().ToLowerInvariant(),
            ["videoId"] = offer.VideoId,
            ["pov"] = offer.Pov,
        };
        if (offer.TwitchStart is { } start)
        {
            node["twitchStartMs"] = start.Milliseconds;
        }

        return node;
    }

    private static FootageOffer DecodeFootage(JsonObject footage) => new(
        Str(footage, "platform") switch
        {
            "twitch" => FootagePlatform.Twitch,
            "youtube" => FootagePlatform.YouTube,
            var platform => throw new FormatException($"unknown platform '{platform}'"),
        },
        Str(footage, "videoId"),
        footage["twitchStartMs"] is { } start ? new FootageTime(start.GetValue<long>()) : null,
        Str(footage, "pov"));

    private static JsonObject Object(JsonObject parent, string name) =>
        parent[name] as JsonObject ?? throw new FormatException($"'{name}' is missing");

    private static IEnumerable<JsonObject> Array(JsonObject parent, string name) =>
        (parent[name] as JsonArray ?? throw new FormatException($"'{name}' is missing")).Select(item => item as JsonObject ?? throw new FormatException($"'{name}' holds a non-object"));

    private static string Str(JsonObject parent, string name) =>
        parent[name] is JsonValue { } value && value.TryGetValue<string>(out var text) ? text : throw new FormatException($"'{name}' is missing");

    private static int Int(JsonObject parent, string name) => checked((int)Long(parent, name));

    private static long Long(JsonObject parent, string name) =>
        parent[name] is JsonValue { } value && value.TryGetValue<long>(out var number) ? number : throw new FormatException($"'{name}' is missing");
}

/// <summary>What reading a <c>run.json</c> gave.</summary>
public abstract record RunFileRead
{
    private RunFileRead() { }

    /// <summary>The Run. <paramref name="Upgraded"/> says the file was of an older schema (<paramref name="FromVersion"/>), so the caller may rewrite it.</summary>
    public sealed record Read(RunRecord Run, bool Upgraded, int FromVersion) : RunFileRead;

    /// <summary>Written by a newer Runwind.</summary>
    public sealed record TooNew(int Version) : RunFileRead;

    public sealed record Unreadable(string Reason) : RunFileRead;
}
