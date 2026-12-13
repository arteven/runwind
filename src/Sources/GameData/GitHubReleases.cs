using System.IO.Compression;
using System.Net;
using Microsoft.Extensions.Logging;
using Runwind.Core.GameData;

namespace Runwind.Sources.GameData;

/// <summary>What asking GitHub came to: the body, or a few words on why there is none.</summary>
internal readonly record struct GitHubAnswer(byte[]? Body, string Failure)
{
    public static GitHubAnswer Failed(string reason) => new(null, reason);
}

/// <summary>
/// What the addon sources ask of GitHub, with no key: a repository's latest release, and a release's zip. A zip is held in
/// memory, a stalled download is given up on, and every request is logged.
/// </summary>
internal sealed class GitHubReleases(HttpClient httpClient, TimeProvider timeProvider, string userAgent, ILogger logger)
{
    private const string Host = "github.com";

    // A download that brings nothing for this long has stalled.
    private static readonly TimeSpan Stall = TimeSpan.FromSeconds(60);

    /// <summary>The API's answer about the latest release of <paramref name="repository"/>, as <c>owner/name</c>.</summary>
    public async Task<GitHubAnswer> LatestAsync(string repository, CancellationToken cancellationToken)
    {
        var endpoint = $"repos/{repository}/releases/latest";
        var started = timeProvider.GetTimestamp();
        using var stall = Stalling(cancellationToken);
        try
        {
            using var request = Request("https://api.github.com/" + endpoint);
            request.Headers.Accept.ParseAdd("application/vnd.github+json");
            using var response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, stall.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                Log(endpoint, response.StatusCode, started);
                return GitHubAnswer.Failed(Answered(response.StatusCode));
            }

            var body = await response.Content.ReadAsByteArrayAsync(stall.Token).ConfigureAwait(false);
            Log(endpoint, response.StatusCode, started);
            return new GitHubAnswer(body, string.Empty);
        }
        catch (Exception ex) when (NetworkFailure.ReasonOf(ex, cancellationToken) is { } reason)
        {
            Fail(ex, endpoint, started);
            return GitHubAnswer.Failed(reason);
        }
    }

    /// <summary>The zip at <paramref name="path"/> under github.com.</summary>
    /// <param name="typical">About how large it is, to tell how far it has got when the answer doesn't say.</param>
    /// <param name="largest">Anything past this is no addon.</param>
    public async Task<GitHubAnswer> ZipAsync(string path, long typical, long largest, IProgress<double> progress, CancellationToken cancellationToken)
    {
        var started = timeProvider.GetTimestamp();
        using var stall = Stalling(cancellationToken);
        try
        {
            using var request = Request($"https://{Host}/{path}");
            using var response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, stall.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                Log(path, response.StatusCode, started);
                return GitHubAnswer.Failed(Answered(response.StatusCode));
            }

            var zip = await ReadAsync(response, typical, largest, progress, stall, cancellationToken).ConfigureAwait(false);
            Log(path, response.StatusCode, started);
            return zip is null ? GitHubAnswer.Failed("the zip is too large") : new GitHubAnswer(zip, string.Empty);
        }
        catch (Exception ex) when (NetworkFailure.ReasonOf(ex, cancellationToken) is { } reason)
        {
            Fail(ex, path, started);
            return GitHubAnswer.Failed(reason);
        }
    }

    /// <summary>Notes a zip that was fetched and can't be opened.</summary>
    public void Damaged(Exception exception, string path) =>
        logger.LogWarning(exception, "{Source} {Endpoint} is damaged", Host, path);

    private HttpRequestMessage Request(string url)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.UserAgent.ParseAdd(userAgent);
        return request;
    }

    // The whole body, or null when it is larger than `largest`.
    private static async Task<byte[]?> ReadAsync(HttpResponseMessage response, long typical, long largest, IProgress<double> progress, CancellationTokenSource stall, CancellationToken cancellationToken)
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

                if (zip.Length + read > largest)
                {
                    return null;
                }

                await zip.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                progress.Report(Math.Min(0.99, zip.Length / (double)Math.Max(whole, 1)));
            }
        }
    }

    private static CancellationTokenSource Stalling(CancellationToken cancellationToken)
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
}

/// <summary>The files of a download taken out of a zip, held in memory.</summary>
internal sealed class BytesGameDataFiles(Dictionary<string, byte[]> files) : IGameDataFiles
{
    public IEnumerable<string> Names => files.Keys;

    public Stream? Open(string name) => files.TryGetValue(name, out var bytes) ? new MemoryStream(bytes, writable: false) : null;

    public void Dispose()
    {
    }
}

/// <summary>Takes entries out of an untrusted zip, each no larger than it may be.</summary>
internal static class ZipEntries
{
    /// <summary>
    /// Puts every Lua file of the zip into <paramref name="found"/>, whatever its folder, under <paramref name="prefix"/>.
    /// False when there is none, or one is larger than <paramref name="largestFile"/>, or all are more than
    /// <paramref name="left"/> still allows.
    /// </summary>
    /// <exception cref="InvalidDataException">The zip is damaged.</exception>
    public static bool TakeLua(byte[] zip, string prefix, Dictionary<string, byte[]> found, long largestFile, ref long left)
    {
        using var archive = new ZipArchive(new MemoryStream(zip, writable: false), ZipArchiveMode.Read);
        var any = false;
        foreach (var entry in archive.Entries.Where(entry => entry.FullName.EndsWith(".lua", StringComparison.OrdinalIgnoreCase)))
        {
            if (Read(entry, Math.Min(largestFile, left)) is not { } content)
            {
                return false;
            }

            left -= content.Length;
            found[$"{prefix}/{entry.FullName}"] = content;
            any = true;
        }

        return any;
    }

    /// <summary>What the entry holds, or null when that is more than <paramref name="largest"/> bytes, whatever the zip says of it.</summary>
    public static byte[]? Read(ZipArchiveEntry entry, long largest)
    {
        using var content = entry.Open();
        using var bytes = new MemoryStream();
        var buffer = new byte[1 << 16];
        int read;
        while ((read = content.Read(buffer, 0, buffer.Length)) > 0)
        {
            if (bytes.Length + read > largest)
            {
                return null;
            }

            bytes.Write(buffer, 0, read);
        }

        return bytes.ToArray();
    }
}
