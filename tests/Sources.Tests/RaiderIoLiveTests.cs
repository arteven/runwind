using Microsoft.Extensions.Logging.Abstractions;
using Runwind.Core.Runs;
using Runwind.Sources.RaiderIo;
using Runwind.Testing;
using Shouldly;

namespace Runwind.Sources.Tests;

// Real Raider.IO. Local only: `mise run test:live`.
[Live]
public class RaiderIoLiveTests
{
    private static HttpRaiderIoRunOriginSource Source() =>
        new(new HttpClient(), TimeProvider.System, "Runwind-tests/0", NullLogger<HttpRaiderIoRunOriginSource>.Instance);

    [Fact]
    public async Task A_real_Run_is_fetched_and_Core_reads_it()
    {
        var response = await Source().FetchAsync(FixtureRuns.A.Origin, TestContext.Current.CancellationToken);

        var body = response.ShouldBeOfType<RunOriginResponse.Fetched>().Body;
        var facts = RaiderIoRunParser.Parse(FixtureRuns.A.Origin, body).ShouldBeOfType<RunFactsResult.Parsed>().Facts;
        facts.Dungeon.ShouldBe("Maisara Caverns");
        facts.Level.ShouldBe(25);
    }

    [Fact]
    public async Task A_Run_that_does_not_exist_is_not_found()
    {
        var response = await Source().FetchAsync(new RunOrigin.RaiderIo("season-mn-1", 999_999_999_999), TestContext.Current.CancellationToken);

        response.ShouldBeOfType<RunOriginResponse.NotFound>();
    }
}
