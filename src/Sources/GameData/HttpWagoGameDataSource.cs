using System.Net;
using Microsoft.Extensions.Logging;
using Runwind.Core.GameData;

namespace Runwind.Sources.GameData;

/// <summary>
/// The game's DB2 tables from wago.tools: the newest retail build, and each table of it as CSV. No key is
/// needed. The tables are far too large to hold in memory, so they are written to a scratch folder that is
/// deleted once they have been read.
/// </summary>
public sealed class HttpWagoGameDataSource(
    HttpClient httpClient,
    TimeProvider timeProvider,
    string userAgent,
    string downloadDirectory,
    ILogger<HttpWagoGameDataSource> logger) : IGameDataSource
{
    private const string Root = "https://wago.tools";

    // A download that brings nothing for this long has stalled. The whole of it may take as long as it takes.
    private static readonly TimeSpan Stall = TimeSpan.FromSeconds(60);

    public GameDataSourceId Id => GameDataSourceId.Db2;

    public async Task<GameDataRelease> FetchReleaseAsync(CancellationToken cancellationToken)
    {
        const string endpoint = "api/builds/latest";
        var started = timeProvider.GetTimestamp();
        using var stall = Stalling(cancellationToken);
        try
        {
            using var response = await SendAsync(endpoint, stall.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                Log(endpoint, response.StatusCode, started);
                return new GameDataRelease.Unavailable(Answered(response.StatusCode));
            }

            var body = await response.Content.ReadAsByteArrayAsync(stall.Token).ConfigureAwait(false);
            Log(endpoint, response.StatusCode, started);
            return new GameDataRelease.Fetched(body);
        }
        catch (Exception ex) when (Unreached(ex, cancellationToken) is { } reason)
        {
            Fail(ex, endpoint, started);
            return new GameDataRelease.Unavailable(reason);
        }
    }

    public async Task<GameDataDownload> DownloadAsync(
        string version,
        IReadOnlyList<GameDataFileRequest> files,
        IProgress<double> progress,
        CancellationToken cancellationToken)
    {
        // What a run that was cut short left behind goes first.
        var folder = new ScratchFiles(downloadDirectory, logger);
        folder.Delete();
        Directory.CreateDirectory(downloadDirectory);

        var whole = (double)files.Sum(file => file.TypicalBytes);
        long before = 0;
        var complete = false;
        try
        {
            foreach (var file in files)
            {
                var soFar = before;
                var reason = await DownloadAsync(
                    file,
                    version,
                    received => progress.Report((soFar + Math.Min(received, file.TypicalBytes)) / whole),
                    cancellationToken).ConfigureAwait(false);
                if (reason is not null)
                {
                    return new GameDataDownload.Unavailable(reason);
                }

                before += file.TypicalBytes;
                progress.Report(before / whole);
            }

            complete = true;
            return new GameDataDownload.Downloaded(folder);
        }
        finally
        {
            if (!complete)
            {
                folder.Dispose();
            }
        }
    }

    // Null when the table is in (or is one that may be missing and is), else why not.
    private async Task<string?> DownloadAsync(GameDataFileRequest file, string version, Action<long> received, CancellationToken cancellationToken)
    {
        var endpoint = $"db2/{file.Name}/csv?build={Uri.EscapeDataString(version)}";
        var started = timeProvider.GetTimestamp();
        using var stall = Stalling(cancellationToken);
        try
        {
            using var response = await SendAsync(endpoint, stall.Token).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotFound && file.Optional)
            {
                Log(endpoint, response.StatusCode, started);
                return null;
            }

            if (!response.IsSuccessStatusCode)
            {
                Log(endpoint, response.StatusCode, started);
                return $"{Answered(response.StatusCode)} for {file.Name}";
            }

            var body = await response.Content.ReadAsStreamAsync(stall.Token).ConfigureAwait(false);
            await using (body.ConfigureAwait(false))
            {
                var target = File.Create(Path.Combine(downloadDirectory, file.Name + ".csv"));
                await using (target.ConfigureAwait(false))
                {
                    var buffer = new byte[1 << 16];
                    long total = 0;
                    while (true)
                    {
                        stall.CancelAfter(Stall);
                        var read = await body.ReadAsync(buffer, stall.Token).ConfigureAwait(false);
                        if (read == 0)
                        {
                            break;
                        }

                        await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                        received(total += read);
                    }
                }
            }

            Log(endpoint, response.StatusCode, started);
            return null;
        }
        catch (Exception ex) when (Unreached(ex, cancellationToken) is { } reason)
        {
            Fail(ex, endpoint, started);
            return reason;
        }
    }

    private Task<HttpResponseMessage> SendAsync(string endpoint, CancellationToken cancellationToken)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, $"{Root}/{endpoint}");
        request.Headers.UserAgent.ParseAdd(userAgent);
        return httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
    }

    private CancellationTokenSource Stalling(CancellationToken cancellationToken)
    {
        var stall = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        stall.CancelAfter(Stall);
        return stall;
    }

    // The words for a request that didn't get through, or null for anything else, which is not ours to catch.
    private static string? Unreached(Exception exception, CancellationToken caller) => exception switch
    {
        OperationCanceledException when !caller.IsCancellationRequested => "timed out",
        HttpIOException => "the download broke off",
        HttpRequestException
        {
            HttpRequestError: HttpRequestError.NameResolutionError or HttpRequestError.ConnectionError
                or HttpRequestError.SecureConnectionError or HttpRequestError.ProxyTunnelError,
        } => "offline",
        HttpRequestException => "the download broke off",
        _ => null,
    };

    private static string Answered(HttpStatusCode status) => $"HTTP {(int)status}";

    // Every request here is one the cache didn't answer: the version asked about, or a table it lacks.
    private void Log(string endpoint, HttpStatusCode status, long started) => logger.LogInformation(
        "{Source} {Endpoint} answered {Status} in {ElapsedMs} ms, cache {Cache}",
        "wago.tools",
        endpoint,
        (int)status,
        (long)timeProvider.GetElapsedTime(started).TotalMilliseconds,
        "miss");

    private void Fail(Exception exception, string endpoint, long started) => logger.LogWarning(
        exception,
        "{Source} {Endpoint} failed after {ElapsedMs} ms, cache {Cache}",
        "wago.tools",
        endpoint,
        (long)timeProvider.GetElapsedTime(started).TotalMilliseconds,
        "miss");

    private sealed class ScratchFiles(string directory, ILogger logger) : IGameDataFiles
    {
        public Stream? Open(string name)
        {
            var path = Path.Combine(directory, name + ".csv");
            return File.Exists(path) ? File.OpenRead(path) : null;
        }

        public void Dispose() => Delete();

        public void Delete()
        {
            try
            {
                if (Directory.Exists(directory))
                {
                    Directory.Delete(directory, recursive: true);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning(ex, "The downloaded tables in {Directory} could not be deleted", directory);
            }
        }
    }
}
