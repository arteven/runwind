using System.IO.Compression;
using System.Net;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Runwind.Core.GameData;
using Runwind.Sources.GameData;
using Shouldly;

namespace Runwind.Sources.Tests;

public sealed class HttpMdtGameDataSourceTests
{
    private static readonly GameDataFileRequest[] Files = [new("MythicDungeonTools", 3000)];

    private readonly FakeLogger<HttpMdtGameDataSource> _logger = new();
    private readonly List<string> _requests = [];
    private readonly List<double> _progress = [];

    private Func<string, HttpResponseMessage> _answer = _ => Zip(("MythicDungeonTools/Midnight/DenOfNalorakk.lua", "-- den"));

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_release_is_the_raw_answer_for_the_latest_release()
    {
        _answer = _ => Ok("""{"tag_name":"6.3.35"}""");

        var release = await Source().FetchReleaseAsync(Cancel);

        Encoding.UTF8.GetString(release.ShouldBeOfType<GameDataRelease.Fetched>().Response).ShouldBe("""{"tag_name":"6.3.35"}""");
        _requests.ShouldBe(["https://api.github.com/repos/Nnoggie/MythicDungeonTools/releases/latest"]);
    }

    [Fact]
    public async Task A_rate_limited_release_is_unavailable_with_the_status()
    {
        _answer = _ => new HttpResponseMessage(HttpStatusCode.Forbidden);

        (await Source().FetchReleaseAsync(Cancel)).ShouldBeOfType<GameDataRelease.Unavailable>().Reason.ShouldBe("HTTP 403");
    }

    [Fact]
    public async Task Every_Lua_file_of_the_asked_version_s_zip_is_downloaded()
    {
        _answer = _ => Zip(
            ("MythicDungeonTools/Midnight/DenOfNalorakk.lua", "-- den"),
            ("MythicDungeonTools/Deep/Down/Other.LUA", "-- other"),
            ("MythicDungeonTools/MythicDungeonTools.toc", "toc"));

        var download = await DownloadAsync();

        using var files = download.ShouldBeOfType<GameDataDownload.Downloaded>().Files;
        _requests.ShouldBe(["https://github.com/Nnoggie/MythicDungeonTools/releases/download/6.3.35/MythicDungeonTools-6.3.35.zip"]);
        files.Names.Order(StringComparer.Ordinal).ShouldBe(
        [
            "MythicDungeonTools/MythicDungeonTools/Deep/Down/Other.LUA",
            "MythicDungeonTools/MythicDungeonTools/Midnight/DenOfNalorakk.lua",
        ]);
        using var reader = new StreamReader(files.Open("MythicDungeonTools/MythicDungeonTools/Midnight/DenOfNalorakk.lua").ShouldNotBeNull());
        reader.ReadToEnd().ShouldBe("-- den");
        _progress.Last().ShouldBe(1);
        _progress.ShouldBe([.. _progress.Order()]);
    }

    [Fact]
    public async Task A_missing_zip_is_no_download_and_says_the_status()
    {
        _answer = _ => new HttpResponseMessage(HttpStatusCode.NotFound);

        (await DownloadAsync()).ShouldBeOfType<GameDataDownload.Unavailable>().Reason.ShouldBe("HTTP 404");
    }

    [Fact]
    public async Task A_zip_with_no_Lua_file_is_no_download()
    {
        _answer = _ => Zip(("MythicDungeonTools/MythicDungeonTools.toc", "toc"));

        (await DownloadAsync()).ShouldBeOfType<GameDataDownload.Unavailable>().Reason.ShouldBe("the zip holds no Lua files that can be read");
    }

    [Fact]
    public async Task A_file_that_is_no_zip_is_a_damaged_download()
    {
        _answer = _ => Ok("<html>not a zip</html>");

        (await DownloadAsync()).ShouldBeOfType<GameDataDownload.Unavailable>().Reason.ShouldBe("the zip is damaged");

        _logger.Collector.LatestRecord.Level.ShouldBe(LogLevel.Warning);
    }

    [Fact]
    public async Task A_zip_with_a_Lua_file_larger_than_any_of_the_addon_s_is_no_download()
    {
        _answer = _ => Zip(
            ("MythicDungeonTools/small.lua", "-- small"),
            ("MythicDungeonTools/huge.lua", new string('x', (8 << 20) + 1)));

        (await DownloadAsync()).ShouldBeOfType<GameDataDownload.Unavailable>().Reason.ShouldBe("the zip holds no Lua files that can be read");
    }

    [Fact]
    public async Task No_network_is_offline_and_is_logged()
    {
        _answer = _ => throw new HttpRequestException(HttpRequestError.ConnectionError);

        (await Source().FetchReleaseAsync(Cancel)).ShouldBeOfType<GameDataRelease.Unavailable>().Reason.ShouldBe("offline");
        (await DownloadAsync()).ShouldBeOfType<GameDataDownload.Unavailable>().Reason.ShouldBe("offline");

        _logger.Collector.GetSnapshot().Select(record => record.Level).ShouldBe([LogLevel.Warning, LogLevel.Warning]);
    }

    [Fact]
    public async Task Every_request_is_logged_with_its_status_and_duration()
    {
        await Source().FetchReleaseAsync(Cancel);
        using var files = (await DownloadAsync()).ShouldBeOfType<GameDataDownload.Downloaded>().Files;

        _logger.Collector.GetSnapshot().Select(record => (record.Level, record.Message)).ShouldBe(
        [
            (LogLevel.Information, "github.com repos/Nnoggie/MythicDungeonTools/releases/latest answered 200 in 0 ms, cache miss"),
            (LogLevel.Information, "github.com Nnoggie/MythicDungeonTools/releases/download/6.3.35/MythicDungeonTools-6.3.35.zip answered 200 in 0 ms, cache miss"),
        ]);
    }

    [Fact]
    public void The_source_is_the_MDT_one() => Source().Id.ShouldBe(GameDataSourceId.Mdt);

    private Task<GameDataDownload> DownloadAsync() => Source().DownloadAsync("6.3.35", Files, new Progress(_progress), Cancel);

    private HttpMdtGameDataSource Source() => new(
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
