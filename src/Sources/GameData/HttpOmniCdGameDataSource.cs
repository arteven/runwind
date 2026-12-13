using System.IO.Compression;
using System.Net;
using Microsoft.Extensions.Logging;
using Runwind.Core.GameData;
using Runwind.Core.GameData.OmniCd;

namespace Runwind.Sources.GameData;

/// <summary>
/// The OmniCD addon's spell list from the GitHub mirror of its releases: which release is the latest, and from its zip the one
/// file that holds the list. No key is needed. The list is all rights reserved, so it is read on this machine and never
/// shipped; the zip is held in memory and only the list file is kept.
/// </summary>
public sealed class HttpOmniCdGameDataSource(
    HttpClient httpClient,
    TimeProvider timeProvider,
    string userAgent,
    ILogger<HttpOmniCdGameDataSource> logger) : IGameDataSource
{
    private const string Host = "github.com";
    private const string ReleaseEndpoint = "repos/curseforge-mirror/omnicd/releases/latest";
    private const string DownloadFolder = "curseforge-mirror/omnicd/releases/latest/download/";

    // The zip is under a megabyte and the list file well under a few; anything far past that is no addon.
    private const long LargestZip = 16 << 20;
    private const long LargestFile = 8 << 20;

    // A download that brings nothing for this long has stalled.
    private static readonly TimeSpan Stall = TimeSpan.FromSeconds(60);

    public GameDataSourceId Id => GameDataSourceId.OmniCd;

    public async Task<GameDataRelease> FetchReleaseAsync(CancellationToken cancellationToken)
    {
        var started = timeProvider.GetTimestamp();
        using var stall = Stalling(cancellationToken);
        try
        {
            using var request = Request("https://api.github.com/" + ReleaseEndpoint);
            request.Headers.Accept.ParseAdd("application/vnd.github+json");
            using var response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, stall.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                Log(ReleaseEndpoint, response.StatusCode, started);
                return new GameDataRelease.Unavailable(Answered(response.StatusCode));
            }

            var body = await response.Content.ReadAsByteArrayAsync(stall.Token).ConfigureAwait(false);
            Log(ReleaseEndpoint, response.StatusCode, started);
            return new GameDataRelease.Fetched(body);
        }
        catch (Exception ex) when (NetworkFailure.ReasonOf(ex, cancellationToken) is { } reason)
        {
            Fail(ex, ReleaseEndpoint, started);
            return new GameDataRelease.Unavailable(reason);
        }
    }

    public async Task<GameDataDownload> DownloadAsync(
        string version,
        IReadOnlyList<GameDataFileRequest> files,
        IProgress<double> progress,
        CancellationToken cancellationToken)
    {
        var endpoint = DownloadFolder + OmniCdGameDataReader.AssetName(version);
        var started = timeProvider.GetTimestamp();
        using var stall = Stalling(cancellationToken);
        try
        {
            using var request = Request($"https://{Host}/{endpoint}");
            using var response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, stall.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                Log(endpoint, response.StatusCode, started);
                return new GameDataDownload.Unavailable(Answered(response.StatusCode));
            }

            var zip = await ReadZipAsync(response, files.Sum(file => file.TypicalBytes), progress, stall, cancellationToken).ConfigureAwait(false);
            Log(endpoint, response.StatusCode, started);
            if (zip is null)
            {
                return new GameDataDownload.Unavailable("the zip is too large");
            }

            return Extract(zip, files) is { } extracted
                ? new GameDataDownload.Downloaded(extracted)
                : new GameDataDownload.Unavailable("the zip holds no spell list");
        }
        catch (Exception ex) when (NetworkFailure.ReasonOf(ex, cancellationToken) is { } reason)
        {
            Fail(ex, endpoint, started);
            return new GameDataDownload.Unavailable(reason);
        }
        catch (InvalidDataException ex)
        {
            Fail(ex, endpoint, started);
            return new GameDataDownload.Unavailable("the zip is damaged");
        }
    }

    private HttpRequestMessage Request(string url)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.UserAgent.ParseAdd(userAgent);
        return request;
    }

    // The whole zip, or null when it is larger than any addon is.
    private static async Task<byte[]?> ReadZipAsync(HttpResponseMessage response, long typical, IProgress<double> progress, CancellationTokenSource stall, CancellationToken cancellationToken)
    {
        var whole = response.Content.Headers.ContentLength is > 0 and var length ? length : typical;
        var body = await response.Content.ReadAsStreamAsync(stall.Token).ConfigureAwait(false);
        await using (body.ConfigureAwait(false))
        {
            using var zip = new MemoryStream();
            var buffer = new byte[1 << 16];
            while (true)
            {
                stall.CancelAfter(Stall);
                var read = await body.ReadAsync(buffer, stall.Token).ConfigureAwait(false);
                if (read == 0)
                {
                    progress.Report(1);
                    return zip.ToArray();
                }

                if (zip.Length + read > LargestZip)
                {
                    return null;
                }

                await zip.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                progress.Report(Math.Min(0.99, zip.Length / (double)Math.Max(whole, 1)));
            }
        }
    }

    // Each requested file is the entry of the zip that is that name's .lua under the addon's Modules/Spells folder.
    private static BytesGameDataFiles? Extract(byte[] zip, IReadOnlyList<GameDataFileRequest> requested)
    {
        using var archive = new ZipArchive(new MemoryStream(zip, writable: false), ZipArchiveMode.Read);
        var found = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var file in requested)
        {
            var suffix = $"/Modules/Spells/{file.Name}.lua";
            var entry = archive.Entries.FirstOrDefault(candidate => candidate.FullName.EndsWith(suffix, StringComparison.Ordinal));
            if (entry is null)
            {
                if (file.Optional)
                {
                    continue;
                }

                return null;
            }

            using var content = entry.Open();
            using var bytes = new MemoryStream();
            var buffer = new byte[1 << 16];
            int read;
            while ((read = content.Read(buffer, 0, buffer.Length)) > 0)
            {
                if (bytes.Length + read > LargestFile)
                {
                    return null;
                }

                bytes.Write(buffer, 0, read);
            }

            found[file.Name] = bytes.ToArray();
        }

        return new BytesGameDataFiles(found);
    }

    private CancellationTokenSource Stalling(CancellationToken cancellationToken)
    {
        var stall = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        stall.CancelAfter(Stall);
        return stall;
    }

    private static string Answered(HttpStatusCode status) => $"HTTP {(int)status}";

    private void Log(string endpoint, HttpStatusCode status, long started) => logger.LogInformation(
        "{Source} {Endpoint} answered {Status} in {ElapsedMs} ms, cache {Cache}",
        Host,
        endpoint,
        (int)status,
        (long)timeProvider.GetElapsedTime(started).TotalMilliseconds,
        "miss");

    private void Fail(Exception exception, string endpoint, long started) => logger.LogWarning(
        exception,
        "{Source} {Endpoint} failed after {ElapsedMs} ms, cache {Cache}",
        Host,
        endpoint,
        (long)timeProvider.GetElapsedTime(started).TotalMilliseconds,
        "miss");

    private sealed class BytesGameDataFiles(Dictionary<string, byte[]> files) : IGameDataFiles
    {
        public Stream? Open(string name) => files.TryGetValue(name, out var bytes) ? new MemoryStream(bytes, writable: false) : null;

        public void Dispose()
        {
        }
    }
}
