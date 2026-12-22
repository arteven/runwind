using System.Runtime.CompilerServices;
using System.Text;
using Microsoft.Extensions.Logging;
using Runwind.Core.CombatLog;
using Runwind.Core.Recording;

namespace Runwind.Recorder;

/// <summary>
/// Follows the game's combat log on disk by polling: the newest <c>WoWCombatLog*</c> file of a folder, a complete line at a
/// time. The game holds the file open for writing, so it is read with sharing allowed.
/// </summary>
/// <remarks>
/// A file that exists when following begins is followed from its end; the lines of the key it holds are given first, but only
/// those that start, end or leave a key, which is all a backlog is read for. A file that appears later is read from its start.
/// </remarks>
public sealed class FileLogTail(TimeProvider time, ILogger<FileLogTail> logger, TimeSpan? pollInterval = null) : ILogTail
{
    /// <summary>The pattern of the game's log file names.</summary>
    public const string FilePattern = "WoWCombatLog*";

    private const int ChunkBytes = 1 << 20;
    private const int HeaderLimit = 4096;
    private static readonly byte[] KeyStart = "CHALLENGE_MODE_START"u8.ToArray();

    // The file whose last failed read has been warned about: a file that stays unreadable is warned about once, not on every poll.
    private string? _warnedUnreadable;

    private readonly TimeSpan _poll = pollInterval ?? TimeSpan.FromMilliseconds(250);

    public async IAsyncEnumerable<LogTailItem> FollowAsync(string logsFolder, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        string? current = null;
        long position = 0;
        var firstLook = true;

        // Files seen and let go of: one that comes back as the newest was not written since, so it is followed from its end like the first look's file, never replayed.
        var letGo = new HashSet<string>(StringComparer.Ordinal);

        while (!cancellationToken.IsCancellationRequested)
        {
            if (current is null)
            {
                var found = Newest(logsFolder);
                var existing = firstLook || (found is not null && letGo.Contains(found));

                // A file there at the first look is read to its end, so what it holds must be known: when it can't be, look again at the next poll.
                long? length = found is null || !existing ? 0 : LengthOf(found);
                if (found is not null && length is { } size)
                {
                    current = found;
                    logger.LogInformation("Following {File}{Where}", found, existing ? " from its end" : " from its start");
                    yield return new LogTailItem.Opened(found, existing);
                    if (existing)
                    {
                        if (await ReadVersionHeaderAsync(found, cancellationToken) is { } header)
                        {
                            yield return new LogTailItem.Header(header);
                        }

                        var from = await FindLastKeyStartAsync(found, size, cancellationToken);
                        position = from < size ? from : await EndOfLastLineAsync(found, size, cancellationToken);
                        while (position < size)
                        {
                            var read = await ReadLinesAsync(found, position, size, cancellationToken);
                            position = read.Position;
                            if (read.Lines.Count == 0)
                            {
                                break;
                            }

                            foreach (var line in read.Lines.Where(IsKeyLine))
                            {
                                yield return line with { Backlog = true };
                            }
                        }

                        yield return new LogTailItem.CaughtUp();
                    }
                    else
                    {
                        position = 0;
                    }
                }

                if (length is not null)
                {
                    firstLook = false;
                }
            }
            else
            {
                // Looked for before the old file is read, so whatever the game wrote to it before starting the new one is read below: looking after the read could miss its last lines.
                var newest = Newest(logsFolder);
                while (true)
                {
                    if (!File.Exists(current))
                    {
                        // Deleted, say by a user clearing old logs: let go of it. A file the game writes next is followed from its start, but one already in the folder is not replayed.
                        logger.LogInformation("{File} is gone", current);
                        letGo.Add(current);
                        foreach (var present in Files(logsFolder))
                        {
                            letGo.Add(present);
                        }

                        current = null;
                        break;
                    }

                    if (LengthOf(current) is not { } length)
                    {
                        break; // can't be told now: not a reason to start over, look again at the next poll
                    }

                    if (length < position)
                    {
                        logger.LogWarning("{File} got shorter, following it from its start", current);
                        position = 0;
                    }

                    if (length <= position)
                    {
                        break;
                    }

                    var read = await ReadLinesAsync(current, position, length, cancellationToken);
                    position = read.Position;
                    foreach (var line in read.Lines)
                    {
                        yield return line;
                    }

                    if (read.Lines.Count == 0)
                    {
                        break; // a partial line: wait for the rest of it
                    }
                }

                // The game started a new file: what was left of the old one is read, so move on.
                if (current is not null && newest is not null && !string.Equals(newest, current, StringComparison.Ordinal))
                {
                    logger.LogInformation("The combat log moved on from {Old} to {New}", current, newest);
                    letGo.Add(current);
                    current = null;
                    continue;
                }
            }

            try
            {
                await Task.Delay(_poll, time, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                yield break;
            }
        }
    }

    public async Task<byte[]?> ReadSliceAsync(LogPosition start, LogPosition end, CancellationToken cancellationToken)
    {
        try
        {
            await using var stream = Open(start.File);
            var header = await ReadHeaderAsync(stream, cancellationToken);
            var endOffset = end.File == start.File ? end.Offset : stream.Length;
            endOffset = Math.Min(endOffset, stream.Length);
            if (endOffset < start.Offset)
            {
                return null;
            }

            var body = new byte[endOffset - start.Offset];
            stream.Seek(start.Offset, SeekOrigin.Begin);
            await stream.ReadExactlyAsync(body, cancellationToken);
            if (start.Offset == 0 || header.Length == 0)
            {
                return body;
            }

            var slice = new byte[header.Length + body.Length];
            header.CopyTo(slice, 0);
            body.CopyTo(slice, header.Length);
            return slice;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogError(ex, "The slice of {File} from {Start} to {End} can't be read", start.File, start.Offset, end.Offset);
            return null;
        }
    }

    private static bool IsKeyLine(LogTailItem.Line line) =>
        line.Text.Contains("CHALLENGE_MODE_", StringComparison.Ordinal) || line.Text.Contains("ZONE_CHANGE", StringComparison.Ordinal);

    private string? Newest(string folder) => Files(folder).FirstOrDefault();

    // The log files of the folder, newest first; none when it can't be listed.
    private List<string> Files(string folder)
    {
        try
        {
            return Directory.Exists(folder)
                ? [.. new DirectoryInfo(folder).EnumerateFiles(FilePattern)
                    .OrderByDescending(file => file.LastWriteTimeUtc)
                    .ThenByDescending(file => file.Name, StringComparer.Ordinal)
                    .Select(file => file.FullName)]
                : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "The combat log folder {Folder} can't be listed", folder);
            return [];
        }
    }

    // Null when the length can't be read: it is logged, and not taken for an empty file.
    private long? LengthOf(string file)
    {
        try
        {
            return new FileInfo(file).Length;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            // Deleted between the look for it and the read: not a fault, the next poll finds it gone.
            logger.LogDebug(ex, "{File} went away before its length was read", file);
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            WarnUnreadable(ex, "The length of {File} can't be read", file);
            return null;
        }
    }

    private void WarnUnreadable(Exception ex, string message, string file)
    {
        if (!string.Equals(_warnedUnreadable, file, StringComparison.Ordinal))
        {
            _warnedUnreadable = file;
            logger.LogWarning(ex, message, file);
        }
    }

    private static FileStream Open(string file) =>
        new(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 4096, FileOptions.Asynchronous | FileOptions.SequentialScan);

    private static async Task<byte[]> ReadHeaderAsync(FileStream stream, CancellationToken cancellationToken)
    {
        var buffer = new byte[(int)Math.Min(HeaderLimit, stream.Length)];
        stream.Seek(0, SeekOrigin.Begin);
        var read = await stream.ReadAsync(buffer, cancellationToken);
        var newline = Array.IndexOf(buffer, (byte)'\n', 0, read);
        return newline < 0 ? [] : buffer[..(newline + 1)];
    }

    // The version header the file starts with, which an existing file's follower is never given as a line; null when it has none yet or can't be read.
    private async Task<LocalLogHeader?> ReadVersionHeaderAsync(string file, CancellationToken cancellationToken)
    {
        try
        {
            await using var stream = Open(file);
            var header = await ReadHeaderAsync(stream, cancellationToken);
            return LocalLogHeader.TryRead(Encoding.UTF8.GetString(header));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "The header of {File} can't be read", file);
            return null;
        }
    }

    // Where the file's last complete line ends: a line the game is still writing is read from its start once it is whole.
    private async Task<long> EndOfLastLineAsync(string file, long length, CancellationToken cancellationToken)
    {
        try
        {
            await using var stream = Open(file);
            var size = (int)Math.Min(HeaderLimit * 16L, length);
            var tail = new byte[size];
            stream.Seek(length - size, SeekOrigin.Begin);
            await stream.ReadExactlyAsync(tail, cancellationToken);
            var newline = Array.LastIndexOf(tail, (byte)'\n');
            return newline < 0 ? length - size : length - size + newline + 1;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "{File} can't be read", file);
            return length;
        }
    }

    // The offset of the line that holds the file's last CHALLENGE_MODE_START, or `length` when it holds none.
    private async Task<long> FindLastKeyStartAsync(string file, long length, CancellationToken cancellationToken)
    {
        var last = -1L;
        try
        {
            await using var stream = Open(file);
            var buffer = new byte[ChunkBytes + KeyStart.Length];
            long offset = 0;
            var carried = 0;
            while (offset < length)
            {
                var want = (int)Math.Min(ChunkBytes, length - offset);
                var read = await stream.ReadAsync(buffer.AsMemory(carried, want), cancellationToken);
                if (read == 0)
                {
                    break;
                }

                var span = buffer.AsSpan(0, carried + read);
                var searchFrom = 0;
                while (span[searchFrom..].IndexOf(KeyStart) is var found and >= 0)
                {
                    last = offset - carried + searchFrom + found;
                    searchFrom += found + 1;
                }

                offset += read;
                carried = Math.Min(KeyStart.Length - 1, span.Length);
                span[^carried..].CopyTo(buffer);
            }

            if (last < 0)
            {
                return length;
            }

            // Back to the start of that line.
            var lineStart = last;
            var probe = new byte[1];
            while (lineStart > 0)
            {
                stream.Seek(lineStart - 1, SeekOrigin.Begin);
                if (await stream.ReadAsync(probe, cancellationToken) == 1 && probe[0] == (byte)'\n')
                {
                    break;
                }

                lineStart--;
            }

            return lineStart;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "{File} can't be searched for a running key", file);
            return length;
        }
    }

    // Complete lines from `from`, to at most `limit` and a chunk's worth. The position returned is the end of the last whole line.
    private async Task<(List<LogTailItem.Line> Lines, long Position)> ReadLinesAsync(string file, long from, long limit, CancellationToken cancellationToken)
    {
        var lines = new List<LogTailItem.Line>();
        try
        {
            await using var stream = Open(file);
            stream.Seek(from, SeekOrigin.Begin);
            var buffer = new byte[(int)Math.Min(ChunkBytes * 4L, limit - from)];
            var read = await stream.ReadAsync(buffer, cancellationToken);
            var lineStart = 0;
            while (lineStart < read)
            {
                var newline = Array.IndexOf(buffer, (byte)'\n', lineStart, read - lineStart);
                if (newline < 0)
                {
                    break;
                }

                var textEnd = newline;
                if (textEnd > lineStart && buffer[textEnd - 1] == (byte)'\r')
                {
                    textEnd--;
                }

                lines.Add(new LogTailItem.Line(
                    Encoding.UTF8.GetString(buffer, lineStart, textEnd - lineStart),
                    new LogPosition(file, from + lineStart),
                    new LogPosition(file, from + newline + 1)));
                lineStart = newline + 1;
            }

            _warnedUnreadable = null;
            return (lines, from + lineStart);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            // Deleted since its length was read: not a fault, the next poll finds it gone.
            logger.LogDebug(ex, "{File} went away before it was read", file);
            return (lines, from);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            WarnUnreadable(ex, "{File} can't be read", file);
            return (lines, from);
        }
    }
}
