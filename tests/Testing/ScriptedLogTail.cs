using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Channels;
using Runwind.Core.CombatLog;
using Runwind.Core.Recording;

namespace Runwind.Testing;

/// <summary>
/// A log tailer a test feeds line by line. The files live in memory; a fed line is given to whoever follows, and
/// <see cref="FeedAsync"/> returns once that follower has handled it, so a test can move the clock between lines.
/// </summary>
public sealed class ScriptedLogTail : ILogTail
{
    private readonly Channel<(LogTailItem? Item, Exception? Failure, TaskCompletionSource Handled)> _items = Channel.CreateUnbounded<(LogTailItem?, Exception?, TaskCompletionSource)>();
    private readonly Dictionary<string, List<byte>> _files = [];
    private string? _current;

    /// <summary>The folders followed, in order.</summary>
    public List<string> Followed { get; } = [];

    /// <summary>Makes <see cref="ReadSliceAsync"/> fail (return null) while set.</summary>
    public bool SliceUnreadable { get; set; }

    /// <summary>When set, <see cref="ReadSliceAsync"/> waits for it (as cancellable work does) before it reads.</summary>
    public TaskCompletionSource? SliceGate { get; set; }

    /// <summary>Completes when a slice has been asked for.</summary>
    public TaskCompletionSource SliceRequested { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Opens a log file. An existing one holds <paramref name="lines"/> already: its version header comes as a header and those that start, end or leave a key as backlog.</summary>
    public async Task OpenAsync(string file, bool existing, params string[] lines)
    {
        _files[file] = [];
        _current = file;
        await Enqueue(new LogTailItem.Opened(file, existing));
        foreach (var line in lines)
        {
            var item = Append(line, backlog: existing);
            if (!existing)
            {
                await Enqueue(item);
            }
            else if (LocalLogHeader.TryRead(line) is { } header)
            {
                await Enqueue(new LogTailItem.Header(header));
            }
            else if (line.Contains("CHALLENGE_MODE_", StringComparison.Ordinal) || line.Contains("ZONE_CHANGE", StringComparison.Ordinal))
            {
                await Enqueue(item);
            }
        }

        if (existing)
        {
            await Enqueue(new LogTailItem.CaughtUp());
        }
    }

    /// <summary>Puts a file with these lines on disk, as a log that was written before this run of the program: nothing follows it.</summary>
    public void Preload(string file, IEnumerable<string> lines) =>
        _files[file] = [.. Encoding.UTF8.GetBytes(string.Concat(lines.Select(line => line + "\n")))];

    /// <summary>Makes the follower's enumeration throw <paramref name="failure"/> in place of the next item, as a tailer that failed would.</summary>
    public async Task FailAsync(Exception failure) => await Enqueue(null, failure);

    /// <summary>Writes a line to the current file and returns once it has been handled.</summary>
    public async Task FeedAsync(string line) => await Enqueue(Append(line, backlog: false));

    /// <summary>The lines written to a file so far.</summary>
    public IReadOnlyList<string> LinesOf(string file) => Encoding.UTF8.GetString([.. _files[file]]).Split('\n', StringSplitOptions.RemoveEmptyEntries);

    public async IAsyncEnumerable<LogTailItem> FollowAsync(string logsFolder, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        Followed.Add(logsFolder);
        await foreach (var (item, failure, handled) in _items.Reader.ReadAllAsync(cancellationToken))
        {
            if (failure is not null)
            {
                handled.TrySetResult();
                throw failure;
            }

            yield return item!;
            handled.TrySetResult(); // the follower asked for the next one: it has handled this
        }
    }

    public async Task<byte[]?> ReadSliceAsync(LogPosition start, LogPosition end, CancellationToken cancellationToken)
    {
        SliceRequested.TrySetResult();
        if (SliceGate is { } gate)
        {
            await gate.Task.WaitAsync(cancellationToken);
        }

        if (SliceUnreadable || !_files.TryGetValue(start.File, out var bytes))
        {
            return null;
        }

        var endOffset = end.File == start.File ? end.Offset : bytes.Count;
        var firstNewline = bytes.IndexOf((byte)'\n');
        var header = start.Offset == 0 || firstNewline < 0 ? [] : bytes.GetRange(0, firstNewline + 1);
        return [.. header, .. bytes.GetRange((int)start.Offset, (int)(endOffset - start.Offset))];
    }

    private LogTailItem.Line Append(string line, bool backlog)
    {
        var bytes = _files[_current ?? throw new InvalidOperationException("No file is open.")];
        var start = bytes.Count;
        bytes.AddRange(Encoding.UTF8.GetBytes(line + "\n"));
        return new LogTailItem.Line(line, new LogPosition(_current, start), new LogPosition(_current, bytes.Count), backlog);
    }

    private Task Enqueue(LogTailItem item) => Enqueue(item, null);

    private async Task Enqueue(LogTailItem? item, Exception? failure)
    {
        var handled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await _items.Writer.WriteAsync((item, failure, handled));
        await handled.Task.WaitAsync(TimeSpan.FromSeconds(30));
    }
}
