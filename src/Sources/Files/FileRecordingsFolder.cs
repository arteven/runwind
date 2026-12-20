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
}
