using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;
using Runwind.Core.Tools;
using Runwind.Sources.Processes;
using Runwind.Sources.Tests.Footage;
using Runwind.Sources.Tools;
using Shouldly;

namespace Runwind.Sources.Tests.Tools;

// Looking for yt-dlp and Deno: on PATH or at the user's path, over a scripted process and a made-up disk.
public class ProcessToolProbeTests
{
    // Rooted on either system, and listed and joined the way this one does it.
    private static readonly string Bin = Folder("usr", "local", "bin");

    private static readonly string UsrBin = Folder("usr", "bin");

    private readonly YtDlpTwitchResolverTests.FakeRunner _runner = new();
    private readonly FakeLogger<ProcessToolProbe> _logger = new();
    private readonly FakeTimeProvider _time = new();
    private readonly HashSet<string> _files = [];
    private string? _path = string.Join(Path.PathSeparator, Bin, UsrBin);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static string Folder(params string[] parts) => Path.Combine([Path.DirectorySeparatorChar.ToString(), .. parts]);

    // A program's file in a folder: Windows finds it only with an extension.
    private static string In(string folder, string program) => Path.Combine(folder, OperatingSystem.IsWindows() ? program + ".exe" : program);

    private ProcessToolProbe Probe(ProgramSpec spec) => new(spec, _runner, name => name == "PATH" ? _path : null, _files.Contains, _time, _logger);

    private ProcessToolProbe YtDlp => Probe(ProgramSpec.YtDlp);

    private ProcessToolProbe Deno => Probe(ProgramSpec.Deno);

    private void Says(string program, string output, int exitCode = 0) =>
        _runner.Versions[program] = new ProcessRun.Exited(exitCode, output, string.Empty);

    private IReadOnlyList<FakeLogRecord> Log => _logger.Collector.GetSnapshot();

    [Fact]
    public async Task A_tool_on_PATH_is_found_with_its_path_and_version()
    {
        _files.Add(In(Bin, "yt-dlp"));
        Says(In(Bin, "yt-dlp"), "2026.12.06\n");

        (await YtDlp.ProbeAsync(null, Cancel)).ShouldBe(new ToolState.Found(In(Bin, "yt-dlp"), "2026.12.06"));
    }

    [Fact]
    public async Task The_first_folder_of_PATH_that_has_it_wins()
    {
        _files.Add(In(UsrBin, "yt-dlp"));
        _files.Add(In(Bin, "yt-dlp"));
        Says(In(Bin, "yt-dlp"), "2026.12.06");
        Says(In(UsrBin, "yt-dlp"), "2025.12.01");

        (await YtDlp.ProbeAsync(null, Cancel)).ShouldBe(new ToolState.Found(In(Bin, "yt-dlp"), "2026.12.06"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("relative/bin")]
    public async Task A_tool_that_is_not_on_PATH_is_missing_and_says_where_it_looked(string? path)
    {
        _path = path;

        (await YtDlp.ProbeAsync(null, Cancel)).ShouldBe(new ToolState.Missing("yt-dlp is not on PATH."));

        Log.ShouldContain(record => record.Level == LogLevel.Warning && record.Message.Contains("yt-dlp is not on PATH"));
        _runner.Programs.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_path_the_user_set_is_the_only_place_looked()
    {
        _files.Add(In(Bin, "yt-dlp"));
        Says(In(Bin, "yt-dlp"), "2026.12.06");

        (await YtDlp.ProbeAsync("/opt/yt-dlp", Cancel)).ShouldBe(new ToolState.Missing("There is no file at /opt/yt-dlp."));

        _files.Add("/opt/yt-dlp");
        Says("/opt/yt-dlp", "2026.01.01");

        (await YtDlp.ProbeAsync("/opt/yt-dlp", Cancel)).ShouldBe(new ToolState.Found("/opt/yt-dlp", "2026.01.01"));
    }

    [Theory]
    [InlineData("2025.11.11", false)]
    [InlineData("2025.11.12", true)]
    [InlineData("2025.11.12.232540", true)]
    [InlineData("2024.08.06", false)]
    public async Task yt_dlp_older_than_the_first_release_with_JS_runtimes_is_too_old(string version, bool fine)
    {
        _files.Add(In(Bin, "yt-dlp"));
        Says(In(Bin, "yt-dlp"), version);

        var state = await YtDlp.ProbeAsync(null, Cancel);

        state.ShouldBe(fine ? new ToolState.Found(In(Bin, "yt-dlp"), version) : new ToolState.TooOld(In(Bin, "yt-dlp"), version, "2025.11.12"));
    }

    [Theory]
    [InlineData("deno 2.9.8 (stable, release, x86_64-unknown-linux-gnu)\nv8 15.0\ntypescript 6.0", "2.9.8", true)]
    [InlineData("deno 2.3.0 (stable, release)", "2.3.0", true)]
    [InlineData("deno 2.2.9 (stable, release)", "2.2.9", false)]
    [InlineData("deno 1.46.3 (stable, release)", "1.46.3", false)]
    public async Task Deno_older_than_yt_dlp_supports_is_too_old(string output, string version, bool fine)
    {
        _files.Add(In(Bin, "deno"));
        Says(In(Bin, "deno"), output);

        var state = await Deno.ProbeAsync(null, Cancel);

        state.ShouldBe(fine ? new ToolState.Found(In(Bin, "deno"), version) : new ToolState.TooOld(In(Bin, "deno"), version, "2.3.0"));
    }

    [Fact]
    public async Task A_file_that_is_not_the_tool_is_named_so()
    {
        _files.Add("/opt/other");
        Says("/opt/other", "hello world");

        (await Deno.ProbeAsync("/opt/other", Cancel)).ShouldBe(new ToolState.Missing("/opt/other is not Deno: it said no version."));
    }

    [Fact]
    public async Task A_tool_that_fails_when_asked_its_version_is_missing_with_the_exit_code()
    {
        _files.Add(In(Bin, "deno"));
        Says(In(Bin, "deno"), string.Empty, exitCode: 1);

        (await Deno.ProbeAsync(null, Cancel)).ShouldBe(new ToolState.Missing($"{In(Bin, "deno")} failed when asked its version (exit code 1)."));
    }

    [Fact]
    public async Task A_file_that_cannot_be_started_is_missing_and_not_a_crash()
    {
        _files.Add("/opt/deno");
        _runner.Unstartable.Add("/opt/deno");

        (await Deno.ProbeAsync("/opt/deno", Cancel)).ShouldBe(new ToolState.Missing("/opt/deno can't be run."));

        Log.ShouldContain(record => record.Level == LogLevel.Warning && record.Exception != null);
    }

    [Fact]
    public async Task A_tool_that_does_not_answer_is_stopped()
    {
        _files.Add(In(Bin, "deno"));
        _runner.Hang = true;
        _runner.Versions.Clear();
        var probing = Deno.ProbeAsync(null, Cancel);

        _time.Advance(ProcessToolProbe.Timeout);

        (await probing).ShouldBe(new ToolState.Missing($"{In(Bin, "deno")} did not answer."));
    }

    [Fact]
    public async Task Each_lookup_and_each_version_check_is_logged()
    {
        _files.Add(In(Bin, "yt-dlp"));
        Says(In(Bin, "yt-dlp"), "2026.12.06");

        await YtDlp.ProbeAsync(null, Cancel);

        Log.ShouldContain(record => record.Level == LogLevel.Debug && record.Message.Contains("Asking yt-dlp") && record.Message.Contains(In(Bin, "yt-dlp")));
        Log.ShouldContain(record => record.Level == LogLevel.Information && record.Message.Contains("exited with 0"));
    }
}
