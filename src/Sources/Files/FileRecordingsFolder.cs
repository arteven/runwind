using Microsoft.Extensions.Logging;
using Runwind.Core.Recording;

namespace Runwind.Sources.Files;

/// <summary>The recordings folder on disk: made when it is missing, and checked by writing a file into it and deleting that.</summary>
public sealed class FileRecordingsFolder(ILogger<FileRecordingsFolder> logger) : IRecordingsFolder
{
    private const string ProbeName = ".runwind-write-check";

    public async Task<FolderCheck> EnsureWritableAsync(string folder, CancellationToken cancellationToken)
    {
        try
        {
            // The videos are the user's to move and share, so the folder gets the system's usual permissions.
            Directory.CreateDirectory(folder);
            var probe = Path.Combine(folder, ProbeName);
            await File.WriteAllBytesAsync(probe, [], cancellationToken);
            File.Delete(probe);
            logger.LogDebug("The recordings folder {Folder} can be written to", folder);
            return new FolderCheck.Writable();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            logger.LogWarning(ex, "The recordings folder {Folder} can't be written to", folder);
            return new FolderCheck.Unwritable();
        }
    }

    public async Task WriteFileAsync(string folder, string fileName, byte[] contents, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(folder);
        // Written beside its name and moved in whole, so a crash never leaves half a file where a reader looks.
        var path = Path.Combine(folder, fileName);
        var temporary = path + ".tmp";
        await File.WriteAllBytesAsync(temporary, contents, cancellationToken);
        File.Move(temporary, path, overwrite: true);
        logger.LogDebug("Wrote {File} in the recordings folder", fileName);
    }

    public Task DeleteFileAsync(string folder, string fileName, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        File.Delete(Path.Combine(folder, fileName));
        logger.LogDebug("Deleted {File} from the recordings folder", fileName);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<string>> ListFilesAsync(string folder, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        IReadOnlyList<string> names = Directory.Exists(folder)
            ? [.. Directory.EnumerateFiles(folder).Select(path => Path.GetFileName(path)).Order(StringComparer.Ordinal)]
            : [];
        return Task.FromResult(names);
    }

    public async Task<byte[]?> ReadFileAsync(string folder, string fileName, CancellationToken cancellationToken)
    {
        try
        {
            return await File.ReadAllBytesAsync(Path.Combine(folder, fileName), cancellationToken);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "{File} in the recordings folder could not be read", fileName);
            return null;
        }
    }

    public Task MoveFileAsync(string folder, string fileName, string newFileName, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        File.Move(Path.Combine(folder, fileName), Path.Combine(folder, newFileName), overwrite: true);
        logger.LogDebug("Renamed {File} to {NewFile} in the recordings folder", fileName, newFileName);
        return Task.CompletedTask;
    }
}
