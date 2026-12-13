using System.IO.Compression;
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
    private const string Repository = "curseforge-mirror/omnicd";

    // The zip is under a megabyte and the list file well under a few; anything far past that is no addon.
    private const long LargestZip = 16 << 20;
    private const long LargestFile = 8 << 20;

    private readonly GitHubReleases _github = new(httpClient, timeProvider, userAgent, logger);

    public GameDataSourceId Id => GameDataSourceId.OmniCd;

    public async Task<GameDataRelease> FetchReleaseAsync(CancellationToken cancellationToken)
    {
        var answer = await _github.LatestAsync(Repository, cancellationToken).ConfigureAwait(false);
        return answer.Body is { } body ? new GameDataRelease.Fetched(body) : new GameDataRelease.Unavailable(answer.Failure);
    }

    public async Task<GameDataDownload> DownloadAsync(
        string version,
        IReadOnlyList<GameDataFileRequest> files,
        IProgress<double> progress,
        CancellationToken cancellationToken)
    {
        var path = $"{Repository}/releases/latest/download/{OmniCdGameDataReader.AssetName(version)}";
        var answer = await _github.ZipAsync(path, files.Sum(file => file.TypicalBytes), LargestZip, progress, cancellationToken).ConfigureAwait(false);
        if (answer.Body is not { } zip)
        {
            return new GameDataDownload.Unavailable(answer.Failure);
        }

        try
        {
            return Extract(zip, files) is { } extracted
                ? new GameDataDownload.Downloaded(extracted)
                : new GameDataDownload.Unavailable("the zip holds no spell list");
        }
        catch (InvalidDataException ex)
        {
            _github.Damaged(ex, path);
            return new GameDataDownload.Unavailable("the zip is damaged");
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

            if (ZipEntries.Read(entry, LargestFile) is not { } content)
            {
                return null;
            }

            found[file.Name] = content;
        }

        return new BytesGameDataFiles(found);
    }
}
