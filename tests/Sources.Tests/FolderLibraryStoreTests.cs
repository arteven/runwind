using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Runwind.Core.Footage;
using Runwind.Core.Library;
using Runwind.Core.Logs;
using Runwind.Core.Runs;
using Runwind.Sources.Library;
using Runwind.Testing;
using Shouldly;

namespace Runwind.Sources.Tests;

// The folder store: the shared contract, then what is particular to folders on disk, against the
// committed fixture Library (tests/fixtures/runs).
public sealed class FolderLibraryStoreTests : LibraryStoreContract, IDisposable
{
    private readonly string _library = Path.Combine(Path.GetTempPath(), "runwind-tests-" + Guid.NewGuid().ToString("N"), "library");
    private readonly string _recordings = Path.Combine(Path.GetTempPath(), "runwind-tests-" + Guid.NewGuid().ToString("N"), "recordings");
    private readonly FakeLogger<FolderLibraryStore> _logger = new();

    protected override ILibraryStore CreateStore() => Store(RunFileCodec.Current);

    private FolderLibraryStore Store(RunFileCodec codec) => new(_library, () => _recordings, codec, _logger);

    public void Dispose()
    {
        foreach (var root in new[] { Path.GetDirectoryName(_library)!, Path.GetDirectoryName(_recordings)! })
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    private string FolderOf(RunId id) => Path.Combine(_library, id.Value);

    [Fact]
    public async Task The_fixture_Runs_are_read()
    {
        FixtureRuns.CopyTo(_library);

        var runs = await CreateStore().ScanAsync(TestContext.Current.CancellationToken);

        runs.Select(run => run.Id).ShouldBe([FixtureRuns.A.Id, FixtureRuns.B.Id, FixtureRuns.MurderRow.Id, FixtureRuns.Voidscar.Id], ignoreOrder: true);
        var a = runs.Single(run => run.Id == FixtureRuns.A.Id);
        a.Origin.ShouldBe(FixtureRuns.A.Origin);
        a.Summary.Roster.Single(member => member.Role == PartyRole.Healer).Name.ShouldBe("Healer1");
        a.Footage.Select(offer => offer.Platform).ShouldBe([FootagePlatform.YouTube, FootagePlatform.YouTube]);
        runs.Single(run => run.Id == FixtureRuns.B.Id).Summary.Outcome.ShouldBeOfType<Outcome.OverTime>();
    }

    [Fact]
    public async Task What_the_run_file_keeps_matches_what_the_snapshot_says()
    {
        FixtureRuns.CopyTo(_library);
        var store = CreateStore();

        foreach (var run in (await store.ScanAsync(TestContext.Current.CancellationToken)).Where(run => run.Origin is RunOrigin.RaiderIo))
        {
            var snapshot = await store.ReadFileAsync(run.Id, RaiderIoRunFactsReader.SnapshotFileName, TestContext.Current.CancellationToken);
            var facts = RaiderIoRunParser.Parse((RunOrigin.RaiderIo)run.Origin, snapshot).ShouldBeOfType<RunFactsResult.Parsed>().Facts;
            RunRecord.From(run.Id, facts).Summary.ShouldBe(run.Summary with { Roster = run.Summary.Roster }, new SummaryComparer(facts));
        }
    }

    [Fact]
    public async Task A_Run_is_one_folder_named_by_its_id_with_the_run_file_and_the_gzipped_snapshot()
    {
        var json = new RaiderIoRunJson();
        var run = NewRun(json, RunId.Parse("01J0KEYAAAAAAAAAAAAAAAAAAA"));

        await CreateStore().AddAsync(run, json.ToFiles(), TestContext.Current.CancellationToken);

        Directory.GetFiles(FolderOf(run.Id)).Select(Path.GetFileName).Order().ShouldBe(["rio.json.gz", "run.json"]);
        await using var gzip = new GZipStream(File.OpenRead(Path.Combine(FolderOf(run.Id), "rio.json.gz")), CompressionMode.Decompress);
        using var text = new MemoryStream();
        await gzip.CopyToAsync(text, TestContext.Current.CancellationToken);
        text.ToArray().ShouldBe(json.ToBytes());
    }

    [Fact]
    public async Task Files_are_written_to_a_temporary_file_and_renamed_so_none_is_left_behind()
    {
        var json = new RaiderIoRunJson();
        var run = NewRun(json, RunId.Parse("01J0KEYAAAAAAAAAAAAAAAAAAA"));

        await CreateStore().AddAsync(run, json.ToFiles(), TestContext.Current.CancellationToken);

        Directory.GetFiles(_library, "*.tmp", SearchOption.AllDirectories).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_Run_that_fails_to_write_leaves_no_folder_behind()
    {
        var json = new RaiderIoRunJson();
        var run = NewRun(json, RunId.Parse("01J0KEYAAAAAAAAAAAAAAAAAAA"));
        // A cancelled token fails the first write, after the folder was made.
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => CreateStore().AddAsync(run, json.ToFiles(), cancelled.Token));

        Directory.Exists(FolderOf(run.Id)).ShouldBeFalse();
        (await CreateStore().ScanAsync(TestContext.Current.CancellationToken)).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_Run_is_never_added_over_an_existing_folder()
    {
        var json = new RaiderIoRunJson();
        var run = NewRun(json, RunId.Parse("01J0KEYAAAAAAAAAAAAAAAAAAA"));
        var store = CreateStore();
        await store.AddAsync(run, json.ToFiles(), TestContext.Current.CancellationToken);

        await Should.ThrowAsync<IOException>(() => store.AddAsync(run, json.ToFiles(), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_snapshot_whose_Run_file_cannot_be_rewritten_leaves_the_old_snapshot()
    {
        var store = CreateStore();
        var before = new RaiderIoRunJson();
        var run = NewRun(before, RunId.Parse("01J0KEYAAAAAAAAAAAAAAAAAAA"));
        await store.AddAsync(run, before.ToFiles(), TestContext.Current.CancellationToken);
        var runFile = Path.Combine(FolderOf(run.Id), "run.json");
        File.Delete(runFile);
        Directory.CreateDirectory(runFile);
        await File.WriteAllTextAsync(Path.Combine(runFile, "blocker"), "x", TestContext.Current.CancellationToken);
        var now = new RaiderIoRunJson { Videos = [new("twitch", "2100000001", "Healer1", 95)] };

        // Moving a file onto a folder is an IOException on Linux and an UnauthorizedAccessException on Windows.
        await Should.ThrowAsync<Exception>(() => store.ReplaceFilesAsync(run, now.ToFiles(), TestContext.Current.CancellationToken));

        (await store.ReadFileAsync(run.Id, RaiderIoRunFactsReader.SnapshotFileName, TestContext.Current.CancellationToken)).ShouldBe(before.ToBytes());
    }

    [Fact]
    public async Task Raw_files_are_gzipped_beside_the_run_file_under_their_own_names()
    {
        var run = NewRun(new RaiderIoRunJson { Id = 5 }, RunId.Parse("01J0KEYAAAAAAAAAAAAAAAAAAA"));

        await CreateStore().AddAsync(run, [new RawFile("first.json", [1, 2, 3]), new RawFile("second.bin", [9])], TestContext.Current.CancellationToken);

        Directory.GetFiles(FolderOf(run.Id)).Select(Path.GetFileName).Order().ShouldBe(["first.json.gz", "run.json", "second.bin.gz"]);
        Gunzip(Path.Combine(FolderOf(run.Id), "first.json.gz")).ShouldBe([1, 2, 3]);
    }

    [Fact]
    public async Task The_run_file_is_written_after_every_raw_file()
    {
        var run = NewRun(new RaiderIoRunJson { Id = 5 }, RunId.Parse("01J0KEYAAAAAAAAAAAAAAAAAAA"));
        var files = Enumerable.Range(0, 5).Select(i => new RawFile($"file{i}.bin", new byte[100_000])).ToArray();

        await CreateStore().AddAsync(run, files, TestContext.Current.CancellationToken);

        // Each file is renamed into place with the time it was written, so the last one written is the newest.
        var runFile = File.GetLastWriteTimeUtc(Path.Combine(FolderOf(run.Id), "run.json"));
        foreach (var file in files)
        {
            File.GetLastWriteTimeUtc(Path.Combine(FolderOf(run.Id), file.Name + ".gz")).ShouldBeLessThanOrEqualTo(runFile);
        }
    }

    [Fact]
    public async Task A_Run_whose_second_raw_file_fails_to_write_is_not_kept_with_a_run_file_or_anything_else()
    {
        var run = NewRun(new RaiderIoRunJson { Id = 5 }, RunId.Parse("01J0KEYAAAAAAAAAAAAAAAAAAA"));
        // A file name too long for the disk fails its write, after the first file was in.
        var files = new[] { new RawFile("first.json", [1]), new RawFile(new string('x', 300), [2]) };

        await Should.ThrowAsync<IOException>(() => CreateStore().AddAsync(run, files, TestContext.Current.CancellationToken));

        Directory.Exists(FolderOf(run.Id)).ShouldBeFalse();
        (await CreateStore().ScanAsync(TestContext.Current.CancellationToken)).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_folder_with_raw_files_and_no_run_file_is_not_a_Run()
    {
        // What a crash before the last write leaves: the run file is written last, so the folder is not taken for a Run.
        var id = RunId.Parse("01J0KEYAAAAAAAAAAAAAAAAAAA");
        Directory.CreateDirectory(FolderOf(id));
        await File.WriteAllBytesAsync(Path.Combine(FolderOf(id), "first.json.gz"), [1], TestContext.Current.CancellationToken);

        (await CreateStore().ScanAsync(TestContext.Current.CancellationToken)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Replaced_raw_files_whose_Run_file_cannot_be_rewritten_leave_every_file_as_it_was()
    {
        var store = CreateStore();
        var run = NewRun(new RaiderIoRunJson { Id = 5 }, RunId.Parse("01J0KEYAAAAAAAAAAAAAAAAAAA"));
        await store.AddAsync(run, [new RawFile("a.json", [1])], TestContext.Current.CancellationToken);
        var runFile = Path.Combine(FolderOf(run.Id), "run.json");
        File.Delete(runFile);
        Directory.CreateDirectory(runFile);
        await File.WriteAllTextAsync(Path.Combine(runFile, "blocker"), "x", TestContext.Current.CancellationToken);

        await Should.ThrowAsync<Exception>(() => store.ReplaceFilesAsync(run, [new RawFile("a.json", [2]), new RawFile("new.json", [3])], TestContext.Current.CancellationToken));

        (await store.ReadFileAsync(run.Id, "a.json", TestContext.Current.CancellationToken)).ShouldBe([1]);
        File.Exists(Path.Combine(FolderOf(run.Id), "new.json.gz")).ShouldBeFalse();
    }

    [Fact]
    public async Task Removing_a_Run_deletes_its_folder()
    {
        var store = CreateStore();
        var json = new RaiderIoRunJson();
        var run = NewRun(json, RunId.Parse("01J0KEYAAAAAAAAAAAAAAAAAAA"));
        await store.AddAsync(run, json.ToFiles(), TestContext.Current.CancellationToken);

        await store.RemoveAsync(run.Id, TestContext.Current.CancellationToken);

        Directory.EnumerateFileSystemEntries(_library).ShouldBeEmpty();
        _logger.Collector.GetSnapshot().ShouldContain(record => record.Level == LogLevel.Information && record.Message.Contains(run.Id.Value));
    }

    // A recorded Run kept in the folder store, with its video written in the recordings folder.
    private async Task<RunRecord> RecordedRunWithVideoAsync(FolderLibraryStore store, string id = "01J0KEYAAAAAAAAAAAAAAAAAAA")
    {
        var json = new RaiderIoRunJson();
        var run = NewRun(json, RunId.Parse(id)) with
        {
            Footage = [new RunFootage(new FootageLocator.Local(id + ".mp4"), null, "Healer1", null)],
            Video = new VideoState.Recorded(),
        };
        await store.AddAsync(run, json.ToFiles(), TestContext.Current.CancellationToken);
        Directory.CreateDirectory(_recordings);
        await File.WriteAllBytesAsync(Path.Combine(_recordings, id + ".mp4"), [1, 2, 3], TestContext.Current.CancellationToken);
        return run;
    }

    [Fact]
    public async Task Removing_a_recorded_Run_deletes_its_Recording_and_leaves_the_other_files_in_the_recordings_folder()
    {
        var store = Store(RunFileCodec.Current);
        var run = await RecordedRunWithVideoAsync(store);
        await File.WriteAllBytesAsync(Path.Combine(_recordings, "01J0KEYBBBBBBBBBBBBBBBBBBB.mp4"), [9], TestContext.Current.CancellationToken);

        await store.RemoveAsync(run.Id, TestContext.Current.CancellationToken);

        Directory.EnumerateFileSystemEntries(_library).ShouldBeEmpty();
        Directory.EnumerateFiles(_recordings).Select(Path.GetFileName).ShouldBe(["01J0KEYBBBBBBBBBBBBBBBBBBB.mp4"]);
    }

    [Fact]
    public async Task Removing_a_recorded_Run_whose_Recording_is_already_gone_still_removes_the_Run()
    {
        var store = Store(RunFileCodec.Current);
        var run = await RecordedRunWithVideoAsync(store);
        File.Delete(Path.Combine(_recordings, run.Id.Value + ".mp4"));

        await store.RemoveAsync(run.Id, TestContext.Current.CancellationToken);

        Directory.EnumerateFileSystemEntries(_library).ShouldBeEmpty();
    }

    [Fact]
    public async Task Removing_a_recorded_Run_never_deletes_outside_the_recordings_folder()
    {
        var store = Store(RunFileCodec.Current);
        var run = await RecordedRunWithVideoAsync(store);
        var outside = Path.Combine(Path.GetDirectoryName(_recordings)!, "precious.mp4");
        await File.WriteAllBytesAsync(outside, [7], TestContext.Current.CancellationToken);
        var sneaky = run with { Footage = [new RunFootage(new FootageLocator.Local("../precious.mp4"), null, "Healer1", null)] };
        await store.SaveAsync(sneaky, TestContext.Current.CancellationToken);

        await store.RemoveAsync(run.Id, TestContext.Current.CancellationToken);

        File.Exists(outside).ShouldBeTrue();
        Directory.EnumerateFileSystemEntries(_library).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("..")]
    [InlineData(".")]
    public async Task A_Recording_named_for_a_folder_does_not_keep_the_removal_waiting_for_a_later_scan(string name)
    {
        var store = Store(RunFileCodec.Current);
        var run = await RecordedRunWithVideoAsync(store);
        var odd = run with { Footage = [new RunFootage(new FootageLocator.Local(name), null, "Healer1", null)] };
        await store.SaveAsync(odd, TestContext.Current.CancellationToken);

        await store.RemoveAsync(run.Id, TestContext.Current.CancellationToken);

        Directory.EnumerateFileSystemEntries(_library).ShouldBeEmpty();
        Directory.Exists(_recordings).ShouldBeTrue();
    }

    [Fact]
    public async Task A_Recording_that_cannot_be_deleted_leaves_the_removal_for_a_later_scan_to_finish()
    {
        var store = Store(RunFileCodec.Current);
        var run = await RecordedRunWithVideoAsync(store);
        var video = Path.Combine(_recordings, run.Id.Value + ".mp4");
        // A folder where the file is makes the delete fail.
        File.Delete(video);
        Directory.CreateDirectory(video);
        await File.WriteAllBytesAsync(Path.Combine(video, "blocker"), [1], TestContext.Current.CancellationToken);

        await store.RemoveAsync(run.Id, TestContext.Current.CancellationToken);

        // The Run is gone from the Library at once; what is left of it is not a Run, and stays until the video can go.
        (await store.ScanAsync(TestContext.Current.CancellationToken)).ShouldBeEmpty();
        Directory.Exists(FolderOf(run.Id) + FolderLibraryStore.RemovedSuffix).ShouldBeTrue();
        Directory.Delete(video, recursive: true);

        (await store.ScanAsync(TestContext.Current.CancellationToken)).ShouldBeEmpty();

        Directory.EnumerateFileSystemEntries(_library).ShouldBeEmpty();
    }

    [Fact]
    public async Task What_is_left_of_a_removal_cut_short_takes_its_Recording_with_it_when_the_next_scan_deletes_it()
    {
        var store = Store(RunFileCodec.Current);
        var run = await RecordedRunWithVideoAsync(store);
        Directory.Move(FolderOf(run.Id), FolderOf(run.Id) + FolderLibraryStore.RemovedSuffix);

        (await store.ScanAsync(TestContext.Current.CancellationToken)).ShouldBeEmpty();

        Directory.EnumerateFileSystemEntries(_library).ShouldBeEmpty();
        Directory.EnumerateFileSystemEntries(_recordings).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_Run_whose_folder_cannot_be_renamed_stays_whole()
    {
        var store = CreateStore();
        var json = new RaiderIoRunJson();
        var run = NewRun(json, RunId.Parse("01J0KEYAAAAAAAAAAAAAAAAAAA"));
        await store.AddAsync(run, json.ToFiles(), TestContext.Current.CancellationToken);
        // A file where the folder would be renamed to stops the rename.
        await File.WriteAllTextAsync(FolderOf(run.Id) + FolderLibraryStore.RemovedSuffix, string.Empty, TestContext.Current.CancellationToken);

        await Should.ThrowAsync<IOException>(() => store.RemoveAsync(run.Id, TestContext.Current.CancellationToken));

        (await store.ScanAsync(TestContext.Current.CancellationToken)).ShouldHaveSingleItem().Id.ShouldBe(run.Id);
        (await store.ReadFileAsync(run.Id, RaiderIoRunFactsReader.SnapshotFileName, TestContext.Current.CancellationToken)).ShouldBe(json.ToBytes());
    }

    [Fact]
    public async Task What_is_left_of_a_removal_cut_short_is_deleted_by_the_next_scan()
    {
        var left = FolderOf(RunId.Parse("01J0KEYAAAAAAAAAAAAAAAAAAA")) + FolderLibraryStore.RemovedSuffix;
        Directory.CreateDirectory(Path.Combine(left, FolderLibraryStore.LogFolderName));
        await File.WriteAllTextAsync(Path.Combine(left, FolderLibraryStore.RunFileName), "{}", TestContext.Current.CancellationToken);

        (await CreateStore().ScanAsync(TestContext.Current.CancellationToken)).ShouldBeEmpty();

        Directory.Exists(left).ShouldBeFalse();
    }

    [Fact]
    public async Task A_run_file_of_an_older_schema_is_upgraded_when_read_and_kept_upgraded()
    {
        FixtureRuns.CopyTo(_library);
        var codec = new RunFileCodec(3, [new RunFileUpgrade(2, file => { file["summary"]!["dungeon"] = "Upgraded"; return file; })]);

        var runs = await Store(codec).ScanAsync(TestContext.Current.CancellationToken);

        runs.Select(run => run.Summary.Dungeon).ShouldAllBe(dungeon => dungeon == "Upgraded");
        runs.Count.ShouldBe(FixtureRuns.All.Count + FixtureRuns.Recorded.Count);
        var onDisk = JsonNode.Parse(await File.ReadAllBytesAsync(Path.Combine(FolderOf(FixtureRuns.A.Id), "run.json"), TestContext.Current.CancellationToken))!;
        ((int)onDisk["schemaVersion"]!).ShouldBe(3);
        onDisk["summary"]!["dungeon"]!.GetValue<string>().ShouldBe("Upgraded");
        _logger.Collector.GetSnapshot().ShouldContain(record => record.Level == LogLevel.Information && record.Message.Contains("Upgraded Run", StringComparison.Ordinal));
        Directory.GetFiles(_library, "*.tmp", SearchOption.AllDirectories).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_schema_1_run_file_is_rewritten_with_Footage_locators()
    {
        FixtureRuns.CopyTo(_library);
        var path = Path.Combine(FolderOf(FixtureRuns.A.Id), "run.json");
        var old = JsonNode.Parse(await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken))!.AsObject();
        old["schemaVersion"] = 1;
        foreach (var footage in old["footage"]!.AsArray().Select(node => node!.AsObject()))
        {
            var locator = footage["locator"]!.AsObject();
            footage["platform"] = locator["type"]!.GetValue<string>();
            footage["videoId"] = locator["videoId"]!.GetValue<string>();
            footage.Remove("locator");
        }

        await File.WriteAllTextAsync(path, old.ToJsonString(), TestContext.Current.CancellationToken);

        await CreateStore().ScanAsync(TestContext.Current.CancellationToken);

        var onDisk = JsonNode.Parse(await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken))!;
        ((int)onDisk["schemaVersion"]!).ShouldBe(RunFileCodec.CurrentVersion);
        foreach (var footage in onDisk["footage"]!.AsArray().Select(node => node!.AsObject()))
        {
            footage["locator"]!["type"]!.GetValue<string>().ShouldBe("youtube");
            footage.ContainsKey("platform").ShouldBeFalse();
            footage.ContainsKey("videoId").ShouldBeFalse();
        }
    }

    [Fact]
    public async Task Folders_that_are_not_Runs_are_skipped_and_the_rest_still_load()
    {
        FixtureRuns.CopyTo(_library);
        Directory.CreateDirectory(Path.Combine(_library, "not-a-run"));
        Directory.CreateDirectory(FolderOf(RunId.Parse("01J0KEYMMMMMMMMMMMMMMMMMMM")));
        var garbled = FolderOf(RunId.Parse("01J0KEYEEEEEEEEEEEEEEEEEEE"));
        Directory.CreateDirectory(garbled);
        await File.WriteAllTextAsync(Path.Combine(garbled, "run.json"), "{ not json", TestContext.Current.CancellationToken);
        var newer = FolderOf(RunId.Parse("01J0KEYFFFFFFFFFFFFFFFFFFF"));
        Directory.CreateDirectory(newer);
        await File.WriteAllTextAsync(Path.Combine(newer, "run.json"), """{"schemaVersion":99}""", TestContext.Current.CancellationToken);
        var misnamed = FolderOf(RunId.Parse("01J0KEYGGGGGGGGGGGGGGGGGGG"));
        File.Copy(Path.Combine(FolderOf(FixtureRuns.A.Id), "run.json"), Path.Combine(Directory.CreateDirectory(misnamed).FullName, "run.json"));

        var runs = await CreateStore().ScanAsync(TestContext.Current.CancellationToken);

        runs.Select(run => run.Id).ShouldBe([FixtureRuns.A.Id, FixtureRuns.B.Id, FixtureRuns.MurderRow.Id, FixtureRuns.Voidscar.Id], ignoreOrder: true);
        _logger.Collector.GetSnapshot().Count(record => record.Level == LogLevel.Warning).ShouldBe(4);
    }

    [Fact]
    public async Task A_Library_folder_that_does_not_exist_yet_is_empty()
    {
        Directory.Exists(_library).ShouldBeFalse();

        (await CreateStore().ScanAsync(TestContext.Current.CancellationToken)).ShouldBeEmpty();
        Directory.Exists(_library).ShouldBeFalse();
    }

    private sealed class SummaryComparer(RunFacts facts) : IEqualityComparer<RunSummary>
    {
        public bool Equals(RunSummary? stored, RunSummary? fromSnapshot) =>
            stored is not null && fromSnapshot is not null
            && stored.Dungeon == facts.Dungeon && stored.Level == facts.Level && stored.Region == facts.Region
            && stored.CompletedAt == facts.CompletedAt && stored.ClearTime == facts.ClearTime && stored.Timer == facts.Timer
            && stored.Outcome == facts.Outcome && stored.Roster.SequenceEqual(facts.Roster);

        public int GetHashCode(RunSummary obj) => 0;
    }

    // Attaching a Log

    private async Task<RunRecord> AddedRunAsync()
    {
        var json = new RaiderIoRunJson { Id = 5 };
        var run = NewRun(json, RunId.Parse("01J0KEYAAAAAAAAAAAAAAAAAAA"));
        await CreateStore().AddAsync(run, json.ToFiles(), TestContext.Current.CancellationToken);
        return run with { Log = new LogLocator.WarcraftLogs("aBcDeFgH12345678", 3), Summary = run.Summary with { HasLog = true } };
    }

    private static byte[] Gunzip(string path)
    {
        using var input = new GZipStream(File.OpenRead(path), CompressionMode.Decompress);
        using var output = new MemoryStream();
        input.CopyTo(output);
        return output.ToArray();
    }

    [Fact]
    public async Task Each_response_of_a_Log_is_gzipped_into_the_Run_folder_under_the_report_and_fight()
    {
        var run = await AddedRunAsync();

        await CreateStore().AttachLogAsync(
            run,
            [new LogFile("report", "{\"a\":1}"u8.ToArray()), new LogFile("events-buffs-1", "{\"b\":2}"u8.ToArray())],
            TestContext.Current.CancellationToken);

        var logFolder = Path.Combine(FolderOf(run.Id), "log", "aBcDeFgH12345678-3");
        Directory.EnumerateFiles(logFolder).Select(Path.GetFileName).ShouldBe(["events-buffs-1.json.gz", "report.json.gz"], ignoreOrder: true);
        Gunzip(Path.Combine(logFolder, "report.json.gz")).ShouldBe("{\"a\":1}"u8.ToArray());
        Gunzip(Path.Combine(logFolder, "events-buffs-1.json.gz")).ShouldBe("{\"b\":2}"u8.ToArray());
    }

    [Fact]
    public async Task A_Log_that_fails_to_write_leaves_the_Run_without_one_and_nothing_partial_behind()
    {
        var run = await AddedRunAsync();

        // The second file's folder doesn't exist, so the write throws after the first is already down.
        await Should.ThrowAsync<IOException>(() => CreateStore().AttachLogAsync(
            run,
            [new LogFile("report", "{}"u8.ToArray()), new LogFile("missing/folder", "{}"u8.ToArray())],
            TestContext.Current.CancellationToken));

        Directory.Exists(Path.Combine(FolderOf(run.Id), "log")).ShouldBeTrue();
        Directory.EnumerateFileSystemEntries(Path.Combine(FolderOf(run.Id), "log")).ShouldBeEmpty();
        var scanned = (await CreateStore().ScanAsync(TestContext.Current.CancellationToken)).ShouldHaveSingleItem();
        scanned.Log.ShouldBeNull();
        scanned.Summary.HasLog.ShouldBeFalse();
    }

    [Fact]
    public async Task A_Run_file_that_cannot_be_rewritten_removes_the_Log_folder_without_a_spurious_warning()
    {
        var run = await AddedRunAsync();

        // run.json can't be replaced by a file when a non-empty folder stands in its place: the failure comes after the Log folder is in place.
        var runFile = Path.Combine(FolderOf(run.Id), "run.json");
        File.Delete(runFile);
        Directory.CreateDirectory(runFile);
        await File.WriteAllTextAsync(Path.Combine(runFile, "blocker"), "x", TestContext.Current.CancellationToken);

        // Moving a file onto a folder is an IOException on Linux and an UnauthorizedAccessException on Windows.
        var failure = await Should.ThrowAsync<Exception>(() => CreateStore().AttachLogAsync(run, [new LogFile("report", "{}"u8.ToArray())], TestContext.Current.CancellationToken));
        failure.ShouldBeOfType(OperatingSystem.IsWindows() ? typeof(UnauthorizedAccessException) : typeof(IOException));

        Directory.EnumerateFileSystemEntries(Path.Combine(FolderOf(run.Id), "log")).ShouldBeEmpty();
        _logger.Collector.GetSnapshot().ShouldNotContain(record => record.Level == LogLevel.Warning);
    }

    [Fact]
    public async Task A_Log_folder_left_by_an_attach_that_never_finished_is_replaced()
    {
        var run = await AddedRunAsync();
        var logFolder = Path.Combine(FolderOf(run.Id), "log", "aBcDeFgH12345678-3");
        Directory.CreateDirectory(logFolder);
        await File.WriteAllTextAsync(Path.Combine(logFolder, "stale.json.gz"), "old", TestContext.Current.CancellationToken);

        await CreateStore().AttachLogAsync(run, [new LogFile("report", "{}"u8.ToArray())], TestContext.Current.CancellationToken);

        Directory.EnumerateFiles(logFolder).Select(Path.GetFileName).ShouldBe(["report.json.gz"]);
    }

    [Fact]
    public async Task Attaching_a_Log_is_logged()
    {
        var run = await AddedRunAsync();

        await CreateStore().AttachLogAsync(run, [new LogFile("report", "{}"u8.ToArray())], TestContext.Current.CancellationToken);

        _logger.Collector.GetSnapshot().ShouldContain(record => record.Level == LogLevel.Information && record.Message.Contains("Kept the Log", StringComparison.Ordinal));
    }

    // Replacing a Log

    [Fact]
    public async Task A_Log_replaced_in_place_reads_back_as_the_new_copy_with_no_old_one_left_beside_it()
    {
        var run = await AddedRunAsync();
        var store = CreateStore();
        await store.AttachLogAsync(run, [new LogFile("report", "{\"copy\":1}"u8.ToArray()), new LogFile("events-buffs-1", "{}"u8.ToArray())], TestContext.Current.CancellationToken);

        await store.AttachLogAsync(run, [new LogFile("report", "{\"copy\":2}"u8.ToArray())], TestContext.Current.CancellationToken);

        var files = await store.ReadLogAsync(run, TestContext.Current.CancellationToken);
        files.Select(file => (file.Name, Encoding.UTF8.GetString(file.Body))).ShouldBe([("report", "{\"copy\":2}")]);
        Directory.EnumerateDirectories(Path.Combine(FolderOf(run.Id), "log")).Select(Path.GetFileName).ShouldBe(["aBcDeFgH12345678-3"]);
    }

    [Fact]
    public async Task A_replacement_that_fails_after_the_new_copy_is_in_place_puts_the_old_copy_back()
    {
        var run = await AddedRunAsync();
        var store = CreateStore();
        await store.AttachLogAsync(run, [new LogFile("report", "{\"copy\":1}"u8.ToArray())], TestContext.Current.CancellationToken);

        // run.json can't be replaced by a file when a non-empty folder stands in its place: the failure comes after the new copy is moved in.
        var runFile = Path.Combine(FolderOf(run.Id), "run.json");
        File.Delete(runFile);
        Directory.CreateDirectory(runFile);
        await File.WriteAllTextAsync(Path.Combine(runFile, "blocker"), "x", TestContext.Current.CancellationToken);

        await Should.ThrowAsync<Exception>(() => store.AttachLogAsync(run, [new LogFile("report", "{\"copy\":2}"u8.ToArray())], TestContext.Current.CancellationToken));

        var files = await store.ReadLogAsync(run, TestContext.Current.CancellationToken);
        files.Select(file => (file.Name, Encoding.UTF8.GetString(file.Body))).ShouldBe([("report", "{\"copy\":1}")]);
        Directory.EnumerateDirectories(Path.Combine(FolderOf(run.Id), "log")).Select(Path.GetFileName).ShouldBe(["aBcDeFgH12345678-3"]);
    }

    [Fact]
    public async Task A_replacement_cut_short_between_setting_the_old_copy_aside_and_moving_the_new_one_in_is_recovered_by_the_next()
    {
        var run = await AddedRunAsync();
        var store = CreateStore();
        await store.AttachLogAsync(run, [new LogFile("report", "{\"copy\":1}"u8.ToArray())], TestContext.Current.CancellationToken);
        var logFolder = Path.Combine(FolderOf(run.Id), "log", "aBcDeFgH12345678-3");
        Directory.Move(logFolder, logFolder + ".old");

        await store.AttachLogAsync(run, [new LogFile("report", "{\"copy\":2}"u8.ToArray())], TestContext.Current.CancellationToken);

        var files = await store.ReadLogAsync(run, TestContext.Current.CancellationToken);
        files.Select(file => Encoding.UTF8.GetString(file.Body)).ShouldBe(["{\"copy\":2}"]);
        Directory.EnumerateDirectories(Path.Combine(FolderOf(run.Id), "log")).Select(Path.GetFileName).ShouldBe(["aBcDeFgH12345678-3"]);
    }

    [Fact]
    public async Task A_replacement_cut_short_between_setting_the_old_copy_aside_and_moving_the_new_one_in_is_repaired_on_read()
    {
        var run = await AddedRunAsync();
        var store = CreateStore();
        await store.AttachLogAsync(run, [new LogFile("report", "{\"copy\":1}"u8.ToArray())], TestContext.Current.CancellationToken);
        var logFolder = Path.Combine(FolderOf(run.Id), "log", "aBcDeFgH12345678-3");
        Directory.Move(logFolder, logFolder + ".old");

        var files = await store.ReadLogAsync(run, TestContext.Current.CancellationToken);

        files.Select(file => Encoding.UTF8.GetString(file.Body)).ShouldBe(["{\"copy\":1}"]);
        Directory.EnumerateDirectories(Path.Combine(FolderOf(run.Id), "log")).Select(Path.GetFileName).ShouldBe(["aBcDeFgH12345678-3"]);
        _logger.Collector.GetSnapshot().ShouldContain(record => record.Level == LogLevel.Warning && record.Message.Contains("Put back", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_Log_replaced_by_one_of_another_report_leaves_only_the_new_folder()
    {
        var run = await AddedRunAsync();
        var store = CreateStore();
        await store.AttachLogAsync(run, [new LogFile("report", "{\"copy\":1}"u8.ToArray())], TestContext.Current.CancellationToken);
        var other = run with { Log = new LogLocator.WarcraftLogs("zYxWvUtS87654321", 5) };

        await store.AttachLogAsync(other, [new LogFile("report", "{\"copy\":2}"u8.ToArray())], TestContext.Current.CancellationToken);

        Directory.EnumerateDirectories(Path.Combine(FolderOf(run.Id), "log")).Select(Path.GetFileName).ShouldBe(["zYxWvUtS87654321-5"]);
        (await store.ReadLogAsync(other, TestContext.Current.CancellationToken)).Single().Body.ShouldBe("{\"copy\":2}"u8.ToArray());
    }
}
