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
