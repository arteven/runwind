using System.IO.Compression;
using System.Text;
using Microsoft.Extensions.Logging;
using Runwind.Core.GameData;
using Runwind.Core.GameData.BossMods;

namespace Runwind.Sources.GameData;

/// <summary>
/// The BigWigs and LittleWigs addons from their GitHub releases: which releases are the latest, and every Lua file of
/// their zips, each under its addon's name. No key is needed. The addons are all rights reserved, so they are read on this
/// machine and never shipped; the files are held in memory only while they are read.
/// </summary>
public sealed class HttpBossModGameDataSource(
    HttpClient httpClient,
    TimeProvider timeProvider,
    string userAgent,
    ILogger<HttpBossModGameDataSource> logger) : IGameDataSource
{
    private const string Owner = "BigWigsMods";

    // The zips are a few megabytes and their Lua well under twenty; anything far past that is no addon.
    private const long LargestZip = 32 << 20;
    private const long LargestFile = 8 << 20;
    private const long LargestOfAll = 128 << 20;

    private readonly GitHubReleases _github = new(httpClient, timeProvider, userAgent, logger);

    public GameDataSourceId Id => GameDataSourceId.BossMods;

    /// <summary>The two repositories' answers, BigWigs' and LittleWigs', as one list.</summary>
    public async Task<GameDataRelease> FetchReleaseAsync(CancellationToken cancellationToken)
    {
        var releases = new List<string>();
        foreach (var addon in (string[])[BossModGameDataReader.BigWigs, BossModGameDataReader.LittleWigs])
        {
            var answer = await _github.LatestAsync($"{Owner}/{addon}", cancellationToken).ConfigureAwait(false);
            if (answer.Body is not { } body)
            {
                return new GameDataRelease.Unavailable(answer.Failure);
            }

            releases.Add(Encoding.UTF8.GetString(body));
        }

        return new GameDataRelease.Fetched(Encoding.UTF8.GetBytes($"[{string.Join(',', releases)}]"));
    }

    public async Task<GameDataDownload> DownloadAsync(
        string version,
        IReadOnlyList<GameDataFileRequest> files,
        IProgress<double> progress,
        CancellationToken cancellationToken)
    {
        var found = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        var whole = Math.Max(files.Sum(file => file.TypicalBytes), 1);
        var done = 0L;
        var left = LargestOfAll;
        foreach (var asset in BossModGameDataReader.AssetsOf(version))
        {
            if (files.FirstOrDefault(file => file.Name == asset.Addon) is not { } request)
            {
                continue;
            }

            var path = $"{Owner}/{asset.Addon}/releases/download/v{asset.Version}/{asset.FileName}";
            var before = done;
            var share = new Share(fraction => progress.Report((before + (fraction * request.TypicalBytes)) / whole));
            var answer = await _github.ZipAsync(path, request.TypicalBytes, LargestZip, share, cancellationToken).ConfigureAwait(false);
            if (answer.Body is not { } zip)
            {
                return new GameDataDownload.Unavailable(answer.Failure);
            }

            try
            {
                if (!Extract(zip, asset.Addon, found, ref left))
                {
                    return new GameDataDownload.Unavailable($"the {asset.Addon} zip holds no Lua files that can be read");
                }
            }
            catch (InvalidDataException ex)
            {
                _github.Damaged(ex, path);
                return new GameDataDownload.Unavailable("the zip is damaged");
            }

            done += request.TypicalBytes;
        }

        return new GameDataDownload.Downloaded(new BytesGameDataFiles(found));
    }

    // Every Lua file of the zip, whatever its folder. False when there is none, or they are more than an addon holds.
    private static bool Extract(byte[] zip, string addon, Dictionary<string, byte[]> found, ref long left)
    {
        using var archive = new ZipArchive(new MemoryStream(zip, writable: false), ZipArchiveMode.Read);
        var any = false;
        foreach (var entry in archive.Entries.Where(entry => entry.FullName.EndsWith(".lua", StringComparison.OrdinalIgnoreCase)))
        {
            if (ZipEntries.Read(entry, Math.Min(LargestFile, left)) is not { } content)
            {
                return false;
            }

            left -= content.Length;
            found[$"{addon}/{entry.FullName}"] = content;
            any = true;
        }

        return any;
    }

    private sealed class Share(Action<double> tell) : IProgress<double>
    {
        public void Report(double value) => tell(value);
    }
}
