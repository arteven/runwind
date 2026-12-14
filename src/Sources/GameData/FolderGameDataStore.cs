using System.IO.Compression;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Runwind.Core.GameData;

namespace Runwind.Sources.GameData;

/// <summary>
/// The game-data cache on disk: a folder per source holding its gzipped copy and a manifest that says which
/// one it is. A new copy is written beside the old one and takes over when the manifest names it, so what is
/// there is always whole; then the old one is deleted. It is a cache: anything unreadable counts as no copy.
/// The spell icons are one flat folder beside the sources', which no update of theirs touches.
/// </summary>
public sealed class FolderGameDataStore(string directory, ILogger<FolderGameDataStore> logger) : IGameDataStore
{
    private const string Manifest = "manifest.json";
    private const string CopyPattern = "copy-*.gz";
    private const string TemporaryPattern = "*.tmp";
    private const string IconFolder = "icons";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public async Task<GameDataCopy?> LoadAsync(GameDataSourceId source, CancellationToken cancellationToken)
    {
        var folder = FolderOf(source);
        try
        {
            if (!File.Exists(Path.Combine(folder, Manifest)) || await ReadManifestAsync(folder, cancellationToken).ConfigureAwait(false) is not { } manifest)
            {
                return null;
            }

            var content = await Task.Run(
                async () =>
                {
                    using var input = new GZipStream(File.OpenRead(Path.Combine(folder, manifest.Content)), CompressionMode.Decompress);
                    using var output = new MemoryStream();
                    await input.CopyToAsync(output, cancellationToken).ConfigureAwait(false);
                    return output.ToArray();
                },
                cancellationToken).ConfigureAwait(false);
            return new GameDataCopy(new GameDataCopyInfo(manifest.Version, manifest.Format, manifest.DownloadedAt, manifest.CheckedAt), content);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            logger.LogWarning(ex, "The cached {Source} game data in {Directory} can't be read", source, folder);
            return null;
        }
    }

    public async Task SaveAsync(GameDataSourceId source, GameDataCopy copy, CancellationToken cancellationToken)
    {
        var folder = FolderOf(source);
        Directory.CreateDirectory(folder);
        // A version is whatever its source calls it, "430.1 / v12.1.31" among them: only its letters, digits and dots name a file.
        var version = string.Concat(copy.Info.Version.Select(c => char.IsAsciiLetterOrDigit(c) || c == '.' ? c : '-'));
        var name = $"copy-{version}-{copy.Info.Format}.gz";
        await Task.Run(
            async () =>
            {
                var temporary = Path.Combine(folder, name + ".tmp");
                try
                {
                    await using (var output = new GZipStream(File.Create(temporary), CompressionLevel.Fastest))
                    {
                        await output.WriteAsync(copy.Content, cancellationToken).ConfigureAwait(false);
                    }

                    File.Move(temporary, Path.Combine(folder, name), overwrite: true);
                }
                finally
                {
                    Delete(temporary);
                }
            },
            cancellationToken).ConfigureAwait(false);
        await WriteManifestAsync(folder, Of(copy.Info, name), cancellationToken).ConfigureAwait(false);

        // Only the latest good copy is kept, and nothing of a save that was cut off.
        var old = Directory.EnumerateFiles(folder, CopyPattern).Where(file => Path.GetFileName(file) != name);
        foreach (var file in old.Concat(Directory.EnumerateFiles(folder, TemporaryPattern)).ToList())
        {
            Delete(file);
        }
    }

    public async Task MarkCheckedAsync(GameDataSourceId source, GameDataCopyInfo info, CancellationToken cancellationToken)
    {
        var folder = FolderOf(source);
        try
        {
            if (await ReadManifestAsync(folder, cancellationToken).ConfigureAwait(false) is { } manifest)
            {
                await WriteManifestAsync(folder, Of(info, manifest.Content), cancellationToken).ConfigureAwait(false);
            }
        }
        catch (JsonException ex)
        {
            // A damaged cache is no copy at the next start, which then downloads one again.
            logger.LogWarning(ex, "The cached {Source} game data in {Directory} can't be read", source, folder);
        }
    }

    public async Task<byte[]?> LoadIconAsync(IconName name, CancellationToken cancellationToken)
    {
        var path = IconPath(name);
        try
        {
            return File.Exists(path) ? await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "The cached icon {File} can't be read", path);
            return null;
        }
    }

    public async Task SaveIconAsync(IconName name, byte[] body, CancellationToken cancellationToken)
    {
        var path = IconPath(name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + ".tmp";
        try
        {
            await File.WriteAllBytesAsync(temporary, body, cancellationToken).ConfigureAwait(false);
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            Delete(temporary);
        }
    }

    private string IconPath(IconName name) => Path.Combine(directory, IconFolder, name.FileName);

    // Nothing to delete is fine, and one that stays is only in the way of the disk.
    private void Delete(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "The old game-data file {File} could not be deleted", file);
        }
    }

    private string FolderOf(GameDataSourceId source) => Path.Combine(directory, source.Key);

    private static CopyManifest Of(GameDataCopyInfo info, string content) =>
        new(info.Version, info.Format, content, info.DownloadedAt, info.CheckedAt);

    private static async Task<CopyManifest?> ReadManifestAsync(string folder, CancellationToken cancellationToken)
    {
        var manifest = JsonSerializer.Deserialize<CopyManifest>(
            await File.ReadAllBytesAsync(Path.Combine(folder, Manifest), cancellationToken).ConfigureAwait(false), Json);

        // A name that is not a plain file name would point out of the cache.
        return manifest is { Version: not null, Content: not null } && manifest.Content == Path.GetFileName(manifest.Content) ? manifest : null;
    }

    private static async Task WriteManifestAsync(string folder, CopyManifest manifest, CancellationToken cancellationToken)
    {
        var path = Path.Combine(folder, Manifest);
        await File.WriteAllBytesAsync(path + ".tmp", JsonSerializer.SerializeToUtf8Bytes(manifest, Json), cancellationToken).ConfigureAwait(false);
        File.Move(path + ".tmp", path, overwrite: true);
    }

    private sealed record CopyManifest(string Version, int Format, string Content, DateTimeOffset DownloadedAt, DateTimeOffset CheckedAt);
}
