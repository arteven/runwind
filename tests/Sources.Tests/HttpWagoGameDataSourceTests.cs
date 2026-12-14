using System.Net;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Runwind.Core.GameData;
using Runwind.Sources.GameData;
using Shouldly;

namespace Runwind.Sources.Tests;

public sealed class HttpWagoGameDataSourceTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("runwind-wago-").FullName;
    private readonly FakeLogger<HttpWagoGameDataSource> _logger = new();
    private readonly List<string> _requests = [];
    private readonly List<double> _progress = [];

    private Func<string, HttpResponseMessage> _answer = url => Ok($"id\n{url}\n");

    private static readonly GameDataFileRequest[] Files =
    [
        new("Spell", 300),
        new("SpellName", 100, Optional: true),
    ];

    private string Scratch => Path.Combine(_folder, "download");

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public async Task The_release_is_the_raw_answer_of_the_latest_builds()
    {
        _answer = _ => Ok("""{"wow":{"version":"12.1.7.1"}}""");

        var release = await Source().FetchReleaseAsync(Cancel);

        Encoding.UTF8.GetString(release.ShouldBeOfType<GameDataRelease.Fetched>().Response).ShouldContain("12.1.7.1");
        _requests.ShouldBe(["https://wago.tools/api/builds/latest"]);
    }

    [Fact]
    public async Task Each_table_of_the_build_is_downloaded_and_deleted_once_read()
    {
        var download = await Source().DownloadAsync("12.1.7.1", Files, new Progress(_progress), Cancel);

        var files = download.ShouldBeOfType<GameDataDownload.Downloaded>().Files;
        _requests.ShouldBe(["https://wago.tools/db2/Spell/csv?build=12.1.7.1", "https://wago.tools/db2/SpellName/csv?build=12.1.7.1"]);
        using (var reader = new StreamReader(files.Open("Spell").ShouldNotBeNull()))
        {
            reader.ReadToEnd().ShouldContain("db2/Spell/csv");
        }

        files.Open("SpellMisc").ShouldBeNull();
        _progress.Last().ShouldBe(1);
        _progress.ShouldBe([.. _progress.Order()]);
        files.Dispose();
        Directory.Exists(Scratch).ShouldBeFalse();
    }

    [Fact]
    public async Task A_table_that_may_be_missing_and_is_leaves_the_download_whole()
    {
        _answer = url => url.Contains("SpellName", StringComparison.Ordinal) ? new HttpResponseMessage(HttpStatusCode.NotFound) : Ok("id\n");

        var download = await Source().DownloadAsync("12.1.7.1", Files, new Progress(_progress), Cancel);

        using var files = download.ShouldBeOfType<GameDataDownload.Downloaded>().Files;
        files.Open("SpellName").ShouldBeNull();
    }

    [Fact]
    public async Task A_server_error_ends_the_download_and_leaves_nothing_behind()
    {
        _answer = url => url.Contains("SpellName", StringComparison.Ordinal) ? new HttpResponseMessage(HttpStatusCode.BadGateway) : Ok("id\n");

        var download = await Source().DownloadAsync("12.1.7.1", Files, new Progress(_progress), Cancel);

        download.ShouldBeOfType<GameDataDownload.Unavailable>().Reason.ShouldBe("HTTP 502 for SpellName");
        Directory.Exists(Scratch).ShouldBeFalse();
    }

    [Fact]
    public async Task No_network_is_offline_and_is_logged()
    {
        _answer = _ => throw new HttpRequestException(HttpRequestError.ConnectionError);

        (await Source().FetchReleaseAsync(Cancel)).ShouldBeOfType<GameDataRelease.Unavailable>().Reason.ShouldBe("offline");

        _logger.Collector.LatestRecord.Level.ShouldBe(LogLevel.Warning);
    }

    [Fact]
    public async Task Every_request_is_logged_with_its_status_and_duration()
    {
        using var files = ((GameDataDownload.Downloaded)await Source().DownloadAsync("12.1.7.1", Files, new Progress(_progress), Cancel)).Files;

        _logger.Collector.GetSnapshot().Select(record => record.Message).ShouldBe(
        [
            "wago.tools db2/Spell/csv?build=12.1.7.1 answered 200 in 0 ms, cache miss",
            "wago.tools db2/SpellName/csv?build=12.1.7.1 answered 200 in 0 ms, cache miss",
        ]);
    }

    private HttpWagoGameDataSource Source() => new(
        new HttpClient(new Handler(url =>
        {
            _requests.Add(url);
            return _answer(url);
        })),
        new Microsoft.Extensions.Time.Testing.FakeTimeProvider(),
        "Runwind-tests/0",
        Scratch,
        _logger);

    private static HttpResponseMessage Ok(string body) => new(HttpStatusCode.OK) { Content = new StringContent(body) };

    private sealed class Handler(Func<string, HttpResponseMessage> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(answer(request.RequestUri!.AbsoluteUri));
    }

    private sealed class Progress(List<double> told) : IProgress<double>
    {
        public void Report(double value) => told.Add(value);
    }
}
