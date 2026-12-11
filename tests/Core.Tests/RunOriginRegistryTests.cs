using Runwind.Core.Runs;
using Runwind.Testing;
using Shouldly;

namespace Runwind.Core.Tests;

public class RunOriginRegistryTests
{
    [Fact]
    public void The_registry_picks_the_adapter_that_handles_the_origin()
    {
        var source = new InMemoryRunOriginSource();
        var registry = new RunOriginRegistry([source]);

        registry.SourceFor(new RunOrigin.RaiderIo("season-x", 1)).ShouldBeSameAs(source);
    }

    [Fact]
    public void With_no_adapter_for_the_origin_it_fails_saying_so()
    {
        var registry = new RunOriginRegistry([]);

        var failure = Should.Throw<InvalidOperationException>(() => registry.SourceFor(new RunOrigin.RaiderIo("season-x", 1)));

        failure.Message.ShouldContain("No Run origin adapter for RaiderIo");
        failure.Message.ShouldContain("raiderio:season-x/1");
    }
}
