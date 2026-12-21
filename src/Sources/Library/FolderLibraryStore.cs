using System.IO.Compression;
using Microsoft.Extensions.Logging;
using Runwind.Core.Footage;
using Runwind.Core.Library;
using Runwind.Core.Logs;
using Runwind.Core.Runs;

namespace Runwind.Sources.Library;

/// <summary>
/// The Library as folders on disk (ADR 0001): one folder per Run, named by its ULID, holding
/// <c>run.json</c>, its raw files gzipped (<c>rio.json.gz</c>, the Raider.IO snapshot, is one) and, once attached, the gzipped
/// responses of its Log in <c>log/&lt;report&gt;-&lt;fight&gt;/</c>. Every file is written to a
/// temporary file and renamed into place, <c>run.json</c> last, so a crash leaves either a whole
/// Run or a folder the scan ignores.
/// </summary>
/// <remarks>
/// A recorded Run's video is not in its folder but in the recordings folder, which the user may move: it is read each time
/// from <c>recordingsFolder</c>. The store only ever deletes a video, with its Run, and only by a plain file name in that folder.
/// </remarks>
public sealed class FolderLibraryStore(string libraryDirectory, Func<string> recordingsFolder, RunFileCodec codec, ILogger<FolderLibraryStore> logger) : ILibraryStore
{
    public const string RunFileName = "run.json";

    /// <summary>What a raw file's name gets on disk: raw files are kept gzipped.</summary>
    public const string RawFileSuffix = ".gz";

    /// <summary>The folder of a Run that holds its Logs, one folder per report and fight.</summary>
    public const string LogFolderName = "log";

    /// <summary>What a Run's folder is renamed to before it is deleted, so that what a cut-short removal leaves isn't taken for a Run.</summary>
    public const string RemovedSuffix = ".removed";

    // What a Log folder is renamed to while a new copy takes its place.
    private const string ReplacedSuffix = ".old";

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
            if (name.EndsWith(RemovedSuffix, StringComparison.Ordinal) && RunId.TryParse(name[..^RemovedSuffix.Length], out _))
            {
                logger.LogInformation("Deleting {Folder}, left by a removal that was cut short", name);
                await DeleteRemovedAsync(folder, cancellationToken);
                continue;
            }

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

    public Task AddAsync(RunRecord run, IReadOnlyList<RawFile> files, CancellationToken cancellationToken) => AddAsync(run, files, [], cancellationToken);

    public async Task AddAsync(RunRecord run, IReadOnlyList<RawFile> files, IReadOnlyList<LogFile> logFiles, CancellationToken cancellationToken)
    {
        CheckNames(files);
        if (logFiles.Count > 0 && run.Log is null)
        {
            throw new ArgumentException("The Run names no Log for these Log files.", nameof(run));
        }

        var folder = FolderOf(run.Id);
        if (Directory.Exists(folder))
        {
            throw new IOException($"The Library already has a folder for {run.Id}.");
        }

        Directory.CreateDirectory(folder);
        try
        {
            foreach (var file in files)
            {
                await WriteAtomicallyAsync(PathOf(run.Id, file.Name), Gzip(file.Body), cancellationToken);
            }

            if (run.Log is { } log && logFiles.Count > 0)
            {
                var logFolder = Path.Combine(folder, LogFolderName, LogRegistry.FolderName(log));
                Directory.CreateDirectory(logFolder);
                foreach (var file in logFiles)
                {
                    await WriteAtomicallyAsync(Path.Combine(logFolder, file.Name + LogRegistry.FileExtension(log) + RawFileSuffix), Gzip(file.Body), cancellationToken);
                }
            }

            // Last, so that a folder without it is not a Run.
            await WriteAtomicallyAsync(Path.Combine(folder, RunFileName), codec.Encode(run), cancellationToken);
        }
        catch
        {
            // A half-written Run is not kept: the folder goes, and the failure goes on to the caller.
            TryDelete(folder);
            throw;
        }

        logger.LogInformation("Kept Run {RunId} ({Origin}) in the Library with {FileCount} raw files and {LogFileCount} Log files", run.Id, run.Origin, files.Count, logFiles.Count);
    }

    public async Task SaveAsync(RunRecord run, CancellationToken cancellationToken)
    {
        var folder = FolderOf(run.Id);
        if (!Directory.Exists(folder))
        {
            throw new DirectoryNotFoundException($"The Library has no folder for {run.Id}.");
        }

        await WriteAtomicallyAsync(Path.Combine(folder, RunFileName), codec.Encode(run), cancellationToken);
        logger.LogDebug("Saved Run {RunId}", run.Id);
    }

    public async Task ReplaceFilesAsync(RunRecord run, IReadOnlyList<RawFile> files, CancellationToken cancellationToken)
    {
        CheckNames(files);
        var folder = FolderOf(run.Id);
        if (!Directory.Exists(folder))
        {
            throw new DirectoryNotFoundException($"The Library has no folder for {run.Id}.");
        }

        // What each file was, to put back: null for a file the Run didn't have.
        var before = new List<(RawFile File, byte[]? Compressed)>();
        foreach (var file in files)
        {
            var path = PathOf(run.Id, file.Name);
            before.Add((file, File.Exists(path) ? await File.ReadAllBytesAsync(path, cancellationToken) : null));
        }

        // Each new file takes the old one's place in one rename, then the Run is rewritten. A crash between the two
        // leaves a whole Run that lists less Footage than its raw files do, which the next refresh adds.
        var written = 0;
        try
        {
            foreach (var file in files)
            {
                await WriteAtomicallyAsync(PathOf(run.Id, file.Name), Gzip(file.Body), cancellationToken);
                written++;
            }

            await WriteAtomicallyAsync(Path.Combine(folder, RunFileName), codec.Encode(run), cancellationToken);
        }
        catch
        {
            foreach (var (file, compressed) in before.Take(written))
            {
                await PutBackAsync(run.Id, file.Name, compressed);
            }

            throw;
        }

        logger.LogInformation("Kept new copies of {FileCount} raw files of Run {RunId}", files.Count, run.Id);
    }

    private async Task PutBackAsync(RunId id, string name, byte[]? compressed)
    {
        var path = PathOf(id, name);
        try
        {
            if (compressed is null)
            {
                File.Delete(path);
            }
            else
            {
                await WriteAtomicallyAsync(path, compressed, CancellationToken.None);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogError(ex, "Could not put back the raw file {File} of Run {RunId} after a replacement failed", name, id);
        }
    }

    public async Task<byte[]> ReadFileAsync(RunId id, string name, CancellationToken cancellationToken)
    {
        RawFile.CheckName(name);
        return await ReadGzipAsync(PathOf(id, name), cancellationToken);
    }

    // A raw file is kept gzipped, under its own name and ".gz".
    private string PathOf(RunId id, string name) => Path.Combine(FolderOf(id), name + RawFileSuffix);

    private static void CheckNames(IReadOnlyList<RawFile> files)
    {
        var duplicate = files.GroupBy(file => file.Name, StringComparer.Ordinal).FirstOrDefault(group => group.Count() > 1);
        if (duplicate is not null)
        {
            throw new ArgumentException($"Two raw files are named '{duplicate.Key}'.", nameof(files));
        }
    }

    private static async Task<byte[]> ReadGzipAsync(string path, CancellationToken cancellationToken)
    {
        var compressed = await File.ReadAllBytesAsync(path, cancellationToken);
        await using var input = new GZipStream(new MemoryStream(compressed), CompressionMode.Decompress);
        using var output = new MemoryStream();
        await input.CopyToAsync(output, cancellationToken);
        return output.ToArray();
    }

    public async Task AttachLogAsync(RunRecord run, IReadOnlyList<LogFile> files, CancellationToken cancellationToken)
    {
        if (run.Log is not { } log)
        {
            throw new ArgumentException("The Run names no Log.", nameof(run));
        }

        if (!Directory.Exists(FolderOf(run.Id)))
        {
            throw new DirectoryNotFoundException($"The Library has no folder for {run.Id}.");
        }

        var logsFolder = Path.Combine(FolderOf(run.Id), LogFolderName);
        var target = Path.Combine(logsFolder, LogRegistry.FolderName(log));
        var staging = target + ".tmp";
        var replaced = target + ReplacedSuffix;
        var movedAside = false;
        var moved = false;
        try
        {
            // The files go into a staging folder that is renamed into place whole, and the Run is
            // rewritten last. A copy already in place is set aside, not deleted, until the new one is in and the
            // Run names it: a failure at any point puts it back, so the Run always has a Log that reads.
            if (Directory.Exists(staging))
            {
                Directory.Delete(staging, recursive: true);
            }

            Directory.CreateDirectory(staging);
            foreach (var file in files)
            {
                await WriteAtomicallyAsync(Path.Combine(staging, file.Name + LogRegistry.FileExtension(log) + RawFileSuffix), Gzip(file.Body), cancellationToken);
            }

            if (Directory.Exists(replaced))
            {
                // Left by a replacement that was cut short. If the copy in place is there, it is the Run's and this one
                // is stale. If it is not, this one is the Run's Log and goes back.
                if (Directory.Exists(target))
                {
                    Directory.Delete(replaced, recursive: true);
                }
                else
                {
                    Directory.Move(replaced, target);
                }
            }

            if (Directory.Exists(target))
            {
                Directory.Move(target, replaced);
                movedAside = true;
            }

            Directory.Move(staging, target);
            moved = true;
            await WriteAtomicallyAsync(Path.Combine(FolderOf(run.Id), RunFileName), codec.Encode(run), cancellationToken);
        }
        catch
        {
            // After the move there is no staging folder any more, only the Log folder it became.
            TryDelete(moved ? target : staging);
            if (movedAside)
            {
                try
                {
                    Directory.Move(replaced, target);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    logger.LogError(ex, "Could not put back the Log of Run {RunId} after a replacement failed", run.Id);
                }
            }

            throw;
        }

        // The Run names the new copy now. What it replaced, and the folder of any other Log it had, are no longer its own.
        TryDelete(replaced);
        foreach (var other in Directory.EnumerateDirectories(logsFolder).Where(folder => !string.Equals(folder, target, StringComparison.Ordinal)))
        {
            TryDelete(other);
        }

        logger.LogInformation("Kept the Log of Run {RunId} ({Log}): {FileCount} responses", run.Id, log, files.Count);
    }

    public async Task<IReadOnlyList<LogFile>> ReadLogAsync(RunRecord run, CancellationToken cancellationToken)
    {
        if (run.Log is not { } log)
        {
            throw new ArgumentException("The Run names no Log.", nameof(run));
        }

        var folder = Path.Combine(FolderOf(run.Id), LogFolderName, LogRegistry.FolderName(log));
        var replaced = folder + ReplacedSuffix;
        if (!Directory.Exists(folder) && Directory.Exists(replaced))
        {
            // A replacement was cut short after it set the Run's copy aside and before the new one was in.
            Directory.Move(replaced, folder);
            logger.LogWarning("Put back the Log of Run {RunId}, which a replacement that was cut short had set aside", run.Id);
        }

        if (!Directory.Exists(folder))
        {
            throw new DirectoryNotFoundException($"The Library has no Log folder for {run.Id}.");
        }

        var files = new List<LogFile>();
        var suffix = LogRegistry.FileExtension(log) + RawFileSuffix;
        foreach (var path in Directory.EnumerateFiles(folder, "*" + suffix).Order(StringComparer.Ordinal))
        {
            files.Add(new LogFile(Path.GetFileName(path)[..^suffix.Length], await ReadGzipAsync(path, cancellationToken)));
        }

        logger.LogDebug("Read the Log of Run {RunId}: {FileCount} responses", run.Id, files.Count);
        return files;
    }

    public Task RemoveAsync(RunId id, CancellationToken cancellationToken) => Task.Run(() => RemoveFolderAsync(id, cancellationToken), cancellationToken);

    private async Task RemoveFolderAsync(RunId id, CancellationToken cancellationToken)
    {
        var folder = FolderOf(id);
        if (!Directory.Exists(folder))
        {
            logger.LogDebug("No folder of Run {RunId} to delete", id);
            return;
        }

        // Renamed first, which is whole or nothing: from then on the Run is gone, and a delete that stops half way
        // leaves no broken Run behind. The next scan finishes it.
        var removed = folder + RemovedSuffix;
        if (Directory.Exists(removed))
        {
            Directory.Delete(removed, recursive: true);
        }

        Directory.Move(folder, removed);
        if (await DeleteRemovedAsync(removed, cancellationToken))
        {
            logger.LogInformation("Deleted the folder of Run {RunId}", id);
        }
    }

    // Deletes the Recording of a Run that is no longer one, then what is left of its folder. The Recording goes first, and
    // the folder is kept while it can't: its run file is what says which video to delete, so the next scan tries again.
    private async Task<bool> DeleteRemovedAsync(string removedFolder, CancellationToken cancellationToken)
    {
        foreach (var file in await RecordingFilesOfAsync(removedFolder, cancellationToken))
        {
            if (!TryDeleteRecording(file))
            {
                return false;
            }
        }

        return TryDelete(removedFolder);
    }

    private async Task<IReadOnlyList<string>> RecordingFilesOfAsync(string folder, CancellationToken cancellationToken)
    {
        try
        {
            var bytes = await File.ReadAllBytesAsync(Path.Combine(folder, RunFileName), cancellationToken);
            if (codec.Decode(bytes) is RunFileRead.Read read)
            {
                return [.. read.Run.RecordingFiles];
            }

            // A run file that can't be read names no video: the Recording, if it has one, stays in the recordings folder.
            logger.LogWarning("The run file in {Folder} can't be read, so its Recording, if it has one, is not deleted", Path.GetFileName(folder));
            return [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Without its run file there is no telling which video it had.
            logger.LogDebug(ex, "No run file in {Folder} to name a Recording", Path.GetFileName(folder));
            return [];
        }
    }

    private bool TryDeleteRecording(string fileName)
    {
        if (!FootageLocator.Local.IsPlainFileName(fileName))
        {
            logger.LogWarning("Not deleting a Recording named {FileName}: it isn't a plain file name", fileName);
            return true;
        }

        try
        {
            // Nothing happens when it is not there: the user may have deleted it, or moved the folder.
            File.Delete(Path.Combine(recordingsFolder(), fileName));
            logger.LogInformation("Deleted the Recording {FileName}", fileName);
            return true;
        }
        catch (DirectoryNotFoundException)
        {
            // The recordings folder is not there: neither is the video.
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Could not delete the Recording {FileName}", fileName);
            return false;
        }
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

    private bool TryDelete(string folder)
    {
        try
        {
            Directory.Delete(folder, recursive: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Could not clean up the folder {Folder}", Path.GetFileName(folder));
            return false;
        }
    }
}
