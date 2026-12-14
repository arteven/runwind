using Microsoft.Extensions.Logging;
using Runwind.Core.GameData;
using Runwind.Core.GameData.Mdt;

namespace Runwind.Sources.GameData;

/// <summary>
/// The Mythic Dungeon Tools (MDT) addon from its GitHub releases: which release is the latest, and every Lua file of its
/// zip. No key is needed. MDT is GPL-2.0; it is read on this machine and never shipped, and the files are held in memory
/// only while they are read.
/// </summary>
public sealed class HttpMdtGameDataSource(
    HttpClient httpClient,
    TimeProvider timeProvider,
    string userAgent,
    ILogger<HttpMdtGameDataSource> logger) : IGameDataSource
{
    private const string Repository = "Nnoggie/MythicDungeonTools";

    // The zip is some 15 MB with about 2 MB of Lua; anything far past that is no addon.
    private const long LargestZip = 64 << 20;
    private const long LargestFile = 8 << 20;
    private const long LargestOfAll = 128 << 20;

    private readonly GitHubReleases _github = new(httpClient, timeProvider, userAgent, logger);

    public GameDataSourceId Id => GameDataSourceId.Mdt;

    public async Task<GameDataRelease> FetchReleaseAsync(CancellationToken cancellationToken)
    {
        var answer = await _github.LatestAsync(Repository, cancellationToken).ConfigureAwait(false);
        return answer.Body is { } body
            ? new GameDataRelease.Fetched(body)
            : new GameDataRelease.Unavailable(answer.Failure);
    }

    public async Task<GameDataDownload> DownloadAsync(
        string version,
        IReadOnlyList<GameDataFileRequest> files,
        IProgress<double> progress,
        CancellationToken cancellationToken)
    {
        var path = $"{Repository}/releases/download/{version}/{MdtGameDataReader.FileNameOf(version)}";
        var typical = files.Sum(file => file.TypicalBytes);
        var answer = await _github.ZipAsync(path, typical, LargestZip, progress, cancellationToken).ConfigureAwait(false);
        if (answer.Body is not { } zip)
        {
            return new GameDataDownload.Unavailable(answer.Failure);
        }

        var found = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        var left = LargestOfAll;
        try
        {
            if (!ZipEntries.TakeLua(zip, MdtGameDataReader.Addon, found, LargestFile, ref left))
            {
                return new GameDataDownload.Unavailable("the zip holds no Lua files that can be read");
            }
        }
        catch (InvalidDataException ex)
        {
            _github.Damaged(ex, path);
            return new GameDataDownload.Unavailable("the zip is damaged");
        }

        return new GameDataDownload.Downloaded(new BytesGameDataFiles(found));
    }
}
