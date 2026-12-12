using System.Text.Json;
using Microsoft.Extensions.Logging.Testing;
using Runwind.Core.Footage;
using Runwind.Sources.Footage;
using Runwind.Sources.Processes;
using Shouldly;

namespace Runwind.Sources.Tests.Footage;

// Real yt-dlp against real Twitch. Local only: `mise run test:live`.
[Live]
public class YtDlpLiveTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_real_Twitch_video_resolves_to_a_stream()
    {
        var logger = new FakeLogger<YtDlpFootageResolver>();
        var resolver = new YtDlpFootageResolver(new YtDlpOptions(), new SystemProcessRunner(), TimeProvider.System, logger);
        var video = await NewestVideoOfAsync("warcraft");

        var result = await resolver.ResolveAsync(new FootageLocator.Twitch(video), Cancel);

        var stream = result.ShouldBeOfType<FootageResolution.Resolved>().Stream;
        stream.Scheme.ShouldBe(Uri.UriSchemeHttps);
        logger.Collector.GetSnapshot().ShouldNotContain(record => record.Message.Contains(stream.AbsolutePath));
    }

    [Fact]
    public async Task A_real_Twitch_video_checks_out_and_one_that_never_was_is_gone()
    {
        var resolver = new YtDlpFootageResolver(new YtDlpOptions(), new SystemProcessRunner(), TimeProvider.System, new FakeLogger<YtDlpFootageResolver>());
        var video = await NewestVideoOfAsync("warcraft");

        (await resolver.CheckAsync(new FootageLocator.Twitch(video), Cancel)).ShouldBe(new FootageAvailability.Available());
        (await resolver.CheckAsync(new FootageLocator.Twitch("1"), Cancel)).ShouldBe(new FootageAvailability.Gone("the video was removed"));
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
