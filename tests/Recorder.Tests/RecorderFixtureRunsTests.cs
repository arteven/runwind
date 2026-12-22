using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Runwind.Core.CombatLog;
using Runwind.Core.Library;
using Runwind.Core.Logs;
using Runwind.Core.Replay;
using Runwind.Core.Runs;
using Runwind.Testing;
using Shouldly;

namespace Runwind.Recorder.Tests;

// The main seam: the real Recorder and Core over a scripted log tailer fed a fixture slice line by line, with the clock following each stamp.
public class RecorderFixtureRunsTests
{
    [Fact]
    public async Task Murder_Row_plus_18_ends_as_one_Abandoned_Run_with_no_video()
    {
        await using var harness = await RecorderHarness.StartedAsync();
        var lines = RecorderHarness.LinesOf(FixtureRuns.MurderRow);

        await harness.PlayAsync(lines);
        harness.Library.Runs.ShouldBeEmpty("the Run is made when the Recording stops, not before");
        harness.Recorder.Current.ShouldBeOfType<Core.Recording.RecorderStatus.Recording>().Key.Dungeon.ShouldBe("Murder Row");

        // The last line leaves the dungeon; the grace runs out.
        harness.Time.Advance(TimeSpan.FromMinutes(2) + TimeSpan.FromSeconds(2));
        await RecorderHarness.UntilAsync(() => harness.Library.Runs.Count == 1, "the Abandoned Run");

        var run = harness.Library.Runs.ShouldHaveSingleItem();
        run.Summary.Dungeon.ShouldBe("Murder Row");
        run.Summary.Level.ShouldBe(18);
        run.Summary.Outcome.ShouldBeOfType<Outcome.Abandoned>();
        run.Summary.Roster.Length.ShouldBe(5);
        run.Origin.ShouldBeOfType<RunOrigin.Recorded>();
        run.Footage.ShouldBeEmpty();
        run.Video.ShouldBeOfType<VideoState.NoVideo>();
        harness.Recorder.Current.ShouldBeOfType<Core.Recording.RecorderStatus.Following>();
    }

    [Fact]
    public async Task The_cut_Voidscar_Arena_plus_16_ends_as_one_Timed_Run_with_three_bosses_and_no_video()
    {
        await using var harness = await RecorderHarness.StartedAsync();
        var lines = RecorderHarness.LinesOf(FixtureRuns.Voidscar);

        await harness.PlayAsync(lines);
        harness.Time.Advance(TimeSpan.FromSeconds(8)); // the tail after the end line
        await RecorderHarness.UntilAsync(() => harness.Library.Runs.Count == 1, "the Timed Run");

        var run = harness.Library.Runs.ShouldHaveSingleItem();
        run.Summary.Dungeon.ShouldBe("Voidscar Arena");
        run.Summary.Level.ShouldBe(16);
        run.Summary.Outcome.ShouldBe(new Outcome.Timed());
        run.Footage.ShouldBeEmpty();
        run.Video.ShouldBeOfType<VideoState.NoVideo>();

        // The kept slice is what the fixture Run's Log is: the version header and the key's lines, nothing more.
        var kept = harness.Store.LogFiles[run.Id].ShouldHaveSingleItem();
        kept.Name.ShouldBe(LogRegistry.LocalSliceName);
        System.Text.Encoding.UTF8.GetString(kept.Body).Split('\n', StringSplitOptions.RemoveEmptyEntries).ShouldBe(lines);
        var parsed = new RecordedRunFactsReader().Read(run.Origin, [], [kept]).ShouldBeOfType<RunFactsResult.Parsed>();
        var model = RunModel.Build(parsed.Facts, parsed.Events.ShouldNotBeNull(), catalog: null);
        model.Pulls.Where(pull => pull.Kind == PullKind.Boss).Select(pull => pull.Name).Distinct().Order().ShouldBe(["Atroxus", "Charonus", "Taz'Rah"]);
    }

    [Fact]
    public async Task The_diagnostic_log_tells_what_the_Recorder_saw_and_did()
    {
        await using var harness = await RecorderHarness.StartedAsync();

        await harness.PlayAsync(RecorderHarness.LinesOf(FixtureRuns.Voidscar));
        harness.Time.Advance(TimeSpan.FromSeconds(8));
        await RecorderHarness.UntilAsync(() => harness.Library.Runs.Count == 1, "the Run");

        var messages = harness.Log.Collector.GetSnapshot().Select(record => record.Message).ToList();
        messages.ShouldContain(message => message.StartsWith("Following the combat log in " + RecorderHarness.LogsFolder, StringComparison.Ordinal));
        messages.ShouldContain(message => message.StartsWith("Saw a key start: Voidscar Arena +16", StringComparison.Ordinal));
        messages.ShouldContain(message => message.StartsWith("Recording Voidscar Arena +16 as Run ", StringComparison.Ordinal));
        messages.ShouldContain(message => message.StartsWith("Saw a key end: instance 2923 +16, success True", StringComparison.Ordinal));
        messages.ShouldContain(message => message.Contains("stopped as Timed", StringComparison.Ordinal));
        messages.ShouldContain(message => message.EndsWith("became Created", StringComparison.Ordinal));
        harness.Log.Collector.GetSnapshot().ShouldAllBe(record => record.Level < LogLevel.Error);
    }
}
