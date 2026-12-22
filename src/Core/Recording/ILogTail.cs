using Runwind.Core.CombatLog;

namespace Runwind.Core.Recording;

/// <summary>
/// Follows the game's combat log: the newest <c>WoWCombatLog*</c> file in a folder, line by line, and gives back the bytes of
/// a stretch of it by offset. An extension point with one production adapter (the file tailer in the Recorder), and a scripted
/// fake for tests.
/// </summary>
public interface ILogTail
{
    /// <summary>
    /// Follows the newest log file in <paramref name="logsFolder"/> until cancelled:
    /// <list type="number">
    /// <item>A file that exists when following begins is followed from its end, so a key already running isn't recorded. The lines
    /// of the key it holds, from its last <c>CHALLENGE_MODE_START</c>, come first as backlog, then <see cref="LogTailItem.CaughtUp"/>.</item>
    /// <item>A file that appears later (the game rotates its log) is followed from its first line.</item>
    /// </list>
    /// Only complete lines are given: a partial last line waits until its line break is written, and a line's CRLF is dropped.
    /// </summary>
    IAsyncEnumerable<LogTailItem> FollowAsync(string logsFolder, CancellationToken cancellationToken);

    /// <summary>
    /// The text of the log from <paramref name="start"/> to <paramref name="end"/> (the end of its last line), with the file's
    /// version header line first. When <paramref name="end"/> is in another file the slice runs to the end of the start's file.
    /// Null when the file can't be read.
    /// </summary>
    Task<byte[]?> ReadSliceAsync(LogPosition start, LogPosition end, CancellationToken cancellationToken);
}

/// <summary>A place in a log file: the file's path and a byte offset into it.</summary>
public readonly record struct LogPosition(string File, long Offset)
{
    /// <summary>
    /// A place in no file: as the end of a slice it means "the end of the start's file", for a key whose end was never seen
    /// (<see cref="ILogTail.ReadSliceAsync"/>).
    /// </summary>
    public static LogPosition EndOfFile { get; } = new(string.Empty, 0);
}

/// <summary>What <see cref="ILogTail.FollowAsync"/> gives. A closed type.</summary>
public abstract record LogTailItem
{
    private LogTailItem() { }

    /// <summary>A log file is being followed. <paramref name="Existing"/> is true for a file that was there when following began.</summary>
    public sealed record Opened(string File, bool Existing) : LogTailItem;

    /// <summary>
    /// The version header of a file that was there when following began, which is followed from its end and so never gives its first line.
    /// A file that appears later gives its header as its first line.
    /// </summary>
    public sealed record Header(LocalLogHeader Value) : LogTailItem;

    /// <summary>One complete line. <paramref name="Backlog"/> marks a line of the key running when following began.</summary>
    public sealed record Line(string Text, LogPosition Start, LogPosition End, bool Backlog = false) : LogTailItem;

    /// <summary>The backlog is over: what follows is live.</summary>
    public sealed record CaughtUp : LogTailItem;
}
