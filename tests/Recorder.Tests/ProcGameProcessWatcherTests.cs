using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;
using Runwind.Core.Recording;
using Runwind.Recorder.Capture;
using Shouldly;

namespace Runwind.Recorder.Tests;

// The game process watcher against a fake /proc tree in a temp folder: a maps file as the kernel writes one, a cmdline and a cwd.
public sealed class ProcGameProcessWatcherTests : IDisposable
{
    private readonly string _proc = Path.Combine(Path.GetTempPath(), "runwind-proc-" + Guid.NewGuid().ToString("N")[..8]);
    private readonly FakeTimeProvider _time = new();

    public ProcGameProcessWatcherTests()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "A /proc tree is Linux's");
        Directory.CreateDirectory(_proc);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_proc, recursive: true);
        }
        catch (IOException)
        {
            // Left for the system's temp cleaning.
        }
    }

    [Fact]
    public async Task A_running_game_is_reported_first_with_its_retail_folder_from_the_memory_map()
    {
        Process(1, "bash", "bash");
        Process(4321, "wine-preloader", @"Z:\mnt\shared\games\wow\_retail_\Wow.exe", maps: "/mnt/shared/games/wow/_retail_/Wow.exe");

        await using var watch = Watch();

        (await watch.NextAsync()).ShouldBe(new GameProcessChange.Appeared(4321, "/mnt/shared/games/wow/_retail_"));
    }

    // What Lutris's Wine leaves in /proc/<pid>/maps for a game on another disk: many mappings, a folder with spaces in it, the mapped
    // Wow.exe among them. The folder is read from the one that is Wow.exe, not from the mappings around it.
    [Fact]
    public async Task A_memory_map_as_Wine_writes_it_gives_the_retail_folder_on_another_disk_with_spaces_in_its_path()
    {
        Process(
            2468,
            "Wow.exe",
            "Z:\\mnt\\shared\\Games\\World of Warcraft\\_retail_\\Wow.exe",
            mapsFile:
                "00400000-00401000 r--p 00000000 00:2f 7340035                            /mnt/shared/Games/World of Warcraft/_retail_/Wow.exe\n" +
                "00401000-02a1c000 r-xp 00001000 00:2f 7340035                            /mnt/shared/Games/World of Warcraft/_retail_/Wow.exe\n" +
                "7b8f4c000000-7b8f4c21a000 rw-s 00000000 00:2f 7340099                    /mnt/shared/Games/World of Warcraft/_retail_/Data/data/data.000\n" +
                "7f3a10000000-7f3a10021000 r-xp 00000000 259:2 1311043                    /usr/lib/x86_64-linux-gnu/wine/x86_64-unix/ntdll.so\n" +
                "7f3a11200000-7f3a11204000 r--s 00000000 259:2 1311101                    /home/you/.local/share/lutris/runners/wine/wine-ge-8-26/lib/wine/x86_64-windows/kernel32.dll\n" +
                "7ffd2c9c1000-7ffd2c9e2000 rw-p 00000000 00:00 0                          [stack]\n" +
                "ffffffffff600000-ffffffffff601000 --xp 00000000 00:00 0                  [vsyscall]\n");

        await using var watch = Watch();

        (await watch.NextAsync()).ShouldBe(new GameProcessChange.Appeared(2468, "/mnt/shared/Games/World of Warcraft/_retail_"));
    }

    [Fact]
    public async Task With_no_memory_map_the_folder_comes_from_the_working_folder_then_the_command_line()
    {
        var folder = Path.Combine(_proc, "somewhere", "_retail_");
        Directory.CreateDirectory(folder);
        Process(10, "Wow.exe", "Wow.exe", cwd: folder);
        Process(20, "Wow.exe", @"Z:\mnt\other\_retail_\Wow.exe");

        await using var watch = Watch();

        (await watch.NextAsync()).ShouldBe(new GameProcessChange.Appeared(10, folder));
    }

    [Fact]
    public async Task The_folder_is_read_from_a_Windows_command_line_when_nothing_else_says()
    {
        Process(30, "Wow.exe", @"Z:\mnt\other\_retail_\Wow.exe");

        await using var watch = Watch();

        (await watch.NextAsync()).ShouldBe(new GameProcessChange.Appeared(30, "/mnt/other/_retail_"));
    }

    [Fact]
    public async Task The_PTR_and_Classic_games_are_ignored_and_the_retail_one_is_found_beside_them()
    {
        Process(5, "wine-preloader", @"Z:\games\wow\_ptr_\Wow.exe", maps: "/games/wow/_ptr_/Wow.exe");
        Process(6, "wine-preloader", @"Z:\games\wow\_classic_\Wow.exe", maps: "/games/wow/_classic_/Wow.exe");
        Process(7, "wine-preloader", @"Z:\games\wow\_classic_era_\Wow.exe", maps: "/games/wow/_classic_era_/Wow.exe");
        Process(8, "wine-preloader", @"Z:\games\wow\_retail_\Wow.exe", maps: "/games/wow/_retail_/Wow.exe");

        await using var watch = Watch();

        (await watch.NextAsync()).ShouldBe(new GameProcessChange.Appeared(8, "/games/wow/_retail_"));
    }

    [Fact]
    public async Task Only_other_versions_running_reports_nothing()
    {
        Process(5, "wine-preloader", @"Z:\games\wow\_ptr_\Wow.exe", maps: "/games/wow/_ptr_/Wow.exe");

        await using var watch = Watch();

        (await watch.NextAsync(TimeSpan.FromSeconds(3))).ShouldBeNull();
    }

    [Fact]
    public async Task The_game_appearing_and_going_are_reported_when_the_watcher_looks_again()
    {
        await using var watch = Watch();
        (await watch.NextAsync(TimeSpan.FromSeconds(3))).ShouldBeNull("nothing runs yet");

        Process(99, "wine-preloader", @"Z:\games\wow\_retail_\Wow.exe", maps: "/games/wow/_retail_/Wow.exe");
        (await watch.NextAsync()).ShouldBe(new GameProcessChange.Appeared(99, "/games/wow/_retail_"));

        Directory.Delete(Path.Combine(_proc, "99"), recursive: true);
        (await watch.NextAsync()).ShouldBeOfType<GameProcessChange.Gone>();
    }

    [Fact]
    public async Task A_process_that_ends_while_it_is_read_is_not_a_failure()
    {
        Directory.CreateDirectory(Path.Combine(_proc, "77")); // no cmdline at all, as a process that just ended
        Process(78, "wine-preloader", @"Z:\games\wow\_retail_\Wow.exe", maps: "/games/wow/_retail_/Wow.exe");

        await using var watch = Watch();

        (await watch.NextAsync()).ShouldBe(new GameProcessChange.Appeared(78, "/games/wow/_retail_"));
    }

    private Watching Watch() => new(new ProcGameProcessWatcher(_proc, TimeSpan.FromSeconds(1), _time, new FakeLogger<ProcGameProcessWatcher>()), _time);

    private void Process(int id, string name, string command, string? maps = null, string? cwd = null, string? mapsFile = null)
    {
        var directory = Path.Combine(_proc, id.ToString());
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "comm"), name + "\n");
        File.WriteAllText(Path.Combine(directory, "cmdline"), command + "\0");
        if (maps is not null)
        {
            File.WriteAllText(
                Path.Combine(directory, "maps"),
                "7f1c00000000-7f1c00021000 rw-p 00000000 00:00 0 \n" +
                $"140000000-14000f000 r--p 00000000 00:2a 1234                       {maps}\n" +
                "7ffc1c3e4000-7ffc1c405000 rw-p 00000000 00:00 0                          [stack]\n");
        }

        if (mapsFile is not null)
        {
            File.WriteAllText(Path.Combine(directory, "maps"), mapsFile);
        }

        if (cwd is not null)
        {
            File.CreateSymbolicLink(Path.Combine(directory, "cwd"), cwd);
        }
    }

    // One enumeration of the watcher, asked for its next item as the test goes, with the clock moved by the test.
    private sealed class Watching(ProcGameProcessWatcher watcher, FakeTimeProvider time) : IAsyncDisposable
    {
        private readonly CancellationTokenSource _stop = new();
        private IAsyncEnumerator<GameProcessChange>? _items;
        private Task<bool>? _pending;

        public async Task<GameProcessChange?> NextAsync(TimeSpan? waitFor = null)
        {
            _items ??= watcher.WatchAsync(_stop.Token).GetAsyncEnumerator(_stop.Token);
            _pending ??= _items.MoveNextAsync().AsTask();
            var giveUp = DateTime.UtcNow + (waitFor is null ? TimeSpan.FromSeconds(20) : TimeSpan.FromMilliseconds(500));
            while (!_pending.IsCompleted && DateTime.UtcNow < giveUp)
            {
                time.Advance(TimeSpan.FromSeconds(1));
                await Task.Delay(10, TestContext.Current.CancellationToken);
            }

            if (!_pending.IsCompleted)
            {
                return waitFor is null ? throw new TimeoutException("The watcher gave nothing.") : null;
            }

            var pending = _pending;
            _pending = null;
            return await pending ? _items.Current : null;
        }

        public async ValueTask DisposeAsync()
        {
            await _stop.CancelAsync();
            if (_pending is not null)
            {
                try
                {
                    await _pending;
                }
                catch (OperationCanceledException)
                {
                    // stopping
                }
            }

            if (_items is not null)
            {
                await _items.DisposeAsync();
            }

            _stop.Dispose();
        }
    }
}
