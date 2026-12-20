using Runwind.Core.Footage;
using Runwind.Core.Library;
using Runwind.Core.Runs;
using Runwind.Core.Time;
using Shouldly;

namespace Runwind.RecorderReport.Tests;

public sealed class ChecksTests
{
    private static readonly TimeSpan Offset = TimeSpan.FromHours(1);
    private static readonly DateTimeOffset Start = new(2026, 12, 20, 20, 0, 0, Offset);
    private const string IdA = "01J0KEYRRRRRRRRRRRRRRRRRRR";
    private const string IdB = "01J0KEYSSSSSSSSSSSSSSSSSSS";

    private static SessionRecording Recording(string id = IdA, double startS = 0, double? stopS = 60, params string[] errors) =>
        new(RunId.Parse(id), "Murder Row", 18, Start.AddSeconds(startS), stopS is { } stop ? Start.AddSeconds(stop) : null, errors);

    private static SessionFacts Facts(IReadOnlyList<SessionRecording>? recordings = null, IEnumerable<double>? frames = null, IEnumerable<double>? launches = null, IEnumerable<double>? pickers = null, IReadOnlyList<SeenKeyStart>? keyStarts = null) =>
        new(recordings ?? [Recording()], keyStarts ?? [], [.. (launches ?? []).Select(Start.AddSeconds)], [.. (frames ?? []).Select(Start.AddSeconds)], [.. (pickers ?? []).Select(Start.AddSeconds)]);

    private static IEnumerable<double> EverySecond(double from, double to) => Enumerable.Range((int)from, (int)(to - from) + 1).Select(second => (double)second);

    private static RunRecord RunWith(string id, Outcome outcome, long? syncFootageMs) => new(
        RunId.Parse(id),
        new RunOrigin.Recorded(RunId.Parse(id)),
        new RunSummary("Murder Row", 18, string.Empty, Start, TimeSpan.FromMinutes(25), null, outcome, [], HasLog: false),
        [new RunFootage(new FootageLocator.Local("a.mp4"), null, "Healer1", syncFootageMs is { } ms ? Sync.FromRecording(new FootageTime(ms)) : null)]);

    private static SessionRun Run(string id, Outcome? outcome, long? syncFootageMs = 1000, double startS = 0) =>
        new(Recording(id, startS), outcome is null ? null : RunWith(id, outcome, syncFootageMs));

    // --- Countdown against Key start

    [Theory]
    [InlineData(10.0, CheckStatus.Pass)]
    [InlineData(10.5, CheckStatus.Pass)]
    [InlineData(9.5, CheckStatus.Pass)]
    [InlineData(10.6, CheckStatus.Fail)]
    [InlineData(9.0, CheckStatus.Fail)]
    public void The_countdown_must_reach_zero_within_half_a_second_of_Key_start(double readSeconds, CheckStatus expected)
    {
        // The Sync puts the start stamp at 1 s in the video, so Key start (9 s after it) is at 10 s.
        var result = Checks.Countdown([Run(IdA, new Outcome.Timed())], TimeSpan.FromSeconds(readSeconds));

        result.Status.ShouldBe(expected);
    }

    [Fact]
    public void Without_a_countdown_reading_the_check_says_where_the_Sync_puts_Key_start_and_is_skipped()
    {
        var result = Checks.Countdown([Run(IdA, new Outcome.Timed())], null);

        result.Status.ShouldBe(CheckStatus.Skip);
        result.Detail.ShouldContain("10.0 s");
    }

    [Fact]
    public void A_Run_without_a_Sync_from_the_clocks_fails_the_countdown()
    {
        Checks.Countdown([Run(IdA, new Outcome.Timed(), syncFootageMs: null)], TimeSpan.FromSeconds(10)).Status.ShouldBe(CheckStatus.Fail);
        Checks.Countdown([Run(IdA, null)], TimeSpan.FromSeconds(10)).Status.ShouldBe(CheckStatus.Fail);
    }

    // --- Frame-rate lines while WoW is hidden

    [Fact]
    public void Frame_rate_lines_every_second_pass()
    {
        var result = Checks.FrameRatesWhileHidden(Facts(frames: EverySecond(1, 59)), Start.AddSeconds(60), []);

        result.Status.ShouldBe(CheckStatus.Pass);
    }

    [Fact]
    public void Ten_seconds_without_a_frame_rate_line_while_recording_fails()
    {
        var frames = EverySecond(1, 20).Concat(EverySecond(31, 59));

        var result = Checks.FrameRatesWhileHidden(Facts(frames: frames), Start.AddSeconds(60), []);

        result.Status.ShouldBe(CheckStatus.Fail);
        result.Detail.ShouldContain("11.0 s");
    }

    [Fact]
    public void A_noted_hidden_window_is_looked_at_on_its_own()
    {
        // The Recording is two minutes with a gap in the middle, but the window noted lies where lines kept coming.
        var recording = Recording(stopS: 120);
        var frames = EverySecond(1, 30).Concat(EverySecond(70, 119));
        var facts = Facts([recording], frames);

        Checks.FrameRatesWhileHidden(facts, Start.AddSeconds(120), [new HiddenWindow(TimeSpan.FromHours(20) + TimeSpan.FromSeconds(75), TimeSpan.FromHours(20) + TimeSpan.FromSeconds(100))])
            .Status.ShouldBe(CheckStatus.Fail, "the Recording as a whole has the gap");
        Checks.FrameRatesWhileHidden(Facts([Recording(stopS: 120)], EverySecond(1, 119)), Start.AddSeconds(120), [new HiddenWindow(TimeSpan.FromHours(20) + TimeSpan.FromSeconds(75), TimeSpan.FromHours(20) + TimeSpan.FromSeconds(100))])
            .Status.ShouldBe(CheckStatus.Pass);
    }

    [Fact]
    public void A_hidden_window_with_no_lines_fails_even_when_the_Recording_around_it_is_fine()
    {
        var recording = Recording(stopS: 100);
        var frames = EverySecond(1, 40).Concat(EverySecond(55, 99));

        var result = Checks.FrameRatesWhileHidden(Facts([recording], frames), Start.AddSeconds(100), [new HiddenWindow(TimeSpan.FromHours(20) + TimeSpan.FromSeconds(41), TimeSpan.FromHours(20) + TimeSpan.FromSeconds(54))]);

        result.Status.ShouldBe(CheckStatus.Fail);
        result.Detail.ShouldContain("hidden 20:00:41-20:00:54");
    }

    [Fact]
    public void No_frame_rate_lines_at_all_fails_and_says_to_log_at_Debug()
    {
        var result = Checks.FrameRatesWhileHidden(Facts(frames: []), Start.AddSeconds(60), []);

        result.Status.ShouldBe(CheckStatus.Fail);
        result.Detail.ShouldContain("RUNWIND_LOG_LEVEL=Debug");
    }

    // --- The 10 s start limit

    [Theory]
    [InlineData(2.1, CheckStatus.Pass)]
    [InlineData(10.0, CheckStatus.Pass)]
    [InlineData(10.5, CheckStatus.Fail)]
    public void The_first_frame_rate_line_has_to_come_within_ten_seconds_of_the_launch(double firstAfterS, CheckStatus expected)
    {
        var result = Checks.StartLimitOfCapture(Facts(frames: [60 + firstAfterS, 61 + firstAfterS], launches: [60]));

        result.Status.ShouldBe(expected);
    }

    [Fact]
    public void A_launch_with_no_frame_rate_line_after_it_fails()
    {
        Checks.StartLimitOfCapture(Facts(frames: [10], launches: [60])).Status.ShouldBe(CheckStatus.Fail);
    }

    [Fact]
    public void The_limit_is_lifted_while_the_KDE_picker_is_expected()
    {
        var result = Checks.StartLimitOfCapture(Facts(frames: [95], launches: [60], pickers: [62]));

        result.Status.ShouldBe(CheckStatus.Pass);
        result.Detail.ShouldContain("picker");
    }

    [Fact]
    public void No_launch_in_the_session_is_skipped()
    {
        Checks.StartLimitOfCapture(Facts(frames: [1])).Status.ShouldBe(CheckStatus.Skip);
    }

    // --- Start/stop Outcomes

    [Fact]
    public void A_completed_key_then_an_abandoned_one_pass_as_expected()
    {
        var runs = new[] { Run(IdA, new Outcome.OverTime()), Run(IdB, new Outcome.Abandoned(), startS: 100) };

        Checks.Outcomes(runs, [Checks.Expected.Completed, Checks.Expected.Abandoned]).Status.ShouldBe(CheckStatus.Pass);
    }

    [Fact]
    public void An_Outcome_other_than_expected_fails_and_names_both()
    {
        var runs = new[] { Run(IdA, new Outcome.Unknown(UnknownReason.LogWentSilent)) };

        var result = Checks.Outcomes(runs, [Checks.Expected.Completed]);

        result.Status.ShouldBe(CheckStatus.Fail);
        result.Detail.ShouldContain("Unknown");
        result.Detail.ShouldContain("Completed");
    }

    [Fact]
    public void A_Recording_with_no_Run_in_the_Library_fails()
    {
        Checks.Outcomes([Run(IdA, null)], [Checks.Expected.Completed]).Detail.ShouldContain("no Run in the Library");
    }

    [Fact]
    public void A_different_number_of_Recordings_than_expected_fails()
    {
        Checks.Outcomes([Run(IdA, new Outcome.Timed())], [Checks.Expected.Completed, Checks.Expected.Abandoned]).Status.ShouldBe(CheckStatus.Fail);
    }

    [Fact]
    public void An_error_line_naming_a_Recording_fails_even_when_its_Outcome_is_right()
    {
        var recording = Recording(errors: "Recording X could not be kept as a Run");

        var result = Checks.Outcomes([new SessionRun(recording, RunWith(IdA, new Outcome.Timed(), 1000))], [Checks.Expected.Completed]);

        result.Status.ShouldBe(CheckStatus.Fail);
    }

    // --- Re-entry

    [Fact]
    public void A_start_line_seen_twice_that_opened_one_Recording_passes()
    {
        var starts = new[] { new SeenKeyStart(Start, "Murder Row", 18, "2001"), new SeenKeyStart(Start.AddSeconds(25), "Murder Row", 18, "2001") };

        Checks.ReEntry(Facts(keyStarts: starts)).Status.ShouldBe(CheckStatus.Pass);
    }

    [Fact]
    public void A_start_line_seen_twice_that_opened_two_Recordings_fails()
    {
        var starts = new[] { new SeenKeyStart(Start, "Murder Row", 18, "2001"), new SeenKeyStart(Start.AddSeconds(25), "Murder Row", 18, "2001") };

        Checks.ReEntry(Facts([Recording(), Recording(IdB, 25)], keyStarts: starts)).Status.ShouldBe(CheckStatus.Fail);
    }

    [Fact]
    public void No_repeated_start_line_is_skipped()
    {
        Checks.ReEntry(Facts(keyStarts: [new SeenKeyStart(Start, "Murder Row", 18, "2001")])).Status.ShouldBe(CheckStatus.Skip);
    }
}
