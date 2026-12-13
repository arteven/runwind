using System.IO.Compression;
using System.Net;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Runwind.Core.GameData;
using Runwind.Sources.GameData;
using Shouldly;

namespace Runwind.Sources.Tests;

public sealed class HttpBossModGameDataSourceTests
{
    private const string Version = "v430.1 / v12.1.31";

    private static readonly GameDataFileRequest[] Files = [new("BigWigs", 3000), new("LittleWigs", 1000)];

    private readonly FakeLogger<HttpBossModGameDataSource> _logger = new();
    private readonly List<string> _requests = [];
    private readonly List<double> _progress = [];

    private Func<string, HttpResponseMessage> _answer = url => url.Contains("/BigWigs-", StringComparison.Ordinal)
        ? Zip(("BigWigs/Loader.lua", "-- loader"), ("BigWigs/Media/icon.tga", "art"))
        : Zip(("LittleWigs/Midnight/Trash.lua", "-- trash"), ("LittleWigs_Legion/Deep/Down/Boss.LUA", "-- boss"), ("LittleWigs/LittleWigs.toc", "toc"));

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_release_is_the_latest_releases_of_both_addons_as_one_list()
    {
        _answer = url => Ok(url.Contains("/BigWigs/", StringComparison.Ordinal) ? """{"tag_name":"v430.1"}""" : """{"tag_name":"v12.1.31"}""");

        var release = await Source().FetchReleaseAsync(Cancel);

        Encoding.UTF8.GetString(release.ShouldBeOfType<GameDataRelease.Fetched>().Response)
            .ShouldBe("""[{"tag_name":"v430.1"},{"tag_name":"v12.1.31"}]""");
        _requests.ShouldBe(
        [
            "https://api.github.com/repos/BigWigsMods/BigWigs/releases/latest",
            "https://api.github.com/repos/BigWigsMods/LittleWigs/releases/latest",
        ]);
    }

    [Fact]
    public async Task One_addon_out_of_reach_leaves_no_release()
    {
        _answer = url => url.Contains("LittleWigs", StringComparison.Ordinal) ? new HttpResponseMessage(HttpStatusCode.Forbidden) : Ok("{}");

        (await Source().FetchReleaseAsync(Cancel)).ShouldBeOfType<GameDataRelease.Unavailable>().Reason.ShouldBe("HTTP 403");
    }

    [Fact]
    public async Task Every_Lua_file_of_both_zips_is_downloaded_under_its_addon()
    {
        var download = await Source().DownloadAsync(Version, Files, new Progress(_progress), Cancel);

        using var files = download.ShouldBeOfType<GameDataDownload.Downloaded>().Files;
        _requests.ShouldBe(
        [
            "https://github.com/BigWigsMods/BigWigs/releases/download/v430.1/BigWigs-v430.1.zip",
            "https://github.com/BigWigsMods/LittleWigs/releases/download/v12.1.31/LittleWigs-v12.1.31.zip",
        ]);
        files.Names.Order(StringComparer.Ordinal).ShouldBe(
        [
            "BigWigs/BigWigs/Loader.lua",
            "LittleWigs/LittleWigs/Midnight/Trash.lua",
            "LittleWigs/LittleWigs_Legion/Deep/Down/Boss.LUA",
        ]);
        using var reader = new StreamReader(files.Open("LittleWigs/LittleWigs/Midnight/Trash.lua").ShouldNotBeNull());
        reader.ReadToEnd().ShouldBe("-- trash");
        _progress.Last().ShouldBe(1);
        _progress.ShouldBe([.. _progress.Order()]);
    }

    [Theory]
    [InlineData("<html>not a zip</html>", "the zip is damaged")]
    [InlineData(null, "HTTP 404")]
    public async Task A_zip_that_can_t_be_had_is_no_download(string? body, string reason)
    {
        _answer = _ => body is null ? new HttpResponseMessage(HttpStatusCode.NotFound) : Ok(body);

        var download = await Source().DownloadAsync(Version, Files, new Progress(_progress), Cancel);

        download.ShouldBeOfType<GameDataDownload.Unavailable>().Reason.ShouldBe(reason);
        _logger.Collector.GetSnapshot().ShouldNotBeEmpty();
    }

    [Fact]
    public async Task A_zip_with_no_Lua_file_is_no_download()
    {
        _answer = _ => Zip(("BigWigs/BigWigs.toc", "toc"));

        var download = await Source().DownloadAsync(Version, Files, new Progress(_progress), Cancel);

        download.ShouldBeOfType<GameDataDownload.Unavailable>().Reason.ShouldBe("the BigWigs zip holds no Lua files that can be read");
    }

    [Fact]
    public async Task Every_request_is_logged_with_its_status_and_duration()
    {
        using var files = ((GameDataDownload.Downloaded)await Source().DownloadAsync(Version, Files, new Progress(_progress), Cancel)).Files;

        _logger.Collector.GetSnapshot().Select(record => (record.Level, record.Message)).ShouldBe(
        [
            (LogLevel.Information, "github.com BigWigsMods/BigWigs/releases/download/v430.1/BigWigs-v430.1.zip answered 200 in 0 ms, cache miss"),
            (LogLevel.Information, "github.com BigWigsMods/LittleWigs/releases/download/v12.1.31/LittleWigs-v12.1.31.zip answered 200 in 0 ms, cache miss"),
        ]);
    }

    private HttpBossModGameDataSource Source() => new(
        new HttpClient(new Handler(request =>
        {
            _requests.Add(request.RequestUri!.AbsoluteUri);
            return _answer(request.RequestUri!.AbsoluteUri);
        })),
        new Microsoft.Extensions.Time.Testing.FakeTimeProvider(),
        "Runwind-tests/0",
        _logger);

    private static HttpResponseMessage Ok(string body) => new(HttpStatusCode.OK) { Content = new StringContent(body) };

    private static HttpResponseMessage Zip(params (string Name, string Content)[] entries)
    {
        using var zip = new MemoryStream();
        using (var archive = new ZipArchive(zip, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in entries)
            {
                using var writer = new StreamWriter(archive.CreateEntry(name).Open(), new UTF8Encoding(false));
                writer.Write(content);
            }
        }

        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(zip.ToArray()) };
    }

    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(answer(request));
    }

    private sealed class Progress(List<double> told) : IProgress<double>
    {
        public void Report(double value) => told.Add(value);
    }
}
