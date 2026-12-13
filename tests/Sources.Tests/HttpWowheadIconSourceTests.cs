using System.Net;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;
using Runwind.Core.GameData;
using Runwind.Sources.GameData;
using Shouldly;

namespace Runwind.Sources.Tests;

public sealed class HttpWowheadIconSourceTests
{
    private static readonly IconName Flash = IconName.Of("spell_holy_flashheal.jpg")!;

    private readonly FakeLogger<HttpWowheadIconSource> _logger = new();
    private readonly List<(string? Url, string? UserAgent)> _requests = [];
    private Func<HttpResponseMessage> _answer = () => new(HttpStatusCode.OK) { Content = new ByteArrayContent([0xFF, 0xD8, 0xFF]) };

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_icon_is_asked_of_the_CDN_by_name_in_the_large_size_and_handed_over_raw()
    {
        var download = await Source().DownloadAsync(Flash, Cancel);

        download.ShouldBeOfType<IconDownload.Downloaded>().Body.ShouldBe([0xFF, 0xD8, 0xFF]);
        _requests.ShouldBe([("https://wow.zamimg.com/images/wow/icons/large/spell_holy_flashheal.jpg", "Runwind/1.2.3")]);
        var record = _logger.Collector.GetSnapshot().ShouldHaveSingleItem();
        record.Message.ShouldStartWith("wow.zamimg.com images/wow/icons/large/spell_holy_flashheal.jpg answered 200 in ");
        record.Message.ShouldEndWith(" ms, cache miss");
    }

    [Fact]
    public async Task An_icon_the_CDN_lacks_is_unavailable()
    {
        _answer = () => new(HttpStatusCode.NotFound);

        var download = await Source().DownloadAsync(Flash, Cancel);

        download.ShouldBeOfType<IconDownload.Unavailable>().Reason.ShouldBe("HTTP 404");
        _logger.Collector.GetSnapshot().ShouldHaveSingleItem().Message.ShouldContain("answered 404");
    }

    [Fact]
    public async Task With_no_network_an_icon_is_unavailable_and_the_exception_is_logged()
    {
        _answer = () => throw new HttpRequestException(HttpRequestError.NameResolutionError);

        var download = await Source().DownloadAsync(Flash, Cancel);

        download.ShouldBeOfType<IconDownload.Unavailable>().Reason.ShouldBe("offline");
        var record = _logger.Collector.GetSnapshot().ShouldHaveSingleItem();
        record.Level.ShouldBe(LogLevel.Warning);
        record.Exception.ShouldBeOfType<HttpRequestException>();
    }

    private HttpWowheadIconSource Source() => new(new HttpClient(new StubHandler(this)), new FakeTimeProvider(), "Runwind/1.2.3", _logger);

    private sealed class StubHandler(HttpWowheadIconSourceTests test) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            test._requests.Add((request.RequestUri?.ToString(), request.Headers.UserAgent.ToString()));
            return Task.FromResult(test._answer());
        }
    }
}
