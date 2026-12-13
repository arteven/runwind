using System.IO.Compression;
using System.Net;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Runwind.Core.GameData;
using Runwind.Sources.GameData;
using Shouldly;

namespace Runwind.Sources.Tests;

public sealed class HttpOmniCdGameDataSourceTests
{
    private const string ListInZip = "OmniCD/Modules/Spells/Spells_Mainline.lua";

    private static readonly GameDataFileRequest[] Files = [new("Spells_Mainline", 110_000)];

    private readonly FakeLogger<HttpOmniCdGameDataSource> _logger = new();
    private readonly List<HttpRequestMessage> _requests = [];
    private readonly List<double> _progress = [];

    private Func<string, HttpResponseMessage> _answer = _ => Zip((ListInZip, "E.spell_db = {}\n"));

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_release_is_the_raw_answer_for_the_latest_release_of_the_mirror()
    {
        _answer = _ => Ok("""{"assets":[{"name":"omnicd-v2.8.35.1.zip"}]}""");

        var release = await Source().FetchReleaseAsync(Cancel);

        Encoding.UTF8.GetString(release.ShouldBeOfType<GameDataRelease.Fetched>().Response).ShouldContain("omnicd-v2.8.35.1.zip");
        _requests.Select(request => request.RequestUri!.AbsoluteUri).ShouldBe(["https://api.github.com/repos/curseforge-mirror/omnicd/releases/latest"]);
        _requests[0].Headers.UserAgent.ToString().ShouldBe("Runwind-tests/0");
        _requests[0].Headers.Accept.ToString().ShouldBe("application/vnd.github+json");
    }

    [Fact]
    public async Task The_list_is_the_file_of_the_zip_of_the_asked_version()
    {
        var download = await Source().DownloadAsync("2.8.35.1", Files, new Progress(_progress), Cancel);

        using var files = download.ShouldBeOfType<GameDataDownload.Downloaded>().Files;
        _requests.Select(request => request.RequestUri!.AbsoluteUri).ShouldBe(["https://github.com/curseforge-mirror/omnicd/releases/latest/download/omnicd-v2.8.35.1.zip"]);
        using (var reader = new StreamReader(files.Open("Spells_Mainline").ShouldNotBeNull()))
        {
            reader.ReadToEnd().ShouldBe("E.spell_db = {}\n");
        }

        files.Open("Spells_Classic").ShouldBeNull();
        _progress.Last().ShouldBe(1);
        _progress.ShouldBe([.. _progress.Order()]);
    }

    [Fact]
    public async Task A_missing_asset_is_a_download_that_is_not_there_and_says_the_status()
    {
        _answer = _ => new HttpResponseMessage(HttpStatusCode.NotFound);

        var download = await Source().DownloadAsync("2.8.35.1", Files, new Progress(_progress), Cancel);

        download.ShouldBeOfType<GameDataDownload.Unavailable>().Reason.ShouldBe("HTTP 404");
    }

    [Fact]
    public async Task A_rate_limited_release_is_unavailable_with_the_status()
    {
        _answer = _ => new HttpResponseMessage(HttpStatusCode.Forbidden);

        (await Source().FetchReleaseAsync(Cancel)).ShouldBeOfType<GameDataRelease.Unavailable>().Reason.ShouldBe("HTTP 403");
    }

    [Fact]
    public async Task A_zip_with_no_spell_list_is_unavailable_and_says_so()
    {
        _answer = _ => Zip(("OmniCD/Modules/Spells/Spells_Classic.lua", "E.spell_db = {}\n"));

        var download = await Source().DownloadAsync("2.8.35.1", Files, new Progress(_progress), Cancel);

        download.ShouldBeOfType<GameDataDownload.Unavailable>().Reason.ShouldBe("the zip holds no spell list");
    }

    [Fact]
    public async Task A_file_that_is_no_zip_is_a_damaged_download()
    {
        _answer = _ => Ok("<html>not a zip</html>");

        var download = await Source().DownloadAsync("2.8.35.1", Files, new Progress(_progress), Cancel);

        download.ShouldBeOfType<GameDataDownload.Unavailable>().Reason.ShouldBe("the zip is damaged");
        _logger.Collector.LatestRecord.Level.ShouldBe(LogLevel.Warning);
    }

    [Fact]
    public async Task A_zip_larger_than_any_addon_is_not_held()
    {
        _answer = _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[(16 << 20) + 1]) };

        var download = await Source().DownloadAsync("2.8.35.1", Files, new Progress(_progress), Cancel);

        download.ShouldBeOfType<GameDataDownload.Unavailable>().Reason.ShouldBe("the zip is too large");
    }

    [Fact]
    public async Task A_list_file_larger_than_any_list_is_not_read()
    {
        _answer = _ => Zip((ListInZip, new string('x', (8 << 20) + 1)));

        var download = await Source().DownloadAsync("2.8.35.1", Files, new Progress(_progress), Cancel);

        download.ShouldBeOfType<GameDataDownload.Unavailable>().Reason.ShouldBe("the zip holds no spell list");
    }

    [Fact]
    public async Task No_network_is_offline_and_is_logged()
    {
        _answer = _ => throw new HttpRequestException(HttpRequestError.ConnectionError);

        (await Source().FetchReleaseAsync(Cancel)).ShouldBeOfType<GameDataRelease.Unavailable>().Reason.ShouldBe("offline");
        (await Source().DownloadAsync("2.8.35.1", Files, new Progress(_progress), Cancel)).ShouldBeOfType<GameDataDownload.Unavailable>().Reason.ShouldBe("offline");

        _logger.Collector.GetSnapshot().Select(record => record.Level).ShouldBe([LogLevel.Warning, LogLevel.Warning]);
    }

    [Fact]
    public async Task Every_request_is_logged_with_its_status_and_duration()
    {
        _answer = url => url.Contains("api.github.com", StringComparison.Ordinal) ? Ok("{}") : Zip((ListInZip, "E.spell_db = {}\n"));

        await Source().FetchReleaseAsync(Cancel);
        using var files = ((GameDataDownload.Downloaded)await Source().DownloadAsync("2.8.35.1", Files, new Progress(_progress), Cancel)).Files;

        _logger.Collector.GetSnapshot().Select(record => record.Message).ShouldBe(
        [
            "github.com repos/curseforge-mirror/omnicd/releases/latest answered 200 in 0 ms, cache miss",
            "github.com curseforge-mirror/omnicd/releases/latest/download/omnicd-v2.8.35.1.zip answered 200 in 0 ms, cache miss",
        ]);
    }

    [Fact]
    public void The_source_is_the_OmniCD_one() => Source().Id.ShouldBe(GameDataSourceId.OmniCd);

    private HttpOmniCdGameDataSource Source() => new(
        new HttpClient(new Handler(request =>
        {
            _requests.Add(request);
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
