using System.IO.Compression;
using Microsoft.Extensions.Logging;
using Runwind.Core.Library;
using Runwind.Core.Runs;

namespace Runwind.Sources.Library;

/// <summary>
/// The Library as folders on disk (ADR 0001): one folder per Run, named by its ULID, holding
/// <c>run.json</c> and the gzipped Raider.IO snapshot <c>rio.json.gz</c>. Every file is written to a
/// temporary file and renamed into place, <c>run.json</c> last, so a crash leaves either a whole
/// Run or a folder the scan ignores.
/// </summary>
public sealed class FolderLibraryStore(string libraryDirectory, RunFileCodec codec, ILogger<FolderLibraryStore> logger) : ILibraryStore
{
    public const string RunFileName = "run.json";
    public const string SnapshotFileName = "rio.json.gz";

    public async Task<IReadOnlyList<RunRecord>> ScanAsync(CancellationToken cancellationToken)
    {
        if (!Directory.Exists(libraryDirectory))
        {
            logger.LogDebug("No Library folder yet");
            return [];
        }

        var runs = new List<RunRecord>();
        foreach (var folder in Directory.EnumerateDirectories(libraryDirectory))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var name = Path.GetFileName(folder);
            if (!RunId.TryParse(name, out var folderId))
            {
                logger.LogDebug("Skipping {Folder}: not named by a Run id", name);
                continue;
            }

            var run = await ReadRunAsync(folder, folderId, cancellationToken);
            if (run is not null)
            {
                runs.Add(run);
            }
        }

        return runs;
    }

    public async Task AddAsync(RunRecord run, byte[] raiderIoSnapshot, CancellationToken cancellationToken)
    {
        var folder = FolderOf(run.Id);
        if (Directory.Exists(folder))
        {
            throw new IOException($"The Library already has a folder for {run.Id}.");
        }

        Directory.CreateDirectory(folder);
        try
        {
            await WriteAtomicallyAsync(Path.Combine(folder, SnapshotFileName), Gzip(raiderIoSnapshot), cancellationToken);
            await WriteAtomicallyAsync(Path.Combine(folder, RunFileName), codec.Encode(run), cancellationToken);
        }
        catch
        {
            // A half-written Run is not kept: the folder goes, and the failure goes on to the caller.
            TryDelete(folder);
            throw;
        }

        logger.LogInformation("Kept Run {RunId} ({Origin}) in the Library", run.Id, run.Origin);
    }

    public async Task<byte[]> ReadSnapshotAsync(RunId id, CancellationToken cancellationToken)
    {
        var compressed = await File.ReadAllBytesAsync(Path.Combine(FolderOf(id), SnapshotFileName), cancellationToken);
        await using var input = new GZipStream(new MemoryStream(compressed), CompressionMode.Decompress);
        using var output = new MemoryStream();
        await input.CopyToAsync(output, cancellationToken);
        return output.ToArray();
    }

    private string FolderOf(RunId id) => Path.Combine(libraryDirectory, id.Value);

    private async Task<RunRecord?> ReadRunAsync(string folder, RunId folderId, CancellationToken cancellationToken)
    {
        var path = Path.Combine(folder, RunFileName);
        byte[] bytes;
        try
        {
            bytes = await File.ReadAllBytesAsync(path, cancellationToken);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Skipping Run folder {RunId}: its {File} can't be read", folderId, RunFileName);
            return null;
        }

        switch (codec.Decode(bytes))
        {
            case RunFileRead.Read read when read.Run.Id != folderId:
                logger.LogWarning("Skipping Run folder {RunId}: its {File} says it is {FileRunId}", folderId, RunFileName, read.Run.Id);
                return null;

            case RunFileRead.Read read:
                if (read.Upgraded)
                {
                    await KeepUpgradedAsync(path, read, cancellationToken);
                }

                return read.Run;

            case RunFileRead.TooNew tooNew:
                logger.LogWarning("Skipping Run folder {RunId}: its {File} is schema version {Version}, from a newer Runwind", folderId, RunFileName, tooNew.Version);
                return null;

            case RunFileRead.Unreadable unreadable:
                logger.LogWarning("Skipping Run folder {RunId}: its {File} is unreadable: {Reason}", folderId, RunFileName, unreadable.Reason);
                return null;

            default:
                throw new InvalidOperationException("Unhandled run file read");
        }
    }

    // An older file is rewritten in the current schema, so it is upgraded once, not on every start.
    // If that fails the Run still opens from the upgraded copy in memory.
    private async Task KeepUpgradedAsync(string path, RunFileRead.Read read, CancellationToken cancellationToken)
    {
        try
        {
            await WriteAtomicallyAsync(path, codec.Encode(read.Run), cancellationToken);
            logger.LogInformation("Upgraded Run {RunId} from schema version {FromVersion}", read.Run.Id, read.FromVersion);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Could not write the upgraded {File} of Run {RunId}", RunFileName, read.Run.Id);
        }
    }

    private static async Task WriteAtomicallyAsync(string path, byte[] content, CancellationToken cancellationToken)
    {
        var temporary = path + ".tmp";
        await File.WriteAllBytesAsync(temporary, content, cancellationToken);
        File.Move(temporary, path, overwrite: true);
    }

    private static byte[] Gzip(byte[] content)
    {
        using var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            gzip.Write(content);
        }

        return output.ToArray();
    }

    private void TryDelete(string folder)
    {
        try
        {
            Directory.Delete(folder, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Could not clean up the half-written Run folder {Folder}", Path.GetFileName(folder));
        }
    }
}
