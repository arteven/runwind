using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;
using Runwind.Core.Footage;
using Runwind.Sources.Footage;
using Runwind.Sources.Processes;
using Shouldly;

namespace Runwind.Sources.Tests.Footage;

// The yt-dlp adapter for YouTube over a scripted process: the formats it asks for, the two streams
// it makes of the answer, the Deno it needs and why a video can't play.
public class YtDlpYouTubeResolverTests
{
    private const string Video = "https://rr1.googlevideo.com/videoplayback?itag=137&sig=SECRET-VIDEO";
    private const string Audio = "https://rr1.googlevideo.com/videoplayback?itag=251&sig=SECRET-AUDIO";

    private readonly YtDlpTwitchResolverTests.FakeRunner _runner = new();
    private readonly FakeLogger<YtDlpYouTubeResolver> _logger = new();
    private readonly FakeTimeProvider _time = new();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private YtDlpYouTubeResolver Resolver => new(new YtDlpOptions(), _runner, _time, _logger);

    private static readonly FootageLocator Locator = new FootageLocator.YouTube("abc-DEF_123");

    private IReadOnlyList<FakeLogRecord> Log => _logger.Collector.GetSnapshot();

    // Listed sound first, as nothing says which way round yt-dlp puts them.
    private static string Pair(string video = Video, string audio = Audio) => $$"""
        {"id":"abc-DEF_123","requested_formats":[
          {"format_id":"251","vcodec":"none","acodec":"opus","url":"{{audio}}"},
          {"format_id":"137","vcodec":"avc1.640028","acodec":"none","url":"{{video}}"}]}
        """;

    private void Answer(string output) => _runner.Answer = new ProcessRun.Exited(0, output, string.Empty);

    private void Fail(string error) => _runner.Answer = new ProcessRun.Exited(1, string.Empty, error);

    [Fact]
    public void It_resolves_YouTube_and_leaves_the_rest_to_other_adapters()
    {
        Resolver.Handles(Locator).ShouldBeTrue();
        Resolver.Handles(new FootageLocator.Twitch("1")).ShouldBeFalse();
    }

    [Fact]
    public async Task It_asks_for_at_most_1080p_H264_then_VP9_then_anything_with_the_original_sound()
    {
        Answer(Pair());

        await Resolver.ResolveAsync(Locator, Cancel);

        _runner.Program.ShouldBe("yt-dlp");
        var format = _runner.Arguments[Array.IndexOf(_runner.Arguments, "-f") + 1];
        format.ShouldBe("(bv[height<=1080][vcodec^=avc1]/bv[height<=1080][vcodec~='^vp0?9']/bv[height<=1080])"
            + "+(ba[language_preference>=10]/ba)/b[height<=1080]");
        _runner.Arguments.ShouldContain("-J");
        _runner.Arguments.ShouldContain("--ignore-config");
        _runner.Arguments[^2..].ShouldBe(["--", "https://www.youtube.com/watch?v=abc-DEF_123"]);
    }

    [Fact]
    public async Task The_picture_and_the_sound_come_as_two_streams()
    {
        Answer(Pair());

        var result = await Resolver.ResolveAsync(Locator, Cancel);

        result.ShouldBe(new FootageResolution.Resolved(new Uri(Video), new Uri(Audio)));
        Log.ShouldContain(record => record.Message.Contains("rr1.googlevideo.com") && record.Message.Contains("abc-DEF_123"));
        Log.ShouldContain(record => record.Level == LogLevel.Information && record.Message.Contains("exited with 0"));
        Log.ShouldNotContain(record => record.Message.Contains("SECRET") || record.Message.Contains("videoplayback"));
    }

    [Fact]
    public async Task A_video_with_only_one_stream_for_both_plays_as_that()
    {
        Answer($$"""{"url":"{{Video}}"}""");

        (await Resolver.ResolveAsync(Locator, Cancel)).ShouldBe(new FootageResolution.Resolved(new Uri(Video)));
    }

    [Theory]
    [InlineData("""{"requested_formats":[]}""")]
    [InlineData("""{"requested_formats":[{"vcodec":"avc1","url":"file:///etc/passwd"},{"vcodec":"none","url":"https://a.example/a"}]}""")]
    [InlineData("""{"requested_formats":[{"vcodec":"avc1","url":"https://v.example/v"},{"vcodec":"none"}]}""")]
    [InlineData("""{"requested_formats":[{"vcodec":"avc1","url":"https://v.example/v"},{"vcodec":"none","url":"/etc/passwd"}]}""")]
    public async Task An_answer_without_both_web_streams_is_unavailable(string output)
    {
        Answer(output);

        (await Resolver.ResolveAsync(Locator, Cancel)).ShouldBe(new FootageResolution.Unavailable("yt-dlp gave no stream to play"));
    }

    // Without Deno yt-dlp still answers, with fewer formats and no word of it: it is asked after first.
    [Fact]
    public async Task A_missing_Deno_is_named_and_yt_dlp_is_not_run()
    {
        _runner.Missing.Add("deno");
        Answer(Pair());

        (await Resolver.ResolveAsync(Locator, Cancel)).ShouldBe(new FootageResolution.ToolMissing("Deno"));
        (await Resolver.CheckAsync(Locator, Cancel)).ShouldBe(new FootageAvailability.ToolMissing("Deno"));

        _runner.Programs.ShouldNotContain("yt-dlp");
        Log.ShouldContain(record => record.Level == LogLevel.Warning && record.Message.Contains("Deno was not found"));
    }

    // A version manager's shim with no version set, say: yt-dlp goes on without it just the same.
    [Fact]
    public async Task A_Deno_that_fails_counts_as_missing()
    {
        _runner.Version = new ProcessRun.Exited(1, string.Empty, "No version is set for shim: deno");
        Answer(Pair());

        (await Resolver.ResolveAsync(Locator, Cancel)).ShouldBe(new FootageResolution.ToolMissing("Deno"));

        _runner.Programs.ShouldNotContain("yt-dlp");
        Log.ShouldContain(record => record.Level == LogLevel.Warning && record.Message.Contains("Deno exited with 1"));
    }

    [Fact]
    public async Task A_Deno_that_cannot_be_started_is_the_one_named()
    {
        _runner.Unstartable.Add("deno");
        Answer(Pair());

        (await Resolver.ResolveAsync(Locator, Cancel)).ShouldBe(new FootageResolution.ToolMissing("Deno"));

        _runner.Programs.ShouldNotContain("yt-dlp");
        Log.ShouldContain(record => record.Level == LogLevel.Error && record.Message.Contains("Deno could not be run") && record.Exception != null);
    }

    [Fact]
    public async Task A_missing_yt_dlp_is_named()
    {
        _runner.Missing.Add("yt-dlp");

        (await Resolver.ResolveAsync(Locator, Cancel)).ShouldBe(new FootageResolution.ToolMissing("yt-dlp"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc&list=1")]
    [InlineData("../x")]
    public async Task Something_that_is_not_a_video_id_runs_nothing(string id)
    {
        (await Resolver.CheckAsync(new FootageLocator.YouTube(id), Cancel))
            .ShouldBe(new FootageAvailability.Gone("this is not a YouTube video id"));

        _runner.Programs.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("This video is unavailable", "the video was removed")]
    [InlineData("Video unavailable. This video has been removed by the uploader", "the video was removed")]
    [InlineData("This video is no longer available because the YouTube account associated with this video has been terminated.", "the video was removed")]
    [InlineData("Private video. Sign in if you've been granted access to this video", "the video is private")]
    [InlineData("Join this channel to get access to members-only content like this video", "the video is for members only")]
    [InlineData("Sign in to confirm your age. This video may be inappropriate for some users.", "the video is age-restricted")]
    [InlineData("The uploader has not made this video available in your country", "the video is not available in your country")]
    public async Task A_check_says_why_the_video_is_gone(string message, string reason)
    {
        Fail($"ERROR: [youtube] abc-DEF_123: {message}");

        (await Resolver.CheckAsync(Locator, Cancel)).ShouldBe(new FootageAvailability.Gone(reason));
    }

    // YouTube turning a request away says nothing about the video: it must not be struck off for it.
    [Theory]
    [InlineData("Video unavailable. This content isn’t available, try again later.", "YouTube is turning requests away for now")]
    [InlineData("Sign in to confirm you’re not a bot. Use --cookies-from-browser or --cookies for the authentication.", "YouTube asks for a sign-in to show this is not a bot")]
    [InlineData("Unable to download API page: HTTP Error 503: Service Unavailable", "yt-dlp failed: Unable to download API page: HTTP Error 503: Service Unavailable")]
    [InlineData("Requested format is not available", "yt-dlp failed: Requested format is not available")]
    [InlineData("Video unavailable. YouTube is requiring a captcha challenge before playback", "YouTube asks for a captcha before playback")]
    public async Task A_check_that_fails_for_another_reason_does_not_know(string message, string reason)
    {
        Fail($"ERROR: [youtube] abc-DEF_123: {message}");

        (await Resolver.CheckAsync(Locator, Cancel)).ShouldBe(new FootageAvailability.Unknown(reason));
    }
}
