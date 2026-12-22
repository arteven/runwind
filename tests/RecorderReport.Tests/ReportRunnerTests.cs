using Runwind.RecorderReport;
using Shouldly;

namespace Runwind.RecorderReport.Tests;

public sealed class ReportRunnerTests : IDisposable
{
    private readonly string _folder = SampleSession.TempFolder();

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private ReportOptions Options(string? log = null, TimeSpan? countdownZero = null, string? output = null, string ffmpeg = "ffmpeg", string? library = null) => new(
        log ?? SampleSession.Log,
        library ?? SampleSession.Library,
        SampleSession.Recordings,
        output ?? Path.Combine(_folder, "frames"),
        Since: null,
        countdownZero,
        Hidden: [],
        ReportOptions.DefaultExpected,
        ffmpeg);

    private static async Task<(int Exit, string Text)> RunAsync(ReportOptions options)
    {
        var writer = new StringWriter();
        var exit = await new ReportRunner(options, writer).RunAsync(CancellationToken.None);
        return (exit, writer.ToString());
    }

    [Fact]
    [Native]
    public async Task The_sample_session_passes_every_check_and_saves_the_frames_around_Key_start()
    {
        // The first Run's Sync puts Key start 1.5 s into the clip: the owner reads the countdown reach zero at 1.4 s.
        var (exit, text) = await RunAsync(Options(countdownZero: TimeSpan.FromSeconds(1.4)));

        exit.ShouldBe(0, text);
        text.ShouldContain("PASS  Countdown against Key start");
        text.ShouldContain("PASS  Frame-rate lines while WoW is hidden");
        text.ShouldContain("PASS  10 s start limit");
        text.ShouldContain("PASS  Start/stop Outcomes");
        text.ShouldContain("PASS  Re-entry");
        text.ShouldNotContain("FAIL  ");

        var frames = Directory.EnumerateFiles(Path.Combine(_folder, "frames"), "*.png", SearchOption.AllDirectories).Select(Path.GetFileName).ToList();
        frames.ShouldContain("01J0KEYRRRRRRRRRRRRRRRRRRR-keystart+0.00s.png");
        frames.ShouldContain("01J0KEYRRRRRRRRRRRRRRRRRRR-keystart-1.00s.png");
        frames.ShouldNotContain("01J0KEYRRRRRRRRRRRRRRRRRRR-keystart+1.00s.png", "that frame is past the end of the 2 s clip");
    }

    [Fact]
    [Native]
    public async Task A_countdown_far_from_the_Sync_fails_the_report()
    {
        var (exit, text) = await RunAsync(Options(countdownZero: TimeSpan.FromSeconds(2.5)));

        exit.ShouldBe(1);
        text.ShouldContain("FAIL  Countdown against Key start");
    }

    [Fact]
    public async Task Without_a_countdown_reading_that_check_is_skipped_and_the_rest_still_pass()
    {
        var (exit, text) = await RunAsync(Options(ffmpeg: Path.Combine(_folder, "no-such-ffmpeg")));

        exit.ShouldBe(0, text);
        text.ShouldContain("SKIP  Countdown against Key start");
        text.ShouldContain("none saved");
    }

    [Fact]
    public async Task A_stall_in_the_frame_rate_lines_fails_the_report()
    {
        var log = Path.Combine(_folder, "recorder-20261220.log");
        var kept = File.ReadAllLines(SampleSession.Log).Where(line => !line.Contains("20:05:2") && !line.Contains("20:05:1")).ToList();
        File.WriteAllLines(log, kept);

        var (exit, text) = await RunAsync(Options(log, ffmpeg: "no-such-ffmpeg"));

        exit.ShouldBe(1, text);
        text.ShouldContain("FAIL  Frame-rate lines while WoW is hidden");
    }

    [Fact]
    public async Task The_report_writes_nothing_into_the_log_or_the_Library()
    {
        var before = Snapshot(SampleSession.Root);

        await RunAsync(Options(ffmpeg: "no-such-ffmpeg"));

        Snapshot(SampleSession.Root).ShouldBe(before);
        Directory.Exists(Path.Combine(_folder, "frames")).ShouldBeFalse("with no frames to save it makes no folder");
    }

    [Fact]
    public async Task A_folder_for_the_frames_inside_a_git_repository_is_refused_and_nothing_is_written()
    {
        var repository = Path.Combine(_folder, "repo");
        Directory.CreateDirectory(Path.Combine(repository, ".git"));
        var output = Path.Combine(repository, "artifacts", "frames");

        var (exit, text) = await RunAsync(Options(output: output));

        exit.ShouldBe(2);
        text.ShouldContain("inside a git repository");
        Directory.Exists(output).ShouldBeFalse();
    }

    [Fact]
    public async Task A_missing_log_is_reported_and_is_not_a_failed_check()
    {
        var (exit, text) = await RunAsync(Options(log: Path.Combine(_folder, "nothing")));

        exit.ShouldBe(2);
        text.ShouldContain("No recorder-*.log found");
    }

    [Fact]
    public async Task A_folder_of_logs_is_read_in_name_order()
    {
        var logs = Path.Combine(_folder, "logs");
        Directory.CreateDirectory(logs);
        File.Copy(SampleSession.Log, Path.Combine(logs, "recorder-20261220.log"));
        File.WriteAllText(Path.Combine(logs, "recorder-20261219.log"), "2026-12-19 22:00:00.000 +01:00 [INF] The Recorder is starting\n");

        var (_, text) = await RunAsync(Options(log: logs, ffmpeg: "no-such-ffmpeg"));

        text.ShouldContain("2 Recording(s)");
    }

    [Fact]
    public void The_arguments_are_read_and_a_wrong_one_is_named()
    {
        var parsed = ReportOptions.Parse(["--countdown-zero", "9.4", "--hidden", "20:31:10-20:31:50", "--expect", "completed"], "l", "b", "r", "o", out var error);

        error.ShouldBeNull();
        parsed!.CountdownZero.ShouldBe(TimeSpan.FromSeconds(9.4));
        parsed.Hidden.ShouldBe([new HiddenWindow(new TimeSpan(20, 31, 10), new TimeSpan(20, 31, 50))]);
        parsed.Expected.ShouldBe([Checks.Expected.Completed]);

        ReportOptions.Parse(["--hidden", "soon"], "l", "b", "r", "o", out error).ShouldBeNull();
        error!.ShouldContain("--hidden");
        ReportOptions.Parse(["--nope", "1"], "l", "b", "r", "o", out error).ShouldBeNull();
        error!.ShouldContain("--nope");
    }

    private static List<string> Snapshot(string folder) =>
        [.. Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal).Select(file => $"{file} {new FileInfo(file).Length} {File.GetLastWriteTimeUtc(file):O}")];
}
