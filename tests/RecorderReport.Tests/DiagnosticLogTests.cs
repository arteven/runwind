using Runwind.RecorderReport;
using Shouldly;

namespace Runwind.RecorderReport.Tests;

public sealed class DiagnosticLogTests
{
    [Fact]
    public void A_line_is_read_with_its_time_level_and_message()
    {
        var log = DiagnosticLog.Parse(["2026-12-20 20:05:00.100 +01:00 [INF] Saw a key start: Murder Row +18 (instance 2001) at x"]);

        var line = log.Lines.ShouldHaveSingleItem();
        line.At.ShouldBe(new DateTimeOffset(2026, 12, 20, 20, 5, 0, 100, TimeSpan.FromHours(1)));
        line.Level.ShouldBe("INF");
        line.Message.ShouldBe("Saw a key start: Murder Row +18 (instance 2001) at x");
    }

    [Fact]
    public void An_exceptions_stack_and_blank_lines_belong_to_the_line_before_and_are_left_out()
    {
        var log = DiagnosticLog.Parse([
            "2026-12-20 20:05:00.100 +01:00 [ERR] Recording X could not be kept as a Run",
            "System.IO.IOException: disk full",
            "   at Runwind.Recorder.Something()",
            string.Empty,
            "2026-12-20 20:05:01.000 +01:00 [INF] Next",
        ]);

        log.Lines.Select(line => line.Message).ShouldBe(["Recording X could not be kept as a Run", "Next"]);
    }

    [Fact]
    public void A_session_starts_at_the_last_time_the_Recorder_started()
    {
        var log = DiagnosticLog.Parse([
            "2026-12-20 19:00:00.000 +01:00 [INF] The Recorder is starting",
            "2026-12-20 19:00:01.000 +01:00 [INF] old",
            "2026-12-20 20:00:00.000 +01:00 [INF] The Recorder is starting",
            "2026-12-20 20:00:01.000 +01:00 [INF] new",
        ]);

        log.Session(null).Lines.Select(line => line.Message).ShouldBe(["The Recorder is starting", "new"]);
    }

    [Fact]
    public void A_session_given_a_start_takes_the_lines_from_then()
    {
        var log = DiagnosticLog.Parse([
            "2026-12-20 19:00:00.000 +01:00 [INF] The Recorder is starting",
            "2026-12-20 19:30:00.000 +01:00 [INF] kept",
        ]);

        log.Session(new DateTimeOffset(2026, 12, 20, 19, 10, 0, TimeSpan.FromHours(1))).Lines.Select(line => line.Message).ShouldBe(["kept"]);
    }

    [Fact]
    public void The_sample_session_reads_into_its_Recordings_launch_and_frame_rate_lines()
    {
        var facts = SessionFacts.Read(DiagnosticLog.Parse(File.ReadAllLines(SampleSession.Log)).Session(null));

        facts.Recordings.Select(recording => (recording.Dungeon, recording.Level, Stopped: recording.StoppedAt is not null)).ShouldBe([("Murder Row", 18, true), ("Voidscar Arena", 16, true)]);
        facts.KeyStarts.Count.ShouldBe(3);
        facts.CaptureLaunches.Count.ShouldBe(1);
        facts.FrameRates.Count.ShouldBeGreaterThan(60);
    }
}
