using Runwind.Core.Library;
using Runwind.Core.Runs;
using Runwind.Testing;
using Shouldly;

namespace Runwind.Core.Tests;

public class RunFactsReaderRegistryTests
{
    private static readonly RunOrigin Origin = new RunOrigin.RaiderIo("season-x", 1);

    [Fact]
    public void The_registry_picks_the_reader_that_handles_the_origin()
    {
        var reader = new RaiderIoRunFactsReader();
        var registry = new RunFactsReaderRegistry([reader]);

        registry.ReaderFor(Origin).ShouldBeSameAs(reader);
    }

    [Fact]
    public void With_no_reader_for_the_origin_it_fails_saying_so()
    {
        var registry = new RunFactsReaderRegistry([]);

        var failure = Should.Throw<InvalidOperationException>(() => registry.Read(Origin, []));

        failure.Message.ShouldContain("No Run facts reader for RaiderIo");
        failure.Message.ShouldContain("raiderio:season-x/1");
    }

    [Fact]
    public void A_Raider_IO_Run_keeps_what_the_origin_answered_as_its_snapshot_and_reads_its_facts_from_it()
    {
        var registry = new RunFactsReaderRegistry([new RaiderIoRunFactsReader()]);
        var json = new RaiderIoRunJson { Id = 5 };

        var files = registry.RawFilesFrom(json.Origin, json.ToBytes());

        files.ShouldHaveSingleItem().Name.ShouldBe("rio.json");
        registry.RawFileNames(json.Origin).ShouldBe(["rio.json"]);
        registry.Read(json.Origin, files).ShouldBeOfType<RunFactsResult.Parsed>().Facts.Origin.ShouldBe(json.Origin);
    }

    [Fact]
    public void With_two_readers_each_origin_is_read_by_the_one_that_handles_it()
    {
        var other = new InMemoryRunFactsReader();
        var registry = new RunFactsReaderRegistry([other, new RaiderIoRunFactsReader()]);
        var raiderIo = new RaiderIoRunJson { Id = 5 };
        var inMemory = new RaiderIoRunJson { Id = 6, Season = other.Season };

        registry.ReaderFor(raiderIo.Origin).ShouldBeOfType<RaiderIoRunFactsReader>();
        registry.ReaderFor(inMemory.Origin).ShouldBeSameAs(other);
        registry.RawFileNames(raiderIo.Origin).ShouldBe(["rio.json"]);
        registry.RawFileNames(inMemory.Origin).ShouldBe([InMemoryRunFactsReader.ResponseFileName, InMemoryRunFactsReader.NoteFileName]);
    }

    [Fact]
    public async Task A_Run_of_another_reader_is_kept_and_read_back_by_the_raw_files_that_reader_names()
    {
        var registry = new RunFactsReaderRegistry([new InMemoryRunFactsReader(), new RaiderIoRunFactsReader()]);
        var store = new InMemoryLibraryStore();
        var json = new RaiderIoRunJson { Id = 6, Season = InMemoryRunFactsReader.DefaultSeason };
        var files = registry.RawFilesFrom(json.Origin, json.ToBytes());
        var facts = registry.Read(json.Origin, files).ShouldBeOfType<RunFactsResult.Parsed>().Facts;
        var run = RunRecord.From(RunId.Parse("01J0KEYAAAAAAAAAAAAAAAAAAA"), facts);
        await store.AddAsync(run, files, TestContext.Current.CancellationToken);

        var kept = new List<RawFile>();
        foreach (var name in registry.RawFileNames(run.Origin))
        {
            kept.Add(new RawFile(name, await store.ReadFileAsync(run.Id, name, TestContext.Current.CancellationToken)));
        }

        registry.Read(run.Origin, kept).ShouldBeOfType<RunFactsResult.Parsed>().Facts.Origin.ShouldBe(json.Origin);
        registry.Read(run.Origin, [kept[0]]).ShouldBeOfType<RunFactsResult.Unreadable>();
    }

    [Fact]
    public void A_Raider_IO_Run_without_its_snapshot_is_unreadable()
    {
        var registry = new RunFactsReaderRegistry([new RaiderIoRunFactsReader()]);

        registry.Read(Origin, [new RawFile("other.json", [1])]).ShouldBeOfType<RunFactsResult.Unreadable>();
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData("a/b")]
    [InlineData("a\\b")]
    public void A_raw_file_is_named_by_a_plain_file_name(string name)
    {
        Should.Throw<ArgumentException>(() => new RawFile(name, []));
    }
}
