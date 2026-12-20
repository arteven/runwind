using System.IO.Compression;
using Microsoft.Extensions.Logging.Testing;
using Runwind.Core.CombatLog;
using Runwind.Core.Footage;
using Runwind.Core.Library;
using Runwind.Core.Logs;
using Runwind.Core.Runs;
using Runwind.Sources.Footage;
using Runwind.Sources.Library;
using Runwind.Testing;
using Shouldly;

namespace Runwind.Sources.Tests;

// A recorded Run in a folder: its Log slice is log/local/slice.txt.gz, written with the Run, and read back whole.
public sealed class RecordedRunStoreTests : IDisposable
{
    private readonly string _library = Path.Combine(Path.GetTempPath(), "runwind-tests-" + Guid.NewGuid().ToString("N"), "library");

    public void Dispose()
    {
        var root = Path.GetDirectoryName(_library)!;
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private FolderLibraryStore Store() => new(_library, RunFileCodec.Current, new FakeLogger<FolderLibraryStore>());

    private static async Task<RunRecord> RecordedAsync(RunLibrary library)
    {
        var workflow = new AddRecordedRunWorkflow(new RunFactsReaderRegistry([new RecordedRunFactsReader()]), library, new FakeLogger<AddRecordedRunWorkflow>());
        var added = await workflow.AddAsync(
            new RecordedRun(FixtureRuns.MurderRow.Id, FixtureRuns.ReadSlice(FixtureRuns.MurderRow), FixtureRuns.MurderRow.FootageFile, new VideoState.Recorded()),
            TestContext.Current.CancellationToken);
        return added.ShouldBeOfType<AddRecordedRunOutcome.Created>().Run;
    }

    [Fact]
    public async Task A_recorded_Run_is_one_folder_with_its_run_file_and_the_gzipped_slice_under_log_local()
    {
        var run = await RecordedAsync(new RunLibrary(Store(), new FakeLogger<RunLibrary>()));

        var folder = Path.Combine(_library, run.Id.Value);
        Directory.GetFiles(folder).Select(Path.GetFileName).ShouldBe(["run.json"]);
        var slice = Path.Combine(folder, "log", "local", "slice.txt.gz");
        await using var gzip = new GZipStream(File.OpenRead(slice), CompressionMode.Decompress);
        using var text = new MemoryStream();
        await gzip.CopyToAsync(text, TestContext.Current.CancellationToken);
        text.ToArray().ShouldBe(FixtureRuns.ReadSlice(FixtureRuns.MurderRow));
    }

    [Fact]
    public async Task The_slice_reads_back_as_the_Runs_Log_and_the_Run_scans_back_as_it_was_kept()
    {
        var run = await RecordedAsync(new RunLibrary(Store(), new FakeLogger<RunLibrary>()));
        var store = Store();

        var files = await store.ReadLogAsync(run, TestContext.Current.CancellationToken);
        var scanned = (await store.ScanAsync(TestContext.Current.CancellationToken)).ShouldHaveSingleItem();

        files.ShouldHaveSingleItem().Name.ShouldBe("slice");
        files[0].Body.ShouldBe(FixtureRuns.ReadSlice(FixtureRuns.MurderRow));
        scanned.Origin.ShouldBe(run.Origin);
        scanned.Log.ShouldBe(new LogLocator.Local());
        scanned.Video.ShouldBe(new VideoState.Recorded());
        scanned.Summary.Timer.ShouldBeNull();
    }

    [Fact]
    public async Task Log_files_with_no_Log_named_are_refused_and_no_folder_is_left()
    {
        var run = await RecordedAsync(new RunLibrary(new InMemoryLibraryStore(), new FakeLogger<RunLibrary>()));

        await Should.ThrowAsync<ArgumentException>(() => Store().AddAsync(run with { Log = null }, [], [new LogFile("slice", [1])], TestContext.Current.CancellationToken));

        Directory.Exists(Path.Combine(_library, run.Id.Value)).ShouldBeFalse();
    }

    [Fact]
    public async Task The_local_resolver_handles_only_recordings_needs_no_tool_and_has_nothing_to_play_yet()
    {
        var resolver = new LocalFootageResolver();
        var local = new FootageLocator.Local("01J0KEYHHHHHHHHHHHHHHHHHHH.mp4");

        resolver.Handles(local).ShouldBeTrue();
        resolver.Handles(new FootageLocator.Twitch("1")).ShouldBeFalse();
        resolver.ToolsFor(local).ShouldBeEmpty();
        (await resolver.ResolveAsync(local, TestContext.Current.CancellationToken)).ShouldBeOfType<FootageResolution.Unavailable>();
        (await resolver.CheckAsync(local, TestContext.Current.CancellationToken)).ShouldBeOfType<FootageAvailability.Unknown>();
    }
}
