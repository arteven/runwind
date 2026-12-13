using System.Text.Json;
using Microsoft.Extensions.Logging.Testing;
using Runwind.Core.Footage;
using Runwind.Core.Tools;
using Runwind.Sources.Footage;
using Runwind.Sources.Processes;
using Shouldly;

namespace Runwind.Sources.Tests.Footage;

// Real yt-dlp against real Twitch and YouTube (which needs Deno too). Local only: `mise run test:live`.
[Live]
public class YtDlpLiveTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_real_Twitch_video_resolves_to_a_stream()
    {
        var logger = new FakeLogger<YtDlpTwitchResolver>();
        var resolver = new YtDlpTwitchResolver(NoToolPrograms.Instance, new SystemProcessRunner(), TimeProvider.System, logger);
        var video = await NewestVideoOfAsync("warcraft");

        var result = await resolver.ResolveAsync(new FootageLocator.Twitch(video), Cancel);

        var stream = result.ShouldBeOfType<FootageResolution.Resolved>().Stream;
        stream.Scheme.ShouldBe(Uri.UriSchemeHttps);
        logger.Collector.GetSnapshot().ShouldNotContain(record => record.Message.Contains(stream.AbsolutePath));
    }

    [Fact]
    public async Task A_real_Twitch_video_checks_out_and_one_that_never_was_is_gone()
    {
        var resolver = new YtDlpTwitchResolver(NoToolPrograms.Instance, new SystemProcessRunner(), TimeProvider.System, new FakeLogger<YtDlpTwitchResolver>());
        var video = await NewestVideoOfAsync("warcraft");

        (await resolver.CheckAsync(new FootageLocator.Twitch(video), Cancel)).ShouldBe(new FootageAvailability.Available());
        (await resolver.CheckAsync(new FootageLocator.Twitch("1"), Cancel)).ShouldBe(new FootageAvailability.Gone("the video was removed"));
    }

    // Big Buck Bunny, on the Blender Foundation's channel: there to stay, and served at 1080p with its sound apart.
    private static readonly FootageLocator YouTubeVideo = new FootageLocator.YouTube("aqz-KE-bpKQ");

    [Fact]
    public async Task A_real_YouTube_video_resolves_to_a_stream_for_the_picture_and_one_for_the_sound()
    {
        var logger = new FakeLogger<YtDlpYouTubeResolver>();
        var resolver = new YtDlpYouTubeResolver(NoToolPrograms.Instance, new SystemProcessRunner(), TimeProvider.System, logger);

        var result = await resolver.ResolveAsync(YouTubeVideo, Cancel);

        var resolved = result.ShouldBeOfType<FootageResolution.Resolved>();
        resolved.Stream.Scheme.ShouldBe(Uri.UriSchemeHttps);
        var audio = resolved.Audio.ShouldNotBeNull();
        audio.ShouldNotBe(resolved.Stream);
        logger.Collector.GetSnapshot().ShouldNotContain(record => record.Message.Contains(resolved.Stream.Query) || record.Message.Contains(audio.Query));
    }

    [Fact]
    public async Task A_real_YouTube_video_that_never_was_is_gone()
    {
        var resolver = new YtDlpYouTubeResolver(NoToolPrograms.Instance, new SystemProcessRunner(), TimeProvider.System, new FakeLogger<YtDlpYouTubeResolver>());

        (await resolver.CheckAsync(new FootageLocator.YouTube("AAAAAAAAAAA"), Cancel)).ShouldBe(new FootageAvailability.Gone("the video was removed"));
    }

    // Twitch videos expire, so the test takes whatever a large channel has now instead of a fixed id.
    private static async Task<string> NewestVideoOfAsync(string channel)
    {
        var run = await new SystemProcessRunner().RunAsync(
            "yt-dlp",
            ["--ignore-config", "--flat-playlist", "--playlist-end", "1", "-J", $"https://www.twitch.tv/{channel}/videos?filter=archives&sort=time"],
            Cancel);
        var exited = run.ShouldBeOfType<ProcessRun.Exited>();
        exited.ExitCode.ShouldBe(0, exited.Error);
        using var list = JsonDocument.Parse(exited.Output);
        return list.RootElement.GetProperty("entries")[0].GetProperty("id").GetString()!;
    }
}
