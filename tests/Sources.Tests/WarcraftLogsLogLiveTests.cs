using Microsoft.Extensions.Logging.Abstractions;
using Runwind.Core.Library;
using Runwind.Core.Logs;
using Runwind.Core.Runs;
using Runwind.Core.WarcraftLogs;
using Runwind.Sources.WarcraftLogs;
using Runwind.Testing;
using Shouldly;

namespace Runwind.Sources.Tests;

// The real Warcraft Logs, for the Log of sample Run A. Local only: `mise run test:live`. Needs
// WCL_CLIENT_ID and WCL_CLIENT_SECRET (your own client), and the fixture Logs to know the report.
[Live]
public class WarcraftLogsLogLiveTests
{
    [Fact]
    public async Task The_Log_of_a_sample_Run_downloads_and_matches_its_Raider_IO_run()
    {
        var id = Environment.GetEnvironmentVariable("WCL_CLIENT_ID");
        var secret = Environment.GetEnvironmentVariable("WCL_CLIENT_SECRET");
        Assert.SkipWhen(string.IsNullOrEmpty(id) || string.IsNullOrEmpty(secret), "Set WCL_CLIENT_ID and WCL_CLIENT_SECRET.");
        Assert.SkipUnless(FixtureRuns.HasLogs, "The fixtures hold no Logs yet: run `mise run fixtures` first.");

        var run = FixtureRuns.A;
        var facts = RaiderIoRunParser.Parse(run.Origin, FixtureRuns.ReadSnapshot(run)).ShouldBeOfType<RunFactsResult.Parsed>().Facts;
        var kept = RunFileCodec.Current.Decode(await File.ReadAllBytesAsync(Path.Combine(FixtureRuns.RunsFolder, run.Id.Value, "run.json"), TestContext.Current.CancellationToken))
            .ShouldBeOfType<RunFileRead.Read>().Run;
        var locator = kept.Log.ShouldBeOfType<LogLocator.WarcraftLogs>();

        var http = new HttpClient();
        var session = new WarcraftLogsSession(
            new HttpWarcraftLogsAuthSource(http, TimeProvider.System, NullLogger<HttpWarcraftLogsAuthSource>.Instance),
            new InMemoryCredentialsStore { Saved = new WarcraftLogsCredentials(id!, secret!) },
            TimeProvider.System,
            NullLogger<WarcraftLogsSession>.Instance);
        await session.LoadSavedAsync(TestContext.Current.CancellationToken);
        var source = new HttpWarcraftLogsLogSource(http, session, TimeProvider.System, "Runwind-tests/0", NullLogger<HttpWarcraftLogsLogSource>.Instance);
        var logs = new LogRegistry([], [source], new WarcraftLogsBudget(TimeProvider.System, NullLogger<WarcraftLogsBudget>.Instance), TimeProvider.System, NullLoggerFactory.Instance);

        // The link names no fight: the report is searched, as for a pasted report link.
        var result = await logs.DownloadAsync(
            locator with { Fight = null },
            new LogRunKey(facts.Dungeon, facts.Level, facts.ClearTime),
            progress: null,
            TestContext.Current.CancellationToken);

        var downloaded = result.ShouldBeOfType<LogDownloadResult.Downloaded>();
        downloaded.Resolved.ShouldBe(locator);
        downloaded.Files.Select(file => file.Name).Take(3).ShouldBe(["report", "fight", "abilities"]);
    }
}
