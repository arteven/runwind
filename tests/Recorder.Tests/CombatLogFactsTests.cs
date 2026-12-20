using Runwind.Core.Recording;
using Runwind.Testing;
using Shouldly;

namespace Runwind.Recorder.Tests;

// What the Recorder reads from the newest combat log's header and lines, and the Combat logging row's warnings that follow from
// it, from the headers of the recorded sample Runs. A key records whatever these say.
public class CombatLogFactsTests
{
    // The addon as Runwind ships it for 12.1.7, and no other logging addon: only the log can make the row complain.
    private static readonly AddonToc Shipped = new(new Version(1, 0, 0), 120107);
    private static readonly AddonState Installed = new(AddonInstall.Current, []);

    private const string NoAdvancedDamage =
        "12/15/2026 22:01:00.0001  SPELL_DAMAGE,Creature-0-1-2-3-4-0000000001,\"Mob\",0xa48,0x0,Player-1-0000000A,\"Healer1\",0x512,0x0,12345,\"Smite\",0x2,1000,1000,-1,2,0,0,0,nil,nil,nil";

    private static string FixtureHeader() => RecorderHarness.LinesOf(FixtureRuns.Voidscar)[0];

    private static string[] WithBuild(string build) => [FixtureHeader().Replace("BUILD_VERSION,12.1.7", $"BUILD_VERSION,{build}", StringComparison.Ordinal)];

    private static string[] WithoutAdvancedFlag() => [FixtureHeader().Replace("ADVANCED_LOG_ENABLED,1", "ADVANCED_LOG_ENABLED,0", StringComparison.Ordinal)];

    [Fact]
    public async Task A_log_that_exists_gives_its_header_build_and_says_it_has_advanced_lines()
    {
        await using var harness = await RecorderHarness.StartedAsync();

        await harness.Tail.OpenAsync(RecorderHarness.LogFile, existing: true, FixtureHeader());
        await RecorderHarness.UntilAsync(() => harness.Recorder.Log is not null, "the header");

        harness.Recorder.Log.ShouldBe(new CombatLogFacts("12.1.7", true));
        CombatLoggingCheck.Evaluate(Installed, Shipped, harness.Recorder.Log, false, null).ShouldNotBeNull().Severity.ShouldBe(CheckSeverity.Ok);
    }

    [Fact]
    public async Task A_new_log_gives_its_facts_from_its_first_line()
    {
        await using var harness = await RecorderHarness.StartedAsync();

        await harness.Tail.OpenAsync(RecorderHarness.LogFile, existing: false, WithBuild("12.1.7"));

        harness.Recorder.Log.ShouldBe(new CombatLogFacts("12.1.7", true));
    }

    [Fact]
    public async Task A_log_from_a_newer_game_build_than_the_addons_interface_warns_that_the_addon_is_out_of_date()
    {
        await using var harness = await RecorderHarness.StartedAsync();

        await harness.Tail.OpenAsync(RecorderHarness.LogFile, existing: true, WithBuild("12.2.0"));
        await RecorderHarness.UntilAsync(() => harness.Recorder.Log is not null, "the header");

        var report = CombatLoggingCheck.Evaluate(Installed, Shipped, harness.Recorder.Log, false, null).ShouldNotBeNull();
        report.Severity.ShouldBe(CheckSeverity.Warning);
        report.Summary.ShouldBe("Runwind's addon is out of date for 12.2.0, update Runwind");
    }

    [Fact]
    public async Task A_log_of_the_same_build_as_the_addon_or_an_older_one_does_not_warn()
    {
        await using var harness = await RecorderHarness.StartedAsync();

        await harness.Tail.OpenAsync(RecorderHarness.LogFile, existing: true, WithBuild("12.1.5"));
        await RecorderHarness.UntilAsync(() => harness.Recorder.Log is not null, "the header");

        CombatLoggingCheck.Evaluate(Installed, Shipped, harness.Recorder.Log, false, null).ShouldNotBeNull().Severity.ShouldBe(CheckSeverity.Ok);
    }

    [Fact]
    public async Task A_header_that_says_no_advanced_logging_over_lines_without_the_advanced_block_warns_and_the_key_still_records()
    {
        await using var harness = await RecorderHarness.StartedAsync();
        var keyed = RecorderHarness.LinesOf(FixtureRuns.Voidscar).Where(line => !line.Contains("DAMAGE", StringComparison.Ordinal)).Take(3000);

        await harness.PlayAsync([.. WithoutAdvancedFlag(), .. keyed.Skip(1), NoAdvancedDamage]);

        harness.Recorder.Current.ShouldBeOfType<RecorderStatus.Recording>();
        harness.Recorder.Log.ShouldBe(new CombatLogFacts("12.1.7", false));
        var report = CombatLoggingCheck.Evaluate(Installed, Shipped, harness.Recorder.Log, false, null).ShouldNotBeNull();
        report.Severity.ShouldBe(CheckSeverity.Warning);
        report.Summary.ShouldBe("The combat log has no advanced lines");
        report.Detail.ShouldNotBeNull().ShouldContain("System → Network → Advanced Combat Logging");
    }

    [Fact]
    public async Task A_header_that_says_zero_over_advanced_lines_is_not_a_warning_once_such_a_line_is_read()
    {
        await using var harness = await RecorderHarness.StartedAsync();
        await harness.Tail.OpenAsync(RecorderHarness.LogFile, existing: true, WithoutAdvancedFlag());
        await RecorderHarness.UntilAsync(() => harness.Recorder.Log is not null, "the header");
        harness.Recorder.Log.ShouldBe(new CombatLogFacts("12.1.7", false));

        var advanced = RecorderHarness.LinesOf(FixtureRuns.Voidscar).First(line => line.Contains("SPELL_DAMAGE", StringComparison.Ordinal));
        await harness.FeedAsync(advanced);

        harness.Recorder.Log.ShouldBe(new CombatLogFacts("12.1.7", true));
    }

    [Fact]
    public async Task Facts_belong_to_the_newest_file_and_a_rotated_log_starts_afresh()
    {
        await using var harness = await RecorderHarness.StartedAsync();
        await harness.Tail.OpenAsync(RecorderHarness.LogFile, existing: true, WithoutAdvancedFlag());
        await RecorderHarness.UntilAsync(() => harness.Recorder.Log is { Advanced: false }, "the first header");

        await harness.Tail.OpenAsync("/wow/_retail_/Logs/WoWCombatLog-121526_230000.txt", existing: false, WithBuild("12.1.7"));

        harness.Recorder.Log.ShouldBe(new CombatLogFacts("12.1.7", true));
    }

    [Fact]
    public async Task With_the_Recorder_stopped_there_are_no_facts()
    {
        await using var harness = await RecorderHarness.StartedAsync();
        await harness.Tail.OpenAsync(RecorderHarness.LogFile, existing: true, FixtureHeader());
        await RecorderHarness.UntilAsync(() => harness.Recorder.Log is not null, "the header");

        await harness.Settings.SetAutoRecordAsync(false, TestContext.Current.CancellationToken);

        await RecorderHarness.UntilAsync(() => harness.Recorder.Log is null, "the facts to go");
    }
}
