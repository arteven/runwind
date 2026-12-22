using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Runwind.Core.Footage;
using Runwind.Core.Logs;
using Runwind.Core.Runs;
using Runwind.Core.Time;
using static Runwind.Core.JsonFields;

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
    public const int CurrentVersion = 2;

    /// <summary>
    /// The codec the app uses. Version 2 names each Footage by a locator, where version 1 had its platform and video id apart.
    /// </summary>
    public static RunFileCodec Current { get; } = new(CurrentVersion, [new RunFileUpgrade(1, FootageLocatorFirst)]);

    private readonly int _currentVersion;
    private readonly Dictionary<int, RunFileUpgrade> _upgrades;

    /// <param name="currentVersion">The schema this codec writes and reads into.</param>
    /// <param name="upgrades">One step per older version, each taking a file to the next version.</param>
    public RunFileCodec(int currentVersion, IReadOnlyList<RunFileUpgrade> upgrades)
    {
        _currentVersion = currentVersion;
        _upgrades = upgrades.ToDictionary(upgrade => upgrade.From);
    }

    // Version 1 to 2: each Footage's "platform" and "videoId" become its "locator".
    private static JsonObject FootageLocatorFirst(JsonObject file)
    {
        foreach (var footage in Array(file, "footage"))
        {
            var platform = footage["platform"] ?? throw new FormatException("a Footage with no platform");
            var videoId = footage["videoId"] ?? throw new FormatException("a Footage with no video id");
            footage.Remove("platform");
            footage.Remove("videoId");
            footage["locator"] = new JsonObject { ["type"] = platform.DeepClone(), ["videoId"] = videoId.DeepClone() };
        }

        return file;
    }

    public byte[] Encode(RunRecord run)
    {
        var summary = run.Summary;
        var summaryNode = new JsonObject
        {
            ["dungeon"] = summary.Dungeon,
            ["level"] = summary.Level,
            ["region"] = summary.Region,
            ["completedAt"] = summary.CompletedAt.ToString("O", CultureInfo.InvariantCulture),
            ["clearTimeMs"] = (long)summary.ClearTime.TotalMilliseconds,
        };

        // Absent for a Run with no par time.
        if (summary.Timer is { } timer)
        {
            summaryNode["timerMs"] = (long)timer.TotalMilliseconds;
        }

        summaryNode["outcome"] = EncodeOutcome(summary.Outcome);
        summaryNode["roster"] = new JsonArray([.. summary.Roster.Select(EncodeMember)]);
        summaryNode["hasLog"] = summary.HasLog;

        // Absent unless a recorded Run's Log flagged the user's unit.
        if (summary.PlayedAs is { } playedAs)
        {
            summaryNode["playedAs"] = playedAs;
        }

        var root = new JsonObject
        {
            ["schemaVersion"] = _currentVersion,
            ["id"] = run.Id.Value,
            ["origin"] = RunOriginRegistry.Encode(run.Origin),
            ["summary"] = summaryNode,
            ["footage"] = new JsonArray([.. run.Footage.Select(EncodeFootage)]),
        };
        if (run.Video is { } video)
        {
            root["video"] = EncodeVideo(video);
        }

        // Absent is Temporary.
        if (run.Saved)
        {
            root["saved"] = true;
        }

        if (run.Log is { } log)
        {
            root["log"] = LogRegistry.Encode(log);
        }

        if (!run.TrackedChanges.IsEmpty)
        {
            root["trackedChanges"] = new JsonArray([.. run.TrackedChanges.Select(EncodeTrackedChange)]);
        }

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

        int version;
        try
        {
            version = root["schemaVersion"] is null ? 0 : Int(root, "schemaVersion");
        }
        catch (FormatException ex)
        {
            return new RunFileRead.Unreadable($"Not a Run file: {ex.Message}");
        }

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
        catch (Exception ex) when (ex is FormatException or InvalidOperationException or KeyNotFoundException or JsonException or OverflowException)
        {
            return new RunFileRead.Unreadable($"Not a Run file: {ex.Message}");
        }
    }

    private static RunRecord DecodeRecord(JsonObject root)
    {
        var summary = Object(root, "summary");
        var origin = RunOriginRegistry.Decode(Object(root, "origin"));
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
                summary["timerMs"] is null ? null : TimeSpan.FromMilliseconds(Long(summary, "timerMs")),
                DecodeOutcome(summary["outcome"] as JsonObject ?? Object(summary, "result")),
                [.. Array(summary, "roster").Select(DecodeMember)],
                Bool(summary, "hasLog"))
            {
                PlayedAs = summary["playedAs"] is null ? null : Str(summary, "playedAs"),
            },
            [.. Array(root, "footage").Select(DecodeFootage)],
            root["log"] is JsonObject log ? LogRegistry.Decode(log) : null)
        {
            // Absent while every player is as their role has them.
            TrackedChanges = root["trackedChanges"] is null ? [] : [.. Array(root, "trackedChanges").Select(DecodeTrackedChange)],
            Video = root["video"] is JsonObject video ? DecodeVideo(video) : null,
            Saved = root["saved"] is not null && Bool(root, "saved"),
        };
    }

    private static JsonObject EncodeVideo(VideoState video) => video switch
    {
        VideoState.Recorded => new JsonObject { ["kind"] = "recorded" },
        VideoState.Partial partial => new JsonObject { ["kind"] = "partial", ["stopsAtMs"] = partial.StopsAt.Milliseconds, ["reason"] = partial.Reason },
        VideoState.NoVideo noVideo => new JsonObject { ["kind"] = "noVideo", ["reason"] = noVideo.Reason },
        _ => throw new InvalidOperationException($"Cannot save a video state of {video.GetType().Name}."),
    };

    private static VideoState DecodeVideo(JsonObject video) => Str(video, "kind") switch
    {
        "recorded" => new VideoState.Recorded(),
        "partial" => new VideoState.Partial(new FootageTime(Long(video, "stopsAtMs")), Str(video, "reason")),
        "noVideo" => new VideoState.NoVideo(Str(video, "reason")),
        var kind => throw new FormatException($"unknown video state '{kind}'"),
    };

    private static JsonObject EncodeTrackedChange(TrackedChange change) => new()
    {
        ["name"] = change.Name,
        ["realm"] = change.Realm,
        ["tracked"] = change.Tracked,
    };

    private static TrackedChange DecodeTrackedChange(JsonObject change) => new(Str(change, "name"), Str(change, "realm"), Bool(change, "tracked"));

    private static JsonObject EncodeOutcome(Outcome outcome) => outcome switch
    {
        // A Timed without upgrades has no "upgrades" field.
        Outcome.Timed { Upgrades: { } upgrades } => new JsonObject { ["kind"] = "timed", ["upgrades"] = upgrades },
        Outcome.Timed => new JsonObject { ["kind"] = "timed" },
        Outcome.OverTime => new JsonObject { ["kind"] = "overTime" },
        Outcome.Abandoned => new JsonObject { ["kind"] = "abandoned" },
        Outcome.Unknown unknown => new JsonObject { ["kind"] = "unknown", ["reason"] = EncodeReason(unknown.Reason) },
        _ => throw new InvalidOperationException($"Cannot save an Outcome of {outcome.GetType().Name}."),
    };

    // A file from before the Outcome keeps it under "result", where Over time is called "depleted" and Timed always has its upgrades.
    private static Outcome DecodeOutcome(JsonObject outcome) => Str(outcome, "kind") switch
    {
        "timed" => new Outcome.Timed(outcome["upgrades"] is null ? null : Int(outcome, "upgrades")),
        "overTime" or "depleted" => new Outcome.OverTime(),
        "abandoned" => new Outcome.Abandoned(),
        "unknown" => new Outcome.Unknown(DecodeReason(Str(outcome, "reason"))),
        var kind => throw new FormatException($"unknown Outcome '{kind}'"),
    };

    private static string EncodeReason(UnknownReason reason) => reason switch
    {
        UnknownReason.LogWentSilent => "logWentSilent",
        UnknownReason.GameClosed => "gameClosed",
        UnknownReason.RecoveredAfterCrash => "recoveredAfterCrash",
        _ => throw new InvalidOperationException($"Cannot save an Unknown reason {reason}."),
    };

    private static UnknownReason DecodeReason(string reason) => reason switch
    {
        "logWentSilent" => UnknownReason.LogWentSilent,
        "gameClosed" => UnknownReason.GameClosed,
        "recoveredAfterCrash" => UnknownReason.RecoveredAfterCrash,
        _ => throw new FormatException($"unknown Unknown reason '{reason}'"),
    };

    private static JsonObject EncodeMember(RosterMember member)
    {
        var node = new JsonObject
        {
            ["name"] = member.Name,
            ["role"] = member.Role.ToString().ToLowerInvariant(),
            ["spec"] = member.Spec,
            ["className"] = member.ClassName,
            ["classSlug"] = member.ClassSlug,
        };
        if (member.Realm.Length > 0)
        {
            node["realm"] = member.Realm;
        }

        return node;
    }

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
        Str(member, "classSlug"))
    {
        // A file from before realms were kept has none.
        Realm = member["realm"] is null ? string.Empty : Str(member, "realm"),
    };

    private static JsonObject EncodeFootage(RunFootage footage)
    {
        var node = new JsonObject
        {
            ["locator"] = FootageResolverRegistry.Encode(footage.Locator),
            ["pov"] = footage.Pov,
        };
        if (footage.TwitchStart is { } start)
        {
            node["twitchStartMs"] = start.Milliseconds;
        }

        if (footage.Sync is { } sync)
        {
            node["sync"] = EncodeSync(sync);
        }

        if (footage.Check is { } check)
        {
            node["check"] = EncodeCheck(check);
        }

        return node;
    }

    private static RunFootage DecodeFootage(JsonObject footage)
    {
        var read = RunFootage.From(new FootageOffer(
            FootageResolverRegistry.Decode(Object(footage, "locator")),
            footage["twitchStartMs"] is { } start ? new FootageTime(start.GetValue<long>()) : null,
            Str(footage, "pov")));

        // A file from before Syncs were saved has none: the Footage keeps the one it starts with.
        if (footage["sync"] is JsonObject sync)
        {
            read = read with { Sync = DecodeSync(sync) };
        }

        return footage["check"] is JsonObject check ? read with { Check = DecodeCheck(check) } : read;
    }

    private static JsonObject EncodeCheck(FootageCheck check)
    {
        var node = new JsonObject { ["at"] = check.At.ToString("O", CultureInfo.InvariantCulture) };
        if (check.Problem is { } problem)
        {
            node["problem"] = problem;
        }

        return node;
    }

    private static FootageCheck DecodeCheck(JsonObject check) => new(
        DateTimeOffset.Parse(Str(check, "at"), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
        check["problem"] is null ? null : Str(check, "problem"));

    // The Anchors are a list so that a Sync can gain more of them without changing the file's shape. There is one for now.
    // How the user set it is left out of an estimate, and of a file from before it was kept.
    private static JsonObject EncodeSync(Sync sync)
    {
        var node = EncodeAnchoredSync(sync);
        if (sync.Setting is { } setting)
        {
            node["mark"] = setting.Mark switch
            {
                SyncMark.SyncHere => "syncHere",
                SyncMark.KeyStartIsHere => "keyStartIsHere",
                _ => throw new InvalidOperationException($"Cannot save a Sync mark {setting.Mark}."),
            };
            node["setAt"] = setting.At.ToString("O", CultureInfo.InvariantCulture);
        }

        return node;
    }

    private static JsonObject EncodeAnchoredSync(Sync sync) => new()
    {
        ["origin"] = sync.Origin switch
        {
            SyncOrigin.Estimated => "estimated",
            SyncOrigin.Set => "set",
            SyncOrigin.Recorded => "recorded",
            _ => throw new InvalidOperationException($"Cannot save a Sync of origin {sync.Origin}."),
        },
        ["anchors"] = new JsonArray(new JsonObject { ["footageMs"] = sync.Anchor.Footage.Milliseconds, ["logMs"] = sync.Anchor.Log.Milliseconds }),
    };

    private static Sync DecodeSync(JsonObject sync)
    {
        var anchor = Array(sync, "anchors").FirstOrDefault() ?? throw new FormatException("a Sync with no Anchor");
        var origin = Str(sync, "origin") switch
        {
            "estimated" => SyncOrigin.Estimated,
            "set" => SyncOrigin.Set,
            "recorded" => SyncOrigin.Recorded,
            var other => throw new FormatException($"unknown Sync origin '{other}'"),
        };
        SyncSetting? setting = null;
        if (sync["mark"] is not null)
        {
            var mark = Str(sync, "mark") switch
            {
                "syncHere" => SyncMark.SyncHere,
                "keyStartIsHere" => SyncMark.KeyStartIsHere,
                var other => throw new FormatException($"unknown Sync mark '{other}'"),
            };
            setting = new SyncSetting(mark, DateTimeOffset.Parse(Str(sync, "setAt"), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind));
        }

        return new Sync(new Anchor(new FootageTime(Long(anchor, "footageMs")), new LogTime(Long(anchor, "logMs"))), origin, setting);
    }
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
