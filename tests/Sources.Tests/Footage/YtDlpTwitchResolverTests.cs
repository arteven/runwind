using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;
using Runwind.Core.Footage;
using Runwind.Core.Tools;
using Runwind.Sources.Footage;
using Runwind.Sources.Processes;
using Runwind.Testing;
using Shouldly;

namespace Runwind.Sources.Tests.Footage;

// The yt-dlp adapter over a scripted process: what it asks for, what it makes of the answer, and
// what it lets into the log. The real program is covered by YtDlpLiveTests.
public class YtDlpTwitchResolverTests
{
    private const string Stream = "https://d1m7jfoe9zdc1j.cloudfront.net/abc123_secret_path/chunked/index-dvr.m3u8?sig=SECRET-SIG&token=SECRET-TOKEN";

    private readonly FakeRunner _runner = new();
    private readonly InMemoryToolPrograms _tools = new();
    private readonly FakeLogger<YtDlpTwitchResolver> _logger = new();
    private readonly FakeTimeProvider _time = new();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private YtDlpTwitchResolver Resolver => new(_tools, _runner, _time, _logger);

    private Task<FootageResolution> ResolveAsync(string id = "2100000001") => Resolver.ResolveAsync(new FootageLocator.Twitch(id), Cancel);

    private Task<FootageAvailability> CheckAsync(string id = "2100000001") => Resolver.CheckAsync(new FootageLocator.Twitch(id), Cancel);

    private IReadOnlyList<FakeLogRecord> Log => _logger.Collector.GetSnapshot();

    [Fact]
    public void It_resolves_Twitch_and_leaves_the_rest_to_other_adapters()
    {
        Resolver.Handles(new FootageLocator.Twitch("1")).ShouldBeTrue();
        Resolver.Handles(new FootageLocator.YouTube("abc")).ShouldBeFalse();
    }

    [Theory]
    [InlineData("2100000001")]
    [InlineData("v2100000001")]
    public async Task It_asks_yt_dlp_for_the_video_as_JSON_and_returns_the_stream(string id)
    {
        _runner.Answer = new ProcessRun.Exited(0, $$"""{"id":"v2100000001","url":"{{Stream}}"}""", string.Empty);

        var result = await ResolveAsync(id);

        result.ShouldBe(new FootageResolution.Resolved(new Uri(Stream)));
        _runner.Program.ShouldBe("yt-dlp");
        _runner.Arguments.ShouldContain("-J");
        _runner.Arguments.ShouldContain("--ignore-config");
        _runner.Arguments[^2..].ShouldBe(["--", "https://www.twitch.tv/videos/2100000001"]);
    }

    [Fact]
    public async Task Each_run_is_logged_with_its_exit_code_and_the_stream_only_as_host_and_Footage_id()
    {
        _runner.Answer = new ProcessRun.Exited(0, $$"""{"url":"{{Stream}}"}""", string.Empty);

        await ResolveAsync();

        Log.ShouldContain(record => record.Level == LogLevel.Information && record.Message.Contains("exited with 0"));
        Log.ShouldContain(record => record.Message.Contains("d1m7jfoe9zdc1j.cloudfront.net") && record.Message.Contains("2100000001"));
        Log.ShouldNotContain(record => record.Message.Contains("SECRET") || record.Message.Contains("index-dvr"));
    }

    [Theory]
    [InlineData("ERROR: [twitch:vod] 2100000001: Video 2100000001 does not exist", "the video was removed")]
    [InlineData("ERROR: [twitch:vod] 2100000001: You must be logged into an account that has access to this subscriber-only content. Use --cookies", "the video is for subscribers only")]
    [InlineData("ERROR: [youtube] abc: Private video. Sign in if you've been granted access", "the video is private")]
    [InlineData("ERROR: [twitch:vod] 2100000001: Unable to download webpage: HTTP Error 503", "yt-dlp failed: Unable to download webpage: HTTP Error 503")]
    [InlineData("Traceback (most recent call last):", "yt-dlp failed: no reason given")]
    public async Task A_failed_run_says_why(string error, string reason)
    {
        _runner.Answer = new ProcessRun.Exited(1, string.Empty, $"WARNING: something\n{error}\n");

        var result = await ResolveAsync();

        result.ShouldBe(new FootageResolution.Unavailable(reason));
        Log.ShouldContain(record => record.Message.Contains("exited with 1"));
    }

    [Fact]
    public async Task An_address_in_an_error_is_cut_to_its_host_in_the_log_and_on_screen()
    {
        _runner.Answer = new ProcessRun.Exited(1, string.Empty, $"ERROR: unable to open {Stream}: 403");

        var result = await ResolveAsync();

        result.ShouldBeOfType<FootageResolution.Unavailable>().Reason.ShouldNotContain("SECRET");
        Log.ShouldNotContain(record => record.Message.Contains("SECRET"));
    }

    [Theory]
    [InlineData("not JSON SECRET")]
    [InlineData("[]")]
    [InlineData("""{"title":"no url"}""")]
    [InlineData("""{"url":"/etc/passwd"}""")]
    [InlineData("""{"url":"file:///etc/passwd"}""")]
    public async Task An_answer_with_no_web_stream_is_unavailable(string output)
    {
        _runner.Answer = new ProcessRun.Exited(0, output, string.Empty);

        (await ResolveAsync()).ShouldBe(new FootageResolution.Unavailable("yt-dlp gave no stream to play"));

        Log.ShouldNotContain(record => record.Message.Contains("SECRET"));
    }

    [Fact]
    public async Task A_missing_yt_dlp_is_named()
    {
        _runner.Answer = new ProcessRun.NotFound();

        (await ResolveAsync()).ShouldBe(new FootageResolution.ToolMissing(new ToolProblem(Tool.YtDlp)));
    }

    [Fact]
    public async Task It_runs_the_yt_dlp_the_user_set_and_otherwise_the_one_found_and_otherwise_the_name()
    {
        _runner.Answer = new ProcessRun.Exited(0, $$"""{"url":"{{Stream}}"}""", string.Empty);

        await ResolveAsync();
        _runner.Program.ShouldBe("yt-dlp");

        _tools.Found[Tool.YtDlp] = "/usr/local/bin/yt-dlp";
        await ResolveAsync();
        _runner.Program.ShouldBe("/usr/local/bin/yt-dlp");

        _tools.User[Tool.YtDlp] = "/opt/yt-dlp/yt-dlp";
        await ResolveAsync();
        _runner.Program.ShouldBe("/opt/yt-dlp/yt-dlp");
    }

    [Fact]
    public void Twitch_needs_yt_dlp_and_not_Deno()
    {
        Resolver.ToolsFor(new FootageLocator.Twitch("1")).ShouldBe([Tool.YtDlp]);
    }

    [Fact]
    public async Task A_Deno_path_is_not_handed_to_yt_dlp_for_Twitch()
    {
        _tools.User[Tool.Deno] = "/opt/deno";
        _runner.Answer = new ProcessRun.Exited(0, $$"""{"url":"{{Stream}}"}""", string.Empty);

        await ResolveAsync();

        _runner.Arguments.ShouldNotContain("--js-runtimes");
    }

    [Fact]
    public async Task The_real_process_runner_finds_no_such_program_without_throwing()
    {
        _tools.User[Tool.YtDlp] = "runwind-no-such-yt-dlp";
        var resolver = new YtDlpTwitchResolver(_tools, new SystemProcessRunner(), TimeProvider.System, _logger);

        var result = await resolver.ResolveAsync(new FootageLocator.Twitch("2100000001"), Cancel);

        result.ShouldBe(new FootageResolution.ToolMissing(new ToolProblem(Tool.YtDlp)));
    }

    [Fact]
    public async Task A_run_that_takes_too_long_is_stopped()
    {
        _runner.Hang = true;
        var resolving = ResolveAsync();

        _time.Advance(YtDlpFootageResolver.Timeout);

        (await resolving).ShouldBe(new FootageResolution.Unavailable("yt-dlp took too long"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("12/../../x")]
    [InlineData("--exec")]
    public async Task Something_that_is_not_a_video_id_runs_nothing(string id)
    {
        (await ResolveAsync(id)).ShouldBeOfType<FootageResolution.Unavailable>();

        _runner.Program.ShouldBeNull();
    }

    // The availability check: the same run, read for whether the video can still be played.

    [Fact]
    public async Task A_video_that_resolves_checks_out_as_available()
    {
        _runner.Answer = new ProcessRun.Exited(0, $$"""{"url":"{{Stream}}"}""", string.Empty);

        (await CheckAsync()).ShouldBe(new FootageAvailability.Available());

        Log.ShouldContain(record => record.Message.Contains("exited with 0"));
        Log.ShouldNotContain(record => record.Message.Contains("SECRET") || record.Message.Contains("index-dvr"));
    }

    [Theory]
    [InlineData("ERROR: [twitch:vod] 2100000001: Video 2100000001 does not exist", "the video was removed")]
    [InlineData("ERROR: [twitch:vod] 2100000001: This video is only available for subscribers", "the video is for subscribers only")]
    [InlineData("ERROR: [youtube] abc: Private video. Sign in if you've been granted access", "the video is private")]
    public async Task A_check_says_the_video_is_gone_when_yt_dlp_says_so(string error, string reason)
    {
        _runner.Answer = new ProcessRun.Exited(1, string.Empty, error);

        (await CheckAsync()).ShouldBe(new FootageAvailability.Gone(reason));
    }

    // Nothing about the video was learnt: it must not be struck off for a network that was down.
    [Theory]
    [InlineData("ERROR: [twitch:vod] 2100000001: Unable to download webpage: HTTP Error 503", "yt-dlp failed: Unable to download webpage: HTTP Error 503")]
    [InlineData("Traceback (most recent call last):", "yt-dlp failed: no reason given")]
    public async Task A_check_that_fails_for_another_reason_does_not_know(string error, string reason)
    {
        _runner.Answer = new ProcessRun.Exited(1, string.Empty, error);

        (await CheckAsync()).ShouldBe(new FootageAvailability.Unknown(reason));
    }

    [Fact]
    public async Task A_check_that_takes_too_long_does_not_know()
    {
        _runner.Hang = true;
        var checking = CheckAsync();

        _time.Advance(YtDlpFootageResolver.Timeout);

        (await checking).ShouldBe(new FootageAvailability.Unknown("yt-dlp took too long"));
    }

    [Fact]
    public async Task A_check_names_a_missing_yt_dlp()
    {
        _runner.Answer = new ProcessRun.NotFound();

        (await CheckAsync()).ShouldBe(new FootageAvailability.ToolMissing(new ToolProblem(Tool.YtDlp)));
    }

    [Fact]
    public async Task Something_that_is_not_a_video_id_is_gone_for_good()
    {
        (await CheckAsync("--exec")).ShouldBe(new FootageAvailability.Gone("this is not a Twitch video id"));

        _runner.Program.ShouldBeNull();
    }

    internal sealed class FakeRunner : IProcessRunner
    {
        public ProcessRun Answer { get; set; } = new ProcessRun.NotFound();

        public bool Hang { get; set; }

        /// <summary>Programs that are not installed, whatever <see cref="Answer"/> says.</summary>
        public HashSet<string> Missing { get; } = [];

        /// <summary>Programs that are there and can't be started.</summary>
        public HashSet<string> Unstartable { get; } = [];

        /// <summary>What asking a program its version comes to, by program; one not here is a failure to answer.</summary>
        public Dictionary<string, ProcessRun> Versions { get; } = [];

        /// <summary>What asking a program for its <c>--info</c> comes to, by program; one not here is a failure to answer.</summary>
        public Dictionary<string, ProcessRun> Infos { get; } = [];

        public List<string> Programs { get; } = [];

        public string? Program { get; private set; }

        public string[] Arguments { get; private set; } = [];

        public async Task<ProcessRun> RunAsync(string program, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
        {
            Programs.Add(program);
            if (Missing.Contains(program))
            {
                return new ProcessRun.NotFound();
            }

            if (Unstartable.Contains(program))
            {
                throw new System.ComponentModel.Win32Exception("Permission denied");
            }

            if (Hang)
            {
                await Task.Delay(System.Threading.Timeout.Infinite, cancellationToken);
            }

            // A tool's version, as the tool probes ask it.
            if (arguments is ["--version"] or ["-version"])
            {
                return Versions.GetValueOrDefault(program) ?? new ProcessRun.NotFound();
            }

            if (arguments is ["--info"])
            {
                return Infos.GetValueOrDefault(program) ?? new ProcessRun.NotFound();
            }

            Program = program;
            Arguments = [.. arguments];

            return Answer;
        }
    }
}
