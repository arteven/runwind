using Runwind.Core.Footage;
using Runwind.Core.Library;
using Runwind.Core.Logs;
using Runwind.Core.Runs;
using Runwind.Core.Time;
using Runwind.Testing;
using Shouldly;

namespace Runwind.Sources.Tests;

/// <summary>What every <see cref="ILibraryStore"/> must do. A subclass makes the store under test.</summary>
public abstract class LibraryStoreContract
{
    protected abstract ILibraryStore CreateStore();

    protected static RunRecord NewRun(RaiderIoRunJson json, RunId id)
    {
        var facts = RaiderIoRunParser.Parse(json.Origin, json.ToBytes()).ShouldBeOfType<RunFactsResult.Parsed>().Facts;
        return RunRecord.From(id, facts);
    }

    [Fact]
    public async Task An_empty_store_scans_to_no_Runs()
    {
        (await CreateStore().ScanAsync(TestContext.Current.CancellationToken)).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_Run_that_was_added_is_scanned_back_with_its_snapshot()
    {
        var store = CreateStore();
        var json = new RaiderIoRunJson { Id = 5, Videos = [new("youtube", "abcDEF12345", "Healer1")], Loggers = ["Tank1"] };
        var run = NewRun(json, RunId.Parse("01J0KEYAAAAAAAAAAAAAAAAAAA"));

        await store.AddAsync(run, json.ToFiles(), TestContext.Current.CancellationToken);

        var scanned = (await store.ScanAsync(TestContext.Current.CancellationToken)).ShouldHaveSingleItem();
        scanned.Id.ShouldBe(run.Id);
        scanned.Origin.ShouldBe(run.Origin);
        scanned.Summary.Dungeon.ShouldBe(run.Summary.Dungeon);
        scanned.Summary.Roster.ShouldBe(run.Summary.Roster);
        scanned.Footage.ShouldBe(run.Footage);
        (await store.ReadFileAsync(run.Id, RaiderIoRunFactsReader.SnapshotFileName, TestContext.Current.CancellationToken)).ShouldBe(json.ToBytes());
    }

    [Fact]
    public async Task A_recorded_Run_is_Temporary_until_it_is_Saved_and_Temporary_again_when_made_so()
    {
        var store = CreateStore();
        var json = new RaiderIoRunJson { Id = 5 };
        var run = NewRun(json, RunId.Parse("01J0KEYAAAAAAAAAAAAAAAAAAA")) with
        {
            Footage = [new RunFootage(new FootageLocator.Local("01J0KEYAAAAAAAAAAAAAAAAAAA.mp4"), null, "Healer1", null)],
            Video = new VideoState.Recorded(),
        };
        await store.AddAsync(run, json.ToFiles(), TestContext.Current.CancellationToken);
        (await store.ScanAsync(TestContext.Current.CancellationToken)).ShouldHaveSingleItem().Saved.ShouldBeFalse();

        await store.SaveAsync(run with { Saved = true }, TestContext.Current.CancellationToken);
        (await store.ScanAsync(TestContext.Current.CancellationToken)).ShouldHaveSingleItem().Saved.ShouldBeTrue();

        await store.SaveAsync(run with { Saved = false }, TestContext.Current.CancellationToken);
        (await store.ScanAsync(TestContext.Current.CancellationToken)).ShouldHaveSingleItem().Saved.ShouldBeFalse();
    }

    [Fact]
    public async Task Several_Runs_are_all_scanned_back()
    {
        var store = CreateStore();
        var first = new RaiderIoRunJson { Id = 1 };
        var second = new RaiderIoRunJson { Id = 2 };
        await store.AddAsync(NewRun(first, RunId.Parse("01J0KEYAAAAAAAAAAAAAAAAAAA")), first.ToFiles(), TestContext.Current.CancellationToken);
        await store.AddAsync(NewRun(second, RunId.Parse("01J0KEYBBBBBBBBBBBBBBBBBBB")), second.ToFiles(), TestContext.Current.CancellationToken);

        (await store.ScanAsync(TestContext.Current.CancellationToken)).Select(run => run.Origin).ShouldBe(
            [first.Origin, second.Origin], ignoreOrder: true);
    }

    [Fact]
    public async Task The_snapshot_of_a_Run_that_was_never_added_is_an_error()
    {
        await Should.ThrowAsync<IOException>(() => CreateStore().ReadFileAsync(RunId.Parse("01J0KEYCCCCCCCCCCCCCCCCCCC"), RaiderIoRunFactsReader.SnapshotFileName, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_Log_that_was_attached_is_scanned_back_with_its_Run()
    {
        var store = CreateStore();
        var json = new RaiderIoRunJson { Id = 5 };
        var run = NewRun(json, RunId.Parse("01J0KEYAAAAAAAAAAAAAAAAAAA"));
        await store.AddAsync(run, json.ToFiles(), TestContext.Current.CancellationToken);
        var withLog = run with { Log = new LogLocator.WarcraftLogs("aBcDeFgH12345678", 3), Summary = run.Summary with { HasLog = true } };

        await store.AttachLogAsync(withLog, [new LogFile("report", "{}"u8.ToArray())], TestContext.Current.CancellationToken);

        var scanned = (await store.ScanAsync(TestContext.Current.CancellationToken)).ShouldHaveSingleItem();
        scanned.Log.ShouldBe(new LogLocator.WarcraftLogs("aBcDeFgH12345678", 3));
        scanned.Summary.HasLog.ShouldBeTrue();
    }

    [Fact]
    public async Task A_Run_added_with_its_Log_files_is_scanned_back_and_reads_back_its_Log()
    {
        var store = CreateStore();
        var json = new RaiderIoRunJson { Id = 5 };
        var run = NewRun(json, RunId.Parse("01J0KEYAAAAAAAAAAAAAAAAAAA"))
            with
        { Log = new LogLocator.WarcraftLogs("aBcDeFgH12345678", 3) };

        await store.AddAsync(run, json.ToFiles(), [new LogFile("fight", "{\"a\":1}"u8.ToArray())], TestContext.Current.CancellationToken);

        (await store.ScanAsync(TestContext.Current.CancellationToken)).ShouldHaveSingleItem().Log.ShouldBe(run.Log);
        var files = await store.ReadLogAsync(run, TestContext.Current.CancellationToken);
        files.ShouldHaveSingleItem().Name.ShouldBe("fight");
    }

    [Fact]
    public async Task Log_files_added_with_a_Run_that_names_no_Log_are_an_error_and_add_no_Run()
    {
        var store = CreateStore();
        var json = new RaiderIoRunJson { Id = 5 };
        var run = NewRun(json, RunId.Parse("01J0KEYAAAAAAAAAAAAAAAAAAA"));

        await Should.ThrowAsync<ArgumentException>(() => store.AddAsync(run, json.ToFiles(), [new LogFile("fight", "{}"u8.ToArray())], TestContext.Current.CancellationToken));

        (await store.ScanAsync(TestContext.Current.CancellationToken)).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_Log_for_a_Run_that_was_never_added_is_an_error_and_adds_no_Run()
    {
        var store = CreateStore();
        var run = NewRun(new RaiderIoRunJson { Id = 5 }, RunId.Parse("01J0KEYAAAAAAAAAAAAAAAAAAA"))
            with
        { Log = new LogLocator.WarcraftLogs("aBcDeFgH12345678", 3) };

        await Should.ThrowAsync<IOException>(() => store.AttachLogAsync(run, [new LogFile("report", "{}"u8.ToArray())], TestContext.Current.CancellationToken));

        (await store.ScanAsync(TestContext.Current.CancellationToken)).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_Log_that_was_attached_reads_back_byte_for_byte_by_name()
    {
        var store = CreateStore();
        var json = new RaiderIoRunJson { Id = 5 };
        var run = NewRun(json, RunId.Parse("01J0KEYAAAAAAAAAAAAAAAAAAA"));
        await store.AddAsync(run, json.ToFiles(), TestContext.Current.CancellationToken);
        var withLog = run with { Log = new LogLocator.WarcraftLogs("aBcDeFgH12345678", 3), Summary = run.Summary with { HasLog = true } };
        await store.AttachLogAsync(withLog, [new LogFile("fight", "{\"a\":1}"u8.ToArray()), new LogFile("events-deaths-1", "[]"u8.ToArray())], TestContext.Current.CancellationToken);

        var files = await store.ReadLogAsync(withLog, TestContext.Current.CancellationToken);

        files.OrderBy(file => file.Name, StringComparer.Ordinal).Select(file => (file.Name, System.Text.Encoding.UTF8.GetString(file.Body)))
            .ShouldBe([("events-deaths-1", "[]"), ("fight", "{\"a\":1}")]);
    }

    [Fact]
    public async Task Reading_a_Log_that_was_never_attached_is_an_error()
    {
        var store = CreateStore();
        var json = new RaiderIoRunJson { Id = 5 };
        var run = NewRun(json, RunId.Parse("01J0KEYAAAAAAAAAAAAAAAAAAA")) with { Log = new LogLocator.WarcraftLogs("aBcDeFgH12345678", 3) };
        await store.AddAsync(run, json.ToFiles(), TestContext.Current.CancellationToken);

        await Should.ThrowAsync<IOException>(() => store.ReadLogAsync(run, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_saved_change_to_a_Run_is_scanned_back_with_its_snapshot_as_it_was()
    {
        var store = CreateStore();
        var json = new RaiderIoRunJson { Id = 5, Videos = [new("twitch", "2100000001", "Healer1", 95)] };
        var run = NewRun(json, RunId.Parse("01J0KEYAAAAAAAAAAAAAAAAAAA"));
        await store.AddAsync(run, json.ToFiles(), TestContext.Current.CancellationToken);
        var sync = Sync.Here(new FootageTime(500_000), new LogTime(60_000), new DateTimeOffset(2026, 12, 9, 18, 30, 0, TimeSpan.Zero));

        await store.SaveAsync(run with { Footage = [run.Footage[0] with { Sync = sync }] }, TestContext.Current.CancellationToken);

        (await store.ScanAsync(TestContext.Current.CancellationToken)).ShouldHaveSingleItem().Footage[0].Sync.ShouldBe(sync);
        (await store.ReadFileAsync(run.Id, RaiderIoRunFactsReader.SnapshotFileName, TestContext.Current.CancellationToken)).ShouldBe(json.ToBytes());
    }

    [Fact]
    public async Task Saving_a_Run_that_was_never_added_is_an_error_and_adds_no_Run()
    {
        var store = CreateStore();

        await Should.ThrowAsync<IOException>(() => store.SaveAsync(NewRun(new RaiderIoRunJson { Id = 5 }, RunId.Parse("01J0KEYAAAAAAAAAAAAAAAAAAA")), TestContext.Current.CancellationToken));

        (await store.ScanAsync(TestContext.Current.CancellationToken)).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_removed_Run_is_gone_with_its_snapshot_and_its_Log_and_the_others_stay()
    {
        var store = CreateStore();
        var json = new RaiderIoRunJson { Id = 5 };
        var run = NewRun(json, RunId.Parse("01J0KEYAAAAAAAAAAAAAAAAAAA"));
        var other = new RaiderIoRunJson { Id = 6 };
        var kept = NewRun(other, RunId.Parse("01J0KEYBBBBBBBBBBBBBBBBBBB"));
        await store.AddAsync(run, json.ToFiles(), TestContext.Current.CancellationToken);
        await store.AddAsync(kept, other.ToFiles(), TestContext.Current.CancellationToken);
        var withLog = run with { Log = new LogLocator.WarcraftLogs("aBcDeFgH12345678", 3), Summary = run.Summary with { HasLog = true } };
        await store.AttachLogAsync(withLog, [new LogFile("report", "{}"u8.ToArray())], TestContext.Current.CancellationToken);

        await store.RemoveAsync(run.Id, TestContext.Current.CancellationToken);

        (await store.ScanAsync(TestContext.Current.CancellationToken)).ShouldHaveSingleItem().Id.ShouldBe(kept.Id);
        await Should.ThrowAsync<IOException>(() => store.ReadFileAsync(run.Id, RaiderIoRunFactsReader.SnapshotFileName, TestContext.Current.CancellationToken));
        await Should.ThrowAsync<IOException>(() => store.ReadLogAsync(withLog, TestContext.Current.CancellationToken));
        (await store.ReadFileAsync(kept.Id, RaiderIoRunFactsReader.SnapshotFileName, TestContext.Current.CancellationToken)).ShouldBe(other.ToBytes());
    }

    [Fact]
    public async Task Removing_a_Run_the_store_does_not_have_does_nothing()
    {
        var store = CreateStore();
        var json = new RaiderIoRunJson { Id = 5 };
        var run = NewRun(json, RunId.Parse("01J0KEYAAAAAAAAAAAAAAAAAAA"));
        await store.AddAsync(run, json.ToFiles(), TestContext.Current.CancellationToken);

        await store.RemoveAsync(RunId.Parse("01J0KEYCCCCCCCCCCCCCCCCCCC"), TestContext.Current.CancellationToken);

        (await store.ScanAsync(TestContext.Current.CancellationToken)).ShouldHaveSingleItem().Id.ShouldBe(run.Id);
    }

    [Fact]
    public async Task A_removed_Run_cannot_be_saved_back_or_given_a_Log()
    {
        var store = CreateStore();
        var json = new RaiderIoRunJson { Id = 5 };
        var run = NewRun(json, RunId.Parse("01J0KEYAAAAAAAAAAAAAAAAAAA"));
        await store.AddAsync(run, json.ToFiles(), TestContext.Current.CancellationToken);
        await store.RemoveAsync(run.Id, TestContext.Current.CancellationToken);
        var withLog = run with { Log = new LogLocator.WarcraftLogs("aBcDeFgH12345678", 3) };

        await Should.ThrowAsync<IOException>(() => store.SaveAsync(run, TestContext.Current.CancellationToken));
        await Should.ThrowAsync<IOException>(() => store.AttachLogAsync(withLog, [new LogFile("report", "{}"u8.ToArray())], TestContext.Current.CancellationToken));

        (await store.ScanAsync(TestContext.Current.CancellationToken)).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_replaced_snapshot_is_read_back_with_its_Run()
    {
        var store = CreateStore();
        var before = new RaiderIoRunJson { Id = 5 };
        var run = NewRun(before, RunId.Parse("01J0KEYAAAAAAAAAAAAAAAAAAA"));
        await store.AddAsync(run, before.ToFiles(), TestContext.Current.CancellationToken);
        var now = new RaiderIoRunJson { Id = 5, Videos = [new("twitch", "2100000001", "Healer1", 95)] };

        await store.ReplaceFilesAsync(NewRun(now, run.Id), now.ToFiles(), TestContext.Current.CancellationToken);

        (await store.ScanAsync(TestContext.Current.CancellationToken)).ShouldHaveSingleItem().Footage.ShouldBe(NewRun(now, run.Id).Footage);
        (await store.ReadFileAsync(run.Id, RaiderIoRunFactsReader.SnapshotFileName, TestContext.Current.CancellationToken)).ShouldBe(now.ToBytes());
    }

    [Fact]
    public async Task A_snapshot_for_a_Run_that_was_never_added_is_an_error_and_adds_no_Run()
    {
        var store = CreateStore();
        var json = new RaiderIoRunJson { Id = 5 };

        await Should.ThrowAsync<IOException>(() => store.ReplaceFilesAsync(NewRun(json, RunId.Parse("01J0KEYAAAAAAAAAAAAAAAAAAA")), json.ToFiles(), TestContext.Current.CancellationToken));

        (await store.ScanAsync(TestContext.Current.CancellationToken)).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_Run_is_added_with_several_raw_files_that_read_back_by_name()
    {
        var store = CreateStore();
        var json = new RaiderIoRunJson { Id = 5 };
        var run = NewRun(json, RunId.Parse("01J0KEYAAAAAAAAAAAAAAAAAAA"));
        var files = new[] { new RawFile("first.json", [1, 2, 3]), new RawFile("second.bin", [9]), new RawFile("empty", []) };

        await store.AddAsync(run, files, TestContext.Current.CancellationToken);

        (await store.ScanAsync(TestContext.Current.CancellationToken)).ShouldHaveSingleItem().Id.ShouldBe(run.Id);
        foreach (var file in files)
        {
            (await store.ReadFileAsync(run.Id, file.Name, TestContext.Current.CancellationToken)).ShouldBe(file.Body);
        }
    }

    [Fact]
    public async Task A_Run_can_be_added_with_no_raw_files()
    {
        var store = CreateStore();
        var run = NewRun(new RaiderIoRunJson { Id = 5 }, RunId.Parse("01J0KEYAAAAAAAAAAAAAAAAAAA"));

        await store.AddAsync(run, [], TestContext.Current.CancellationToken);

        (await store.ScanAsync(TestContext.Current.CancellationToken)).ShouldHaveSingleItem().Id.ShouldBe(run.Id);
    }

    [Fact]
    public async Task A_raw_file_the_Run_does_not_have_is_an_error()
    {
        var store = CreateStore();
        var json = new RaiderIoRunJson { Id = 5 };
        var run = NewRun(json, RunId.Parse("01J0KEYAAAAAAAAAAAAAAAAAAA"));
        await store.AddAsync(run, json.ToFiles(), TestContext.Current.CancellationToken);

        await Should.ThrowAsync<IOException>(() => store.ReadFileAsync(run.Id, "other.json", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Two_raw_files_of_one_name_are_refused_and_add_no_Run()
    {
        var store = CreateStore();
        var run = NewRun(new RaiderIoRunJson { Id = 5 }, RunId.Parse("01J0KEYAAAAAAAAAAAAAAAAAAA"));

        await Should.ThrowAsync<ArgumentException>(() => store.AddAsync(run, [new RawFile("a.json", [1]), new RawFile("a.json", [2])], TestContext.Current.CancellationToken));

        (await store.ScanAsync(TestContext.Current.CancellationToken)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Replaced_raw_files_read_back_new_and_the_others_stay()
    {
        var store = CreateStore();
        var run = NewRun(new RaiderIoRunJson { Id = 5 }, RunId.Parse("01J0KEYAAAAAAAAAAAAAAAAAAA"));
        await store.AddAsync(run, [new RawFile("a.json", [1]), new RawFile("b.json", [2])], TestContext.Current.CancellationToken);

        await store.ReplaceFilesAsync(run, [new RawFile("a.json", [7, 7]), new RawFile("c.json", [3])], TestContext.Current.CancellationToken);

        (await store.ReadFileAsync(run.Id, "a.json", TestContext.Current.CancellationToken)).ShouldBe([7, 7]);
        (await store.ReadFileAsync(run.Id, "b.json", TestContext.Current.CancellationToken)).ShouldBe([2]);
        (await store.ReadFileAsync(run.Id, "c.json", TestContext.Current.CancellationToken)).ShouldBe([3]);
    }

    [Theory]
    [InlineData("../x")]
    [InlineData("a/b")]
    [InlineData("..")]
    [InlineData("")]
    public async Task A_raw_file_that_is_not_a_plain_file_name_is_refused_when_read(string name)
    {
        var store = CreateStore();
        var run = NewRun(new RaiderIoRunJson { Id = 5 }, RunId.Parse("01J0KEYAAAAAAAAAAAAAAAAAAA"));
        await store.AddAsync(run, [new RawFile("a.json", [1])], TestContext.Current.CancellationToken);

        await Should.ThrowAsync<ArgumentException>(() => store.ReadFileAsync(run.Id, name, TestContext.Current.CancellationToken));
    }
}
