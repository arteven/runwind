using System.Text;
using Microsoft.Extensions.Logging.Testing;
using Runwind.Core.Recording;
using Shouldly;

namespace Runwind.Recorder.Tests;

// The log tailer against real files in a temp folder: the things a fake can't stand in for.
public sealed class FileLogTailTests : IDisposable
{
    private const string Header = "12/15/2026 22:00:00.0001  COMBAT_LOG_VERSION,22,ADVANCED_LOG_ENABLED,1,BUILD_VERSION,12.1.7,PROJECT_ID,1";
    private const string Start = "12/15/2026 22:01:00.0001  CHALLENGE_MODE_START,\"Voidscar Arena\",2923,585,16,[10,9,147]";
    private const string Zone = "12/15/2026 22:02:00.0001  ZONE_CHANGE,0,\"Silvermoon City\",0";

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "runwind-tail-" + Guid.NewGuid().ToString("N"));
    private readonly CancellationTokenSource _stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

    public FileLogTailTests() => Directory.CreateDirectory(_folder);

    public void Dispose()
    {
        _stop.Cancel();
        _stop.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    private FileLogTail Tail() => new(TimeProvider.System, new FakeLogger<FileLogTail>(), TimeSpan.FromMilliseconds(10));

    private string PathOf(string name) => Path.Combine(_folder, name);

    private static byte[] Text(string text) => Encoding.UTF8.GetBytes(text);

    // Takes items as they come, until `count` have arrived.
    private async Task<List<LogTailItem>> TakeAsync(FileLogTail tail, int count, Func<Task>? whileWaiting = null)
    {
        var items = new List<LogTailItem>();
        var reading = Task.Run(async () =>
        {
            await foreach (var item in tail.FollowAsync(_folder, _stop.Token))
            {
                items.Add(item);
                if (items.Count == count)
                {
                    return;
                }
            }
        }, TestContext.Current.CancellationToken);
        if (whileWaiting is not null)
        {
            await whileWaiting();
        }

        await reading.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        return items;
    }

    private static async Task AppendAsync(string path, string text)
    {
        await using var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
        await stream.WriteAsync(Text(text), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task A_file_that_exists_is_followed_from_its_end_and_only_new_lines_come()
    {
        var file = PathOf("WoWCombatLog-121526_220000.txt");
        await File.WriteAllTextAsync(file, Header + "\n" + "12/15/2026 22:00:30.0001  SPELL_DAMAGE,old\n", TestContext.Current.CancellationToken);

        var items = await TakeAsync(Tail(), 4, () => Task.Run(async () =>
        {
            await Task.Delay(100, TestContext.Current.CancellationToken);
            await AppendAsync(file, Start + "\n");
        }, TestContext.Current.CancellationToken));

        items[0].ShouldBe(new LogTailItem.Opened(file, Existing: true));
        items[1].ShouldBe(new LogTailItem.Header(new Runwind.Core.CombatLog.LocalLogHeader(22, true, "12.1.7")));
        items[2].ShouldBeOfType<LogTailItem.CaughtUp>();
        var line = items[3].ShouldBeOfType<LogTailItem.Line>();
        line.Text.ShouldBe(Start);
        line.Backlog.ShouldBeFalse();
    }

    [Fact]
    public async Task The_key_running_when_following_begins_comes_first_as_backlog_with_only_its_key_lines()
    {
        var file = PathOf("WoWCombatLog-121526_220000.txt");
        await File.WriteAllTextAsync(
            file,
            Header + "\n" + Zone + "\n" + Start + "\n12/15/2026 22:01:05.0001  SPELL_DAMAGE,mid\n12/15/2026 22:01:09.0001  ZONE_CHANGE,2923,\"Voidscar Arena\",8\n",
            TestContext.Current.CancellationToken);

        var items = await TakeAsync(Tail(), 5);

        items[0].ShouldBeOfType<LogTailItem.Opened>();
        items[1].ShouldBeOfType<LogTailItem.Header>();
        items[2].ShouldBeOfType<LogTailItem.Line>().ShouldSatisfyAllConditions(
            line => line.Text.ShouldBe(Start),
            line => line.Backlog.ShouldBeTrue());
        items[3].ShouldBeOfType<LogTailItem.Line>().Text.ShouldContain("ZONE_CHANGE,2923");
        items[4].ShouldBeOfType<LogTailItem.CaughtUp>();
    }

    [Fact]
    public async Task A_new_file_is_followed_from_its_start_once_the_game_rotates_its_log()
    {
        var first = PathOf("WoWCombatLog-121526_220000.txt");
        await File.WriteAllTextAsync(first, Header + "\n", TestContext.Current.CancellationToken);
        var second = PathOf("WoWCombatLog-121526_230000.txt");

        var items = await TakeAsync(Tail(), 6, () => Task.Run(async () =>
        {
            await Task.Delay(100, TestContext.Current.CancellationToken);
            await AppendAsync(first, "12/15/2026 22:59:59.0001  SPELL_DAMAGE,last\n");
            await Task.Delay(100, TestContext.Current.CancellationToken);
            await File.WriteAllTextAsync(second, Header + "\n" + Zone + "\n", TestContext.Current.CancellationToken);
            File.SetLastWriteTimeUtc(second, DateTime.UtcNow.AddSeconds(5));
        }, TestContext.Current.CancellationToken));

        items[3].ShouldBeOfType<LogTailItem.Line>().Text.ShouldContain("SPELL_DAMAGE,last");
        items[4].ShouldBe(new LogTailItem.Opened(second, Existing: false));
        var firstLine = items[5].ShouldBeOfType<LogTailItem.Line>();
        firstLine.Text.ShouldBe(Header);
        firstLine.Start.ShouldBe(new LogPosition(second, 0));
    }

    [Fact]
    public async Task Lines_end_at_CRLF_without_the_return_and_offsets_count_every_byte()
    {
        var file = PathOf("WoWCombatLog-121526_220000.txt");
        await File.WriteAllTextAsync(file, Header + "\r\n", TestContext.Current.CancellationToken);

        var items = await TakeAsync(Tail(), 5, () => Task.Run(async () =>
        {
            await Task.Delay(100, TestContext.Current.CancellationToken);
            await AppendAsync(file, Start + "\r\n" + Zone + "\r\n");
        }, TestContext.Current.CancellationToken));

        var start = items[3].ShouldBeOfType<LogTailItem.Line>();
        var zone = items[4].ShouldBeOfType<LogTailItem.Line>();
        start.Text.ShouldBe(Start);
        zone.Text.ShouldBe(Zone);
        start.Start.Offset.ShouldBe(Header.Length + 2);
        start.End.Offset.ShouldBe(Header.Length + 2 + Start.Length + 2);
        zone.Start.ShouldBe(start.End);
    }

    [Fact]
    public async Task A_partial_last_line_waits_until_its_line_break_is_written()
    {
        var file = PathOf("WoWCombatLog-121526_220000.txt");
        await File.WriteAllTextAsync(file, Header + "\n", TestContext.Current.CancellationToken);
        var half = Start[..40];

        var items = new List<LogTailItem>();
        var reading = Task.Run(async () =>
        {
            await foreach (var item in Tail().FollowAsync(_folder, _stop.Token))
            {
                items.Add(item);
            }
        }, TestContext.Current.CancellationToken);
        await Task.Delay(100, TestContext.Current.CancellationToken);
        await AppendAsync(file, half);
        await Task.Delay(200, TestContext.Current.CancellationToken);
        items.OfType<LogTailItem.Line>().ShouldBeEmpty("half a line is not given");

        await AppendAsync(file, Start[40..] + "\n");
        await Task.Run(async () =>
        {
            while (!items.OfType<LogTailItem.Line>().Any())
            {
                await Task.Delay(10, TestContext.Current.CancellationToken);
            }
        }, TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        items.OfType<LogTailItem.Line>().Single().Text.ShouldBe(Start);
        await _stop.CancelAsync();
        await reading.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task A_line_being_written_when_following_begins_is_read_whole_later()
    {
        var file = PathOf("WoWCombatLog-121526_220000.txt");
        await File.WriteAllTextAsync(file, Header + "\n" + Start[..30], TestContext.Current.CancellationToken);

        var items = await TakeAsync(Tail(), 4, () => Task.Run(async () =>
        {
            await Task.Delay(100, TestContext.Current.CancellationToken);
            await AppendAsync(file, Start[30..] + "\n");
        }, TestContext.Current.CancellationToken));

        items[3].ShouldBeOfType<LogTailItem.Line>().Text.ShouldBe(Start);
    }

    [Fact]
    public async Task A_file_whose_header_is_not_written_yet_gives_no_header_item()
    {
        var file = PathOf("WoWCombatLog-121526_220000.txt");
        await File.WriteAllTextAsync(file, string.Empty, TestContext.Current.CancellationToken);

        var items = await TakeAsync(Tail(), 2);

        items[0].ShouldBeOfType<LogTailItem.Opened>();
        items[1].ShouldBeOfType<LogTailItem.CaughtUp>();
    }

    [Fact]
    public async Task A_slice_is_the_version_header_then_the_bytes_between_the_two_positions()
    {
        var file = PathOf("WoWCombatLog-121526_220000.txt");
        var middle = "12/15/2026 22:01:05.0001  SPELL_DAMAGE,mid\n";
        await File.WriteAllTextAsync(file, Header + "\n" + Zone + "\n" + Start + "\n" + middle + "12/15/2026 22:01:09.0001  SPELL_DAMAGE,after\n", TestContext.Current.CancellationToken);
        var startOffset = Encoding.UTF8.GetByteCount(Header + "\n" + Zone + "\n");
        var endOffset = startOffset + Encoding.UTF8.GetByteCount(Start + "\n" + middle);

        var slice = await Tail().ReadSliceAsync(new LogPosition(file, startOffset), new LogPosition(file, endOffset), TestContext.Current.CancellationToken);

        Encoding.UTF8.GetString(slice.ShouldNotBeNull()).ShouldBe(Header + "\n" + Start + "\n" + middle);
    }

    [Fact]
    public async Task A_slice_that_ends_in_another_file_runs_to_the_end_of_the_first()
    {
        var file = PathOf("WoWCombatLog-121526_220000.txt");
        await File.WriteAllTextAsync(file, Header + "\n" + Start + "\n", TestContext.Current.CancellationToken);

        var slice = await Tail().ReadSliceAsync(new LogPosition(file, Header.Length + 1), new LogPosition(PathOf("WoWCombatLog-other.txt"), 5), TestContext.Current.CancellationToken);

        Encoding.UTF8.GetString(slice.ShouldNotBeNull()).ShouldBe(Header + "\n" + Start + "\n");
    }

    [Fact]
    public async Task A_slice_of_a_file_that_is_gone_is_null()
    {
        var slice = await Tail().ReadSliceAsync(new LogPosition(PathOf("gone.txt"), 0), new LogPosition(PathOf("gone.txt"), 10), TestContext.Current.CancellationToken);

        slice.ShouldBeNull();
    }

    [Fact]
    public async Task A_file_that_is_deleted_while_followed_is_let_go_once_and_the_next_file_is_followed_from_its_start()
    {
        var file = PathOf("WoWCombatLog-121526_220000.txt");
        await File.WriteAllTextAsync(file, Header + "\n" + Start + "\n", TestContext.Current.CancellationToken);
        var log = new FakeLogger<FileLogTail>();
        var tail = new FileLogTail(TimeProvider.System, log, TimeSpan.FromMilliseconds(10));
        var caughtUp = false;
        var lines = new List<string>();
        var reading = Task.Run(async () =>
        {
            await foreach (var item in tail.FollowAsync(_folder, _stop.Token))
            {
                caughtUp |= item is LogTailItem.CaughtUp;
                if (item is LogTailItem.Line line)
                {
                    lines.Add(line.Text);
                }
            }
        }, TestContext.Current.CancellationToken);
        await Until(() => caughtUp);

        File.Delete(file);
        await Until(() => log.Collector.GetSnapshot().Any(record => record.Message.Contains("is gone", StringComparison.Ordinal)));
        await Task.Delay(200, TestContext.Current.CancellationToken); // many polls with nothing to follow

        log.Collector.GetSnapshot().Where(record => record.Level >= Microsoft.Extensions.Logging.LogLevel.Warning).ShouldBeEmpty();
        log.Collector.GetSnapshot().Count(record => record.Message.Contains("is gone", StringComparison.Ordinal)).ShouldBe(1);

        await File.WriteAllTextAsync(PathOf("WoWCombatLog-121526_230000.txt"), Header + "\n" + Zone + "\n", TestContext.Current.CancellationToken);
        await Until(() => lines.Contains(Zone));
        await _stop.CancelAsync();
        await reading.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task An_older_file_already_in_the_folder_is_followed_from_its_end_once_the_followed_one_is_deleted()
    {
        var older = PathOf("WoWCombatLog-121526_210000.txt");
        await File.WriteAllTextAsync(older, Header + "\n" + Start + "\n12/15/2026 21:30:00.0001  CHALLENGE_MODE_END,2923,1,16,1800000\n", TestContext.Current.CancellationToken);
        File.SetLastWriteTimeUtc(older, DateTime.UtcNow.AddMinutes(-60));
        var followed = PathOf("WoWCombatLog-121526_220000.txt");
        await File.WriteAllTextAsync(followed, Header + "\n", TestContext.Current.CancellationToken);
        var tail = Tail();
        var items = new List<LogTailItem>();
        var reading = Task.Run(async () =>
        {
            await foreach (var item in tail.FollowAsync(_folder, _stop.Token))
            {
                lock (items)
                {
                    items.Add(item);
                }
            }
        }, TestContext.Current.CancellationToken);
        await Until(() => Snapshot(items).Any(item => item is LogTailItem.CaughtUp));

        File.Delete(followed);
        await Until(() => Snapshot(items).Contains(new LogTailItem.Opened(older, Existing: true)));
        await Task.Delay(200, TestContext.Current.CancellationToken);
        await _stop.CancelAsync();
        await reading.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // The older file's key was over long ago: nothing in it is replayed as a live line.
        Snapshot(items).OfType<LogTailItem.Line>().Where(line => !line.Backlog).ShouldBeEmpty();
    }

    [Fact]
    [System.Runtime.Versioning.SupportedOSPlatform("linux")]
    public async Task A_followed_file_that_cannot_be_read_warns_once_not_on_every_poll()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows() || Environment.UserName == "root", "File permissions are Unix modes, and don't stop root.");
        var file = PathOf("WoWCombatLog-121526_220000.txt");
        await File.WriteAllTextAsync(file, Header + "\n", TestContext.Current.CancellationToken);
        var log = new FakeLogger<FileLogTail>();
        var tail = new FileLogTail(TimeProvider.System, log, TimeSpan.FromMilliseconds(10));
        var caughtUp = false;
        var reading = Task.Run(async () =>
        {
            await foreach (var item in tail.FollowAsync(_folder, _stop.Token))
            {
                caughtUp |= item is LogTailItem.CaughtUp;
            }
        }, TestContext.Current.CancellationToken);
        await Until(() => caughtUp);

        // Grow the file through a handle opened before its permissions go, so it can't be read from now on.
        await using (var writer = new FileStream(file, FileMode.Append, FileAccess.Write, FileShare.ReadWrite))
        {
            File.SetUnixFileMode(file, UnixFileMode.None);
            await writer.WriteAsync(Text(Start + "\n"), TestContext.Current.CancellationToken);
        }

        await Task.Delay(300, TestContext.Current.CancellationToken); // dozens of polls
        await _stop.CancelAsync();
        await reading.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        log.Collector.GetSnapshot().Count(record => record.Level >= Microsoft.Extensions.Logging.LogLevel.Warning).ShouldBe(1);
        File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }

    private static List<LogTailItem> Snapshot(List<LogTailItem> items)
    {
        lock (items)
        {
            return [.. items];
        }
    }

    private static async Task Until(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException("Gave up waiting.");
            }

            await Task.Delay(10, TestContext.Current.CancellationToken);
        }
    }
}
