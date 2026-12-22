using System.Text;
using System.Text.Json.Nodes;
using Runwind.Core.Footage;
using Runwind.Core.Library;
using Runwind.Core.Logs;
using Runwind.Core.Runs;
using Runwind.Core.Time;
using Runwind.Testing;
using Shouldly;

namespace Runwind.Core.Tests;

public class RunFileCodecTests
{
    private static RunRecord Record(RaiderIoRunJson json)
    {
        var facts = RaiderIoRunParser.Parse(json.Origin, json.ToBytes()).ShouldBeOfType<RunFactsResult.Parsed>().Facts;
        return RunRecord.From(RunId.Parse("01J0KEYAAAAAAAAAAAAAAAAAAA"), facts);
    }

    [Fact]
    public void A_Run_survives_being_written_and_read()
    {
        var run = Record(new RaiderIoRunJson
        {
            Chests = 3,
            Videos = [new("twitch", "2100000001", "Healer1", 12.25), new("youtube", "abcDEF12345", "Tank1")],
        });

        var read = RunFileCodec.Current.Decode(RunFileCodec.Current.Encode(run)).ShouldBeOfType<RunFileRead.Read>();

        read.Upgraded.ShouldBeFalse();
        read.Run.ShouldBe(run, new RunRecordComparer());
        read.Run.Footage.ShouldBe(run.Footage);
        read.Run.Footage[0].TwitchStart.ShouldBe(new FootageTime(12_250));
    }

    [Fact]
    public void The_character_a_recorded_Run_was_played_as_survives_being_written_and_read_and_is_absent_when_none()
    {
        var run = Record(new RaiderIoRunJson());

        var played = RunFileCodec.Current.Decode(RunFileCodec.Current.Encode(run with { Summary = run.Summary with { PlayedAs = "Pookiexo" } })).ShouldBeOfType<RunFileRead.Read>();
        var none = RunFileCodec.Current.Decode(RunFileCodec.Current.Encode(run)).ShouldBeOfType<RunFileRead.Read>();

        played.Run.Summary.PlayedAs.ShouldBe("Pookiexo");
        none.Run.Summary.PlayedAs.ShouldBeNull();
        JsonNode.Parse(RunFileCodec.Current.Encode(run))!.AsObject()["summary"]!.AsObject().ContainsKey("playedAs").ShouldBeFalse();
    }

    [Fact]
    public void Twitch_Footage_gets_its_estimated_Sync_when_the_Run_is_kept_and_YouTube_Footage_none()
    {
        var run = Record(new RaiderIoRunJson
        {
            Videos = [new("twitch", "2100000001", "Healer1", 95), new("youtube", "abcDEF12345", "Tank1"), new("twitch", "2100000002", "Dps1")],
        });

        run.Footage[0].Sync.ShouldBe(Sync.EstimateTwitch(new FootageTime(95_000)));
        run.Footage[1].Sync.ShouldBeNull();
        // Raider.IO gives no start time: there is nothing to estimate from.
        run.Footage[2].Sync.ShouldBeNull();
    }

    [Fact]
    public void Each_Footage_keeps_its_own_Sync_in_the_file()
    {
        var run = Record(new RaiderIoRunJson { Videos = [new("twitch", "2100000001", "Healer1", 95), new("twitch", "2100000002", "Tank1", 30)] });
        var set = new Sync(new Anchor(new FootageTime(11_795_300), new LogTime(8000)), SyncOrigin.Set);
        run = run with { Footage = run.Footage.SetItem(1, run.Footage[1] with { Sync = set }) };

        var read = RunFileCodec.Current.Decode(RunFileCodec.Current.Encode(run)).ShouldBeOfType<RunFileRead.Read>();

        read.Run.Footage[0].Sync.ShouldBe(Sync.EstimateTwitch(new FootageTime(95_000)));
        read.Run.Footage[1].Sync.ShouldBe(set);
    }

    [Fact]
    public void A_Sync_from_a_recording_is_kept_in_the_file_with_a_negative_Anchor_too()
    {
        var run = Record(new RaiderIoRunJson { Videos = [new("twitch", "2100000001", "Healer1", 95), new("twitch", "2100000002", "Tank1", 30)] });
        var late = Sync.FromRecording(new FootageTime(-4_500));
        run = run with { Footage = run.Footage.SetItem(0, run.Footage[0] with { Sync = Sync.FromRecording(new FootageTime(31_200)) }).SetItem(1, run.Footage[1] with { Sync = late }) };

        var read = RunFileCodec.Current.Decode(RunFileCodec.Current.Encode(run)).ShouldBeOfType<RunFileRead.Read>();

        read.Run.Footage[0].Sync.ShouldBe(Sync.FromRecording(new FootageTime(31_200)));
        read.Run.Footage[1].Sync.ShouldBe(late);
    }

    [Fact]
    public void A_Saved_Run_reads_back_Saved_and_a_Temporary_one_has_no_saved_field()
    {
        var run = Record(new RaiderIoRunJson { Videos = [new("twitch", "2100000001", "Healer1", 95)] });

        JsonNode.Parse(RunFileCodec.Current.Encode(run))!.AsObject().ContainsKey("saved").ShouldBeFalse();
        var saved = RunFileCodec.Current.Decode(RunFileCodec.Current.Encode(run with { Saved = true })).ShouldBeOfType<RunFileRead.Read>();

        saved.Run.Saved.ShouldBeTrue();
        RunFileCodec.Current.Decode(RunFileCodec.Current.Encode(run)).ShouldBeOfType<RunFileRead.Read>().Run.Saved.ShouldBeFalse();
    }

    [Fact]
    public void A_Run_kept_before_Syncs_were_saved_reads_with_the_estimate()
    {
        var file = JsonNode.Parse(RunFileCodec.Current.Encode(Record(new RaiderIoRunJson { Videos = [new("twitch", "2100000001", "Healer1", 95)] })))!.AsObject();
        file["footage"]![0]!.AsObject().Remove("sync");

        var read = RunFileCodec.Current.Decode(Encoding.UTF8.GetBytes(file.ToJsonString())).ShouldBeOfType<RunFileRead.Read>();

        read.Run.Footage[0].Sync.ShouldBe(Sync.EstimateTwitch(new FootageTime(95_000)));
    }

    [Theory]
    [InlineData("""{"origin":"estimated","anchors":[]}""")]
    [InlineData("""{"origin":"guessed","anchors":[{"footageMs":1,"logMs":0}]}""")]
    [InlineData("""{"origin":"set"}""")]
    public void A_Sync_that_cannot_be_read_makes_the_file_unreadable(string sync)
    {
        var file = JsonNode.Parse(RunFileCodec.Current.Encode(Record(new RaiderIoRunJson { Videos = [new("twitch", "2100000001", "Healer1", 95)] })))!.AsObject();
        file["footage"]![0]!["sync"] = JsonNode.Parse(sync);

        RunFileCodec.Current.Decode(Encoding.UTF8.GetBytes(file.ToJsonString())).ShouldBeOfType<RunFileRead.Unreadable>();
    }

    [Fact]
    public void The_Tracked_player_changes_and_each_member_s_realm_are_kept_in_the_file()
    {
        var run = Record(new RaiderIoRunJson()) with
        {
            TrackedChanges = [new("Healer1", "hyjal", Tracked: false), new("Dps1", "hyjal", Tracked: true)],
        };

        var read = RunFileCodec.Current.Decode(RunFileCodec.Current.Encode(run)).ShouldBeOfType<RunFileRead.Read>();

        read.Run.TrackedChanges.ShouldBe(run.TrackedChanges);
        read.Run.Summary.Roster.Select(member => member.Realm).ShouldAllBe(realm => realm == "hyjal");
    }

    [Fact]
    public void A_Run_with_every_player_at_their_role_s_default_has_no_Tracked_players_in_its_file()
    {
        var bytes = RunFileCodec.Current.Encode(Record(new RaiderIoRunJson()));

        Encoding.UTF8.GetString(bytes).ShouldNotContain("trackedChanges");
        RunFileCodec.Current.Decode(bytes).ShouldBeOfType<RunFileRead.Read>().Run.TrackedChanges.ShouldBeEmpty();
    }

    [Fact]
    public void A_Run_kept_before_realms_were_reads_with_none()
    {
        var file = JsonNode.Parse(RunFileCodec.Current.Encode(Record(new RaiderIoRunJson())))!.AsObject();
        file["summary"]!["roster"]![0]!.AsObject().Remove("realm");

        var read = RunFileCodec.Current.Decode(Encoding.UTF8.GetBytes(file.ToJsonString())).ShouldBeOfType<RunFileRead.Read>();

        read.Run.Summary.Roster[0].Realm.ShouldBeEmpty();
    }

    [Fact]
    public void A_Run_with_a_Log_keeps_where_it_is()
    {
        var run = Record(new RaiderIoRunJson()) with { Log = new LogLocator.WarcraftLogs("aBcDeFgH12345678", 3) };

        var read = RunFileCodec.Current.Decode(RunFileCodec.Current.Encode(run)).ShouldBeOfType<RunFileRead.Read>();

        read.Run.Log.ShouldBe(new LogLocator.WarcraftLogs("aBcDeFgH12345678", 3));
    }

    [Fact]
    public void A_Run_without_a_Log_has_none_in_its_file()
    {
        var bytes = RunFileCodec.Current.Encode(Record(new RaiderIoRunJson()));

        Encoding.UTF8.GetString(bytes).ShouldNotContain("\"log\"");
        RunFileCodec.Current.Decode(bytes).ShouldBeOfType<RunFileRead.Read>().Run.Log.ShouldBeNull();
    }

    [Fact]
    public void A_Log_of_an_unknown_type_makes_the_file_unreadable()
    {
        var root = JsonNode.Parse(RunFileCodec.Current.Encode(Record(new RaiderIoRunJson())))!.AsObject();
        root["log"] = new JsonObject { ["type"] = "tapedeck" };

        RunFileCodec.Current.Decode(Encoding.UTF8.GetBytes(root.ToJsonString())).ShouldBeOfType<RunFileRead.Unreadable>();
    }

    public static TheoryData<Outcome> Outcomes => new()
    {
        new Outcome.Timed(2),
        new Outcome.Timed(),
        new Outcome.OverTime(),
        new Outcome.Abandoned(),
        new Outcome.Unknown(UnknownReason.LogWentSilent),
        new Outcome.Unknown(UnknownReason.GameClosed),
        new Outcome.Unknown(UnknownReason.RecoveredAfterCrash),
    };

    [Theory]
    [MemberData(nameof(Outcomes))]
    public void Every_Outcome_survives_being_written_and_read(Outcome outcome)
    {
        var run = Record(new RaiderIoRunJson());
        run = run with { Summary = run.Summary with { Outcome = outcome } };

        var read = RunFileCodec.Current.Decode(RunFileCodec.Current.Encode(run)).ShouldBeOfType<RunFileRead.Read>();

        read.Upgraded.ShouldBeFalse();
        read.Run.Summary.Outcome.ShouldBe(outcome);
    }

    [Fact]
    public void A_Timed_without_an_upgrade_count_is_written_without_one()
    {
        var run = Record(new RaiderIoRunJson());
        run = run with { Summary = run.Summary with { Outcome = new Outcome.Timed() } };

        var outcome = JsonNode.Parse(RunFileCodec.Current.Encode(run))!["summary"]!["outcome"]!.AsObject();

        outcome["kind"]!.GetValue<string>().ShouldBe("timed");
        outcome.ContainsKey("upgrades").ShouldBeFalse();
    }

    [Theory]
    [InlineData("""{ "kind": "timed", "upgrades": 3 }""", 3)]
    [InlineData("""{ "kind": "depleted" }""", null)]
    public void A_file_from_before_the_Outcome_still_reads(string result, int? upgrades)
    {
        // The old file keeps it under "result", with the kinds "timed" and "depleted".
        var root = JsonNode.Parse(RunFileCodec.Current.Encode(Record(new RaiderIoRunJson())))!.AsObject();
        var summary = root["summary"]!.AsObject();
        summary.Remove("outcome");
        summary["result"] = JsonNode.Parse(result);

        var read = RunFileCodec.Current.Decode(Encoding.UTF8.GetBytes(root.ToJsonString())).ShouldBeOfType<RunFileRead.Read>();

        read.Run.Summary.Outcome.ShouldBe(upgrades is { } count ? new Outcome.Timed(count) : new Outcome.OverTime());
    }

    [Theory]
    [InlineData("""{ "kind": "sunk" }""")]
    [InlineData("""{ "kind": "unknown", "reason": "aliens" }""")]
    [InlineData("""{ "kind": "unknown" }""")]
    public void An_Outcome_of_an_unknown_kind_or_reason_makes_the_file_unreadable(string outcome)
    {
        var root = JsonNode.Parse(RunFileCodec.Current.Encode(Record(new RaiderIoRunJson())))!.AsObject();
        root["summary"]!["outcome"] = JsonNode.Parse(outcome);

        RunFileCodec.Current.Decode(Encoding.UTF8.GetBytes(root.ToJsonString())).ShouldBeOfType<RunFileRead.Unreadable>();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("the video was removed")]
    public void The_last_availability_check_of_each_Footage_survives(string? problem)
    {
        var run = Record(new RaiderIoRunJson { Videos = [new("twitch", "2100000001", "Healer1", 95)] });
        var check = new FootageCheck(new DateTimeOffset(2026, 12, 9, 18, 30, 0, TimeSpan.Zero), problem);
        run = run with { Footage = [run.Footage[0] with { Check = check }] };

        var read = RunFileCodec.Current.Decode(RunFileCodec.Current.Encode(run)).ShouldBeOfType<RunFileRead.Read>().Run;

        read.Footage[0].Check.ShouldBe(check);
    }

    [Fact]
    public void Footage_from_before_checks_were_kept_has_none()
    {
        var run = Record(new RaiderIoRunJson { Videos = [new("twitch", "2100000001", "Healer1", 95)] });

        var read = RunFileCodec.Current.Decode(RunFileCodec.Current.Encode(run)).ShouldBeOfType<RunFileRead.Read>().Run;

        read.Footage[0].Check.ShouldBeNull();
    }

    [Fact]
    public void Footage_is_written_by_its_locator()
    {
        var run = Record(new RaiderIoRunJson { Videos = [new("twitch", "2100000001", "Healer1", 95), new("youtube", "abcDEF12345", "Tank1")] });

        var footage = JsonNode.Parse(RunFileCodec.Current.Encode(run))!["footage"]!.AsArray();

        footage[0]!["locator"]!.ToJsonString().ShouldBe("""{"type":"twitch","videoId":"2100000001"}""");
        footage[1]!["locator"]!.ToJsonString().ShouldBe("""{"type":"youtube","videoId":"abcDEF12345"}""");
        footage[0]!.AsObject().ContainsKey("platform").ShouldBeFalse();
        footage[0]!.AsObject().ContainsKey("videoId").ShouldBeFalse();
    }

    [Fact]
    public void A_file_written_with_a_platform_and_a_video_id_is_upgraded_to_a_locator()
    {
        var run = Record(new RaiderIoRunJson { Videos = [new("twitch", "2100000001", "Healer1", 95), new("youtube", "abcDEF12345", "Tank1")] });
        var old = JsonNode.Parse(RunFileCodec.Current.Encode(run))!.AsObject();
        old["schemaVersion"] = 1;
        foreach (var footage in old["footage"]!.AsArray().Select(node => node!.AsObject()))
        {
            var locator = footage["locator"]!.AsObject();
            footage["platform"] = locator["type"]!.GetValue<string>();
            footage["videoId"] = locator["videoId"]!.GetValue<string>();
            footage.Remove("locator");
        }

        var read = RunFileCodec.Current.Decode(Encoding.UTF8.GetBytes(old.ToJsonString())).ShouldBeOfType<RunFileRead.Read>();

        read.Upgraded.ShouldBeTrue();
        read.FromVersion.ShouldBe(1);
        read.Run.Footage.ShouldBe(run.Footage);
        read.Run.Footage.Select(footage => footage.Locator)
            .ShouldBe([new FootageLocator.Twitch("2100000001"), new FootageLocator.YouTube("abcDEF12345")]);
    }

    [Fact]
    public void Footage_of_an_unknown_type_makes_the_file_unreadable()
    {
        var file = JsonNode.Parse(RunFileCodec.Current.Encode(Record(new RaiderIoRunJson { Videos = [new("youtube", "abcDEF12345", "Tank1")] })))!.AsObject();
        file["footage"]![0]!["locator"]!["type"] = "vimeo";

        RunFileCodec.Current.Decode(Encoding.UTF8.GetBytes(file.ToJsonString())).ShouldBeOfType<RunFileRead.Unreadable>();
    }

    [Fact]
    public void The_file_names_its_schema_version()
    {
        var json = JsonNode.Parse(RunFileCodec.Current.Encode(Record(new RaiderIoRunJson())))!;

        ((int)json["schemaVersion"]!).ShouldBe(RunFileCodec.CurrentVersion);
    }

    [Fact]
    public void A_file_of_an_older_schema_is_upgraded_one_step_at_a_time_when_read()
    {
        // A future schema 3 that renamed "dungeon" twice on the way: each step takes a file one version on.
        var codec = new RunFileCodec(3,
        [
            new RunFileUpgrade(1, file => { Rename((JsonObject)file["summary"]!, "dungeon", "dungeonName"); return file; }),
            new RunFileUpgrade(2, file => { Rename((JsonObject)file["summary"]!, "dungeonName", "dungeon"); return file; }),
        ]);
        var old = JsonNode.Parse(RunFileCodec.Current.Encode(Record(new RaiderIoRunJson { Dungeon = "Darkflame Cleft" })))!.AsObject();
        old["schemaVersion"] = 1;

        var read = codec.Decode(Encoding.UTF8.GetBytes(old.ToJsonString())).ShouldBeOfType<RunFileRead.Read>();

        read.Upgraded.ShouldBeTrue();
        read.FromVersion.ShouldBe(1);
        read.Run.Summary.Dungeon.ShouldBe("Darkflame Cleft");
        ((int)JsonNode.Parse(codec.Encode(read.Run))!["schemaVersion"]!).ShouldBe(3);
    }

    [Fact]
    public void A_file_with_no_upgrade_for_its_version_is_unreadable()
    {
        var codec = new RunFileCodec(RunFileCodec.CurrentVersion + 1, []);

        codec.Decode(RunFileCodec.Current.Encode(Record(new RaiderIoRunJson()))).ShouldBeOfType<RunFileRead.Unreadable>();
    }

    [Fact]
    public void A_file_from_a_newer_Runwind_is_refused()
    {
        var newer = JsonNode.Parse(RunFileCodec.Current.Encode(Record(new RaiderIoRunJson())))!.AsObject();
        newer["schemaVersion"] = RunFileCodec.CurrentVersion + 1;

        RunFileCodec.Current.Decode(Encoding.UTF8.GetBytes(newer.ToJsonString())).ShouldBe(new RunFileRead.TooNew(RunFileCodec.CurrentVersion + 1));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("""{"schemaVersion":1,"id":"nope"}""")]
    [InlineData("""{"schemaVersion":1.5}""")]
    [InlineData("""{"schemaVersion":"1"}""")]
    public void A_file_that_is_not_a_Run_is_unreadable(string text)
    {
        RunFileCodec.Current.Decode(Encoding.UTF8.GetBytes(text)).ShouldBeOfType<RunFileRead.Unreadable>();
    }

    [Fact]
    public void A_field_of_the_wrong_kind_is_unreadable()
    {
        var file = JsonNode.Parse(RunFileCodec.Current.Encode(Record(new RaiderIoRunJson())))!.AsObject();
        file["summary"]!["hasLog"] = "yes";

        RunFileCodec.Current.Decode(Encoding.UTF8.GetBytes(file.ToJsonString())).ShouldBeOfType<RunFileRead.Unreadable>();
    }

    [Fact]
    public void A_number_out_of_range_is_unreadable()
    {
        var file = JsonNode.Parse(RunFileCodec.Current.Encode(Record(new RaiderIoRunJson())))!.AsObject();
        file["summary"]!["level"] = long.MaxValue;

        RunFileCodec.Current.Decode(Encoding.UTF8.GetBytes(file.ToJsonString())).ShouldBeOfType<RunFileRead.Unreadable>();
    }

    [Fact]
    public void An_origin_of_an_unknown_type_is_unreadable()
    {
        var file = JsonNode.Parse(RunFileCodec.Current.Encode(Record(new RaiderIoRunJson())))!.AsObject();
        file["origin"]!["type"] = "somewhere-else";

        RunFileCodec.Current.Decode(Encoding.UTF8.GetBytes(file.ToJsonString())).ShouldBeOfType<RunFileRead.Unreadable>();
    }

    private static void Rename(JsonObject parent, string from, string to)
    {
        var value = parent[from]!.DeepClone();
        parent.Remove(from);
        parent[to] = value;
    }

    // Records with ImmutableArray members compare by reference, so compare the parts that matter.
    private sealed class RunRecordComparer : IEqualityComparer<RunRecord>
    {
        public bool Equals(RunRecord? x, RunRecord? y) =>
            x is not null && y is not null
            && x.Id == y.Id && x.Origin == y.Origin
            && x.Summary.Dungeon == y.Summary.Dungeon && x.Summary.Level == y.Summary.Level && x.Summary.Region == y.Summary.Region
            && x.Summary.CompletedAt == y.Summary.CompletedAt && x.Summary.ClearTime == y.Summary.ClearTime && x.Summary.Timer == y.Summary.Timer
            && x.Summary.Outcome == y.Summary.Outcome && x.Summary.HasLog == y.Summary.HasLog
            && x.Summary.Roster.SequenceEqual(y.Summary.Roster);

        public int GetHashCode(RunRecord obj) => obj.Id.GetHashCode();
    }

    [Theory]
    [InlineData(SyncMark.SyncHere)]
    [InlineData(SyncMark.KeyStartIsHere)]
    public void How_and_when_a_Sync_was_set_is_kept_in_the_file(SyncMark mark)
    {
        var run = Record(new RaiderIoRunJson { Videos = [new("twitch", "2100000001", "Healer1", 95)] });
        var at = new DateTimeOffset(2026, 12, 9, 18, 30, 0, TimeSpan.Zero);
        var set = mark == SyncMark.SyncHere ? Sync.Here(new FootageTime(500_000), new LogTime(60_000), at) : Sync.AtKeyStart(new FootageTime(500_000), at);
        run = run with { Footage = [run.Footage[0] with { Sync = set }] };

        var read = RunFileCodec.Current.Decode(RunFileCodec.Current.Encode(run)).ShouldBeOfType<RunFileRead.Read>();

        read.Run.Footage[0].Sync.ShouldBe(set);
    }
}
