using System.ComponentModel;
using Microsoft.Extensions.Logging.Abstractions;
using Runwind.Core.Replay;
using Runwind.Core.Time;
using Runwind.Core.WarcraftLogs;
using Runwind.Testing;
using Runwind.ViewModels.Replay;
using Runwind.ViewModels.Status;
using Shouldly;

namespace Runwind.ViewModels.Tests;

// Opening a Run's Replay and playing it, through the ViewModels over the real Core: the Log is
// downloaded and kept through the real workflows, then the Replay is built from what was kept.
public partial class ReplayTests
{
    private const string ClientId = "client-id-1234";
    private const string ClientSecret = "super-secret-5678";

    private static readonly RaiderIoRunJson RunA = new()
    {
        Season = "season-design-1",
        Id = 1001,
        Dungeon = "Den of Nalorakk",
        Level = 24,
        Region = "US",
        CompletedAt = new DateTimeOffset(2026, 12, 5, 20, 30, 0, TimeSpan.Zero),
        ClearTime = new TimeSpan(0, 28, 27),
        Timer = new TimeSpan(0, 33, 0),
        Chests = 1,
    };

    private static readonly RaiderIoRunJson RunB = new()
    {
        Season = "season-design-1",
        Id = 1002,
        Dungeon = "Blinding Vale",
        Level = 18,
        Region = "EU",
        ClearTime = new TimeSpan(0, 36, 2),
        Timer = new TimeSpan(0, 33, 0),
        Chests = 0,
    };

    private readonly InMemoryWarcraftLogsAuthSource _auth = new(TimeProvider.System);
    private readonly InMemoryCredentialsStore _credentials = new();
    private readonly Harness _harness;
    private readonly WarcraftLogsSession _session;
    private readonly ShellViewModel _shell;
    private readonly string _runALogLink;

    public ReplayTests()
    {
        _auth.AddClient(ClientId, ClientSecret);
        _credentials.Saved = new WarcraftLogsCredentials(ClientId, ClientSecret);
        var session = new WarcraftLogsSession(_auth, _credentials, TimeProvider.System, NullLogger<WarcraftLogsSession>.Instance);
        _session = session;
        _harness = new Harness(session);
        _harness.Know(RunA);
        _harness.Know(RunB);
        _runALogLink = _harness.KnowLogOf(RunA);
        _shell = new ShellViewModel(session, _harness.Library, new SettingsViewModel(session, _harness.ViewSettings), new StatusBarViewModel(session, _harness.Budget, _harness.Time, new AppInfo("0.1.0")), _harness.Replays, _harness.ViewSettings);
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private LibraryViewModel Library => _shell.Library;

    private async Task StartAsync() => await _shell.StartAsync(Cancel);

    private async Task OpenRunAsync(RaiderIoRunJson run, string? logLink = null)
    {
        Library.Link = run.Link;
        Library.LogLink = logLink ?? string.Empty;
        await Library.OpenCommand.ExecuteAsync(null);
    }

    // Run A, opened with its Log, then its Replay opened from the row.
    private async Task<ReplayViewModel> ReplayOfRunAAsync()
    {
        await StartAsync();
        await OpenRunAsync(RunA, _runALogLink);
        Library.Runs.Single().OpenCommand.Execute(null);
        var replay = _shell.CurrentScreen.ShouldBeOfType<ReplayViewModel>();
        await replay.LoadTask;
        return replay;
    }

    // Opening

    [Fact]
    public async Task Open_on_a_row_whose_Log_is_in_shows_the_Replay_of_that_Run_at_Key_start()
    {
        var replay = await ReplayOfRunAAsync();

        replay.Title.ShouldBe("Den of Nalorakk +24");
        replay.ResultText.ShouldBe("Timed");
        replay.ShowsTimeline.ShouldBeTrue();
        replay.Position.ShouldBe(LogTime.KeyStart);
        replay.PositionText.ShouldBe("0:00.0");
        replay.ViewStart.ShouldBe(LogTime.KeyStart);
        replay.ViewSpan.ShouldBe(TimeSpan.FromMinutes(3));
        replay.IsPlaying.ShouldBeFalse();
        replay.IsLoading.ShouldBeFalse();
        replay.ErrorMessage.ShouldBeNull();
    }

    [Fact]
    public async Task The_axis_reads_minus_nine_seconds_at_dungeonstart()
    {
        await ReplayOfRunAAsync();

        ReplayTime.Axis(LogTime.Zero).ShouldBe("−0:09");
        ReplayTime.Axis(LogTime.KeyStart).ShouldBe("0:00");
    }

    [Fact]
    public async Task The_Replay_holds_the_three_boss_Pulls_and_nine_trash_Pulls_of_the_Log()
    {
        var replay = await ReplayOfRunAAsync();

        var model = replay.Model.ShouldNotBeNull();
        model.Pulls.Count(pull => pull.Kind == PullKind.Boss).ShouldBe(3);
        model.Pulls.Count(pull => pull.Kind == PullKind.Trash).ShouldBe(9);
        replay.DurationText.ShouldBe("/ 28:11");
    }

    [Fact]
    public async Task The_back_arrow_returns_to_the_Library()
    {
        var replay = await ReplayOfRunAAsync();

        replay.BackCommand.Execute(null);

        _shell.CurrentScreen.ShouldBeSameAs(Library);
    }

    [Fact]
    public async Task Leaving_the_Replay_stops_the_playhead()
    {
        var replay = await ReplayOfRunAAsync();
        replay.TogglePlayCommand.Execute(null);
        _harness.Time.Advance(TimeSpan.FromSeconds(1));
        var where = replay.Position;

        replay.BackCommand.Execute(null);
        _harness.Time.Advance(TimeSpan.FromSeconds(5));

        replay.Position.ShouldBe(where);
    }

    [Fact]
    public async Task A_Run_without_a_Log_has_no_Open()
    {
        await StartAsync();
        await OpenRunAsync(RunB);

        var row = Library.Runs.Single();
        row.HasLog.ShouldBeFalse();
        row.OpenCommand.CanExecute(null).ShouldBeFalse();
    }

    [Fact]
    public async Task Opening_the_Replay_of_a_Run_that_has_no_Log_says_so_instead_of_crashing()
    {
        await StartAsync();
        await OpenRunAsync(RunB);

        _shell.ShowReplay(Library.Runs.Single().Run);
        var replay = _shell.CurrentScreen.ShouldBeOfType<ReplayViewModel>();
        await replay.LoadTask;

        replay.ShowsTimeline.ShouldBeFalse();
        replay.ErrorMessage.ShouldNotBeNull().ShouldContain("no Log");
    }

    [Fact]
    public async Task A_pasted_link_to_a_Run_the_Library_has_opens_its_Replay()
    {
        await StartAsync();
        await OpenRunAsync(RunA, _runALogLink);
        _shell.CurrentScreen.ShouldBeSameAs(Library);

        await OpenRunAsync(RunA);

        var replay = _shell.CurrentScreen.ShouldBeOfType<ReplayViewModel>();
        await replay.LoadTask;
        replay.Title.ShouldBe("Den of Nalorakk +24");
        Library.Runs.Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_pasted_link_to_a_new_Run_stays_on_the_Library()
    {
        await StartAsync();

        await OpenRunAsync(RunA, _runALogLink);

        _shell.CurrentScreen.ShouldBeSameAs(Library);
    }

    [Fact]
    public async Task A_pasted_link_to_a_Run_with_no_Log_stays_on_the_Library()
    {
        await StartAsync();
        await OpenRunAsync(RunB);

        await OpenRunAsync(RunB);

        _shell.CurrentScreen.ShouldBeSameAs(Library);
    }

    // The Log can't be read

    [Fact]
    public async Task A_Log_the_Library_cannot_read_ends_as_a_message()
    {
        await StartAsync();
        await OpenRunAsync(RunA, _runALogLink);
        _harness.Store.ReadLogFailure = new IOException("disk gone");

        Library.Runs.Single().OpenCommand.Execute(null);
        var replay = _shell.CurrentScreen.ShouldBeOfType<ReplayViewModel>();
        await replay.LoadTask;

        replay.ShowsTimeline.ShouldBeFalse();
        replay.ErrorMessage.ShouldNotBeNull().ShouldContain("can't read");
    }

    // The loading ring

    [Fact]
    public async Task A_build_that_takes_longer_than_300_ms_shows_the_ring_and_it_goes_when_the_model_is_in()
    {
        await StartAsync();
        await OpenRunAsync(RunA, _runALogLink);
        var gate = new TaskCompletionSource();
        _harness.Store.ReadLogGate = gate.Task;

        Library.Runs.Single().OpenCommand.Execute(null);
        var replay = _shell.CurrentScreen.ShouldBeOfType<ReplayViewModel>();

        _harness.Time.Advance(TimeSpan.FromMilliseconds(299));
        replay.IsLoading.ShouldBeFalse();
        _harness.Time.Advance(TimeSpan.FromMilliseconds(2));
        replay.IsLoading.ShouldBeTrue();
        replay.ShowsTimeline.ShouldBeFalse();

        gate.SetResult();
        await replay.LoadTask;
        replay.IsLoading.ShouldBeFalse();
        replay.ShowsTimeline.ShouldBeTrue();
    }

    [Fact]
    public async Task A_quick_build_never_shows_the_ring()
    {
        await StartAsync();
        await OpenRunAsync(RunA, _runALogLink);
        var ringShown = false;

        Library.Runs.Single().OpenCommand.Execute(null);
        var replay = _shell.CurrentScreen.ShouldBeOfType<ReplayViewModel>();
        replay.PropertyChanged += (_, e) => ringShown |= e.PropertyName == nameof(ReplayViewModel.IsLoading) && replay.IsLoading;
        await replay.LoadTask;
        _harness.Time.Advance(TimeSpan.FromSeconds(1));

        ringShown.ShouldBeFalse();
    }

    [Fact]
    public async Task Leaving_while_it_loads_drops_the_model_instead_of_showing_it()
    {
        await StartAsync();
        await OpenRunAsync(RunA, _runALogLink);
        var gate = new TaskCompletionSource();
        _harness.Store.ReadLogGate = gate.Task;
        Library.Runs.Single().OpenCommand.Execute(null);
        var replay = _shell.CurrentScreen.ShouldBeOfType<ReplayViewModel>();

        replay.BackCommand.Execute(null);
        gate.SetResult();
        await replay.LoadTask;

        replay.ShowsTimeline.ShouldBeFalse();
        replay.ErrorMessage.ShouldBeNull();
    }

    [Fact]
    public async Task The_model_is_swapped_in_whole_the_Pulls_and_the_model_change_together()
    {
        await StartAsync();
        await OpenRunAsync(RunA, _runALogLink);

        // The build runs off this thread: hold it until the test is listening.
        var gate = new TaskCompletionSource();
        _harness.Store.ReadLogGate = gate.Task;
        Library.Runs.Single().OpenCommand.Execute(null);
        var replay = _shell.CurrentScreen.ShouldBeOfType<ReplayViewModel>();
        var seen = new List<(bool Model, int Visible)>();
        replay.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ReplayViewModel.Model))
            {
                seen.Add((replay.Model is not null, replay.Pulls.Visible(LogTime.Zero, new LogTime(2_000_000)).Count));
            }
        };

        gate.SetResult();
        await replay.LoadTask;

        seen.ShouldBe([(true, 12)]);
    }

    // Playing

    [Fact]
    public async Task Play_advances_the_playhead_smoothly_on_the_internal_clock()
    {
        var replay = await ReplayOfRunAAsync();
        var positions = new List<LogTime>();
        replay.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ReplayViewModel.Position))
            {
                positions.Add(replay.Position);
            }
        };

        replay.TogglePlayCommand.Execute(null);
        for (var frame = 0; frame < 62; frame++)
        {
            _harness.Time.Advance(TimeSpan.FromMilliseconds(16));
        }

        replay.IsPlaying.ShouldBeTrue();
        replay.Position.ShouldBe(new LogTime(9992));
        replay.PositionText.ShouldBe("0:00.9");

        // About 60 steps a second, each a little past the last.
        positions.Count.ShouldBeGreaterThan(55);
        positions.ShouldBe(positions.Order());
        positions.Zip(positions.Skip(1)).Max(pair => pair.Second.Milliseconds - pair.First.Milliseconds).ShouldBeLessThanOrEqualTo(32);
    }

    [Fact]
    public async Task Playing_again_pauses()
    {
        var replay = await ReplayOfRunAAsync();
        replay.TogglePlayCommand.Execute(null);
        _harness.Time.Advance(TimeSpan.FromSeconds(2));

        replay.TogglePlayCommand.Execute(null);
        _harness.Time.Advance(TimeSpan.FromSeconds(5));

        replay.IsPlaying.ShouldBeFalse();
        replay.Position.ShouldBe(new LogTime(11_000));
    }

    [Fact]
    public async Task The_arrow_keys_seek_five_seconds_and_stay_inside_the_Run()
    {
        var replay = await ReplayOfRunAAsync();

        replay.SeekForwardCommand.Execute(null);
        replay.Position.ShouldBe(new LogTime(14_000));
        replay.SeekBackCommand.Execute(null);
        replay.SeekBackCommand.Execute(null);
        replay.Position.ShouldBe(new LogTime(4_000));
        replay.SeekBackCommand.Execute(null);
        replay.Position.ShouldBe(LogTime.Zero);
        replay.PositionText.ShouldBe("−0:09.0");
    }

    [Fact]
    public async Task Clicking_the_timeline_seeks_there()
    {
        var replay = await ReplayOfRunAAsync();

        replay.SeekTo(new LogTime(602_400));

        replay.Position.ShouldBe(new LogTime(602_400));
        replay.PositionText.ShouldBe("9:53.4");
    }

    [Fact]
    public async Task Seeking_while_playing_carries_on_from_the_new_place()
    {
        var replay = await ReplayOfRunAAsync();
        replay.TogglePlayCommand.Execute(null);
        _harness.Time.Advance(TimeSpan.FromSeconds(2));

        replay.SeekTo(new LogTime(100_000));
        _harness.Time.Advance(TimeSpan.FromSeconds(1));

        replay.Position.ShouldBe(new LogTime(101_000));
    }

    [Fact]
    public async Task The_playhead_never_leaves_the_view_during_play()
    {
        var replay = await ReplayOfRunAAsync();
        replay.TogglePlayCommand.Execute(null);

        // Every tick of ten minutes of play, a frame at a time.
        for (var frame = 0; frame < 600 * 62; frame++)
        {
            _harness.Time.Advance(TimeSpan.FromMilliseconds(16));
            replay.Position.ShouldBeInRange(replay.ViewStart, replay.ViewStart + replay.ViewSpan);
        }

        replay.ViewStart.ShouldBeGreaterThan(LogTime.KeyStart);
    }

    [Fact]
    public async Task The_view_follows_page_by_page_a_whole_span_at_a_time()
    {
        var replay = await ReplayOfRunAAsync();
        replay.TogglePlayCommand.Execute(null);

        _harness.Time.Advance(TimeSpan.FromSeconds(170));
        replay.ViewStart.ShouldBe(LogTime.KeyStart);

        // The playhead passes the right edge: the view moves on by one span.
        _harness.Time.Advance(TimeSpan.FromSeconds(11));
        replay.ViewStart.ShouldBe(new LogTime(LogTime.KeyStart.Milliseconds + 180_000));
    }

    [Fact]
    public async Task Seeking_back_out_of_view_pages_the_view_back()
    {
        var replay = await ReplayOfRunAAsync();
        replay.SeekTo(new LogTime(600_000));
        replay.ViewStart.ShouldBeGreaterThan(LogTime.KeyStart);

        replay.SeekTo(new LogTime(20_000));

        replay.Position.ShouldBeInRange(replay.ViewStart, replay.ViewStart + replay.ViewSpan);
    }

    [Fact]
    public async Task The_playhead_stops_at_the_end_of_the_Run()
    {
        var replay = await ReplayOfRunAAsync();
        var end = replay.Model.ShouldNotBeNull().End;
        replay.SeekTo(end - TimeSpan.FromSeconds(1));
        replay.TogglePlayCommand.Execute(null);

        _harness.Time.Advance(TimeSpan.FromSeconds(3));

        replay.IsPlaying.ShouldBeFalse();
        replay.Position.ShouldBe(end);
    }

    // Navigating

    [Fact]
    public async Task Panning_moves_the_view_and_keeps_it_inside_the_Run()
    {
        var replay = await ReplayOfRunAAsync();

        replay.Pan(TimeSpan.FromSeconds(30));
        replay.ViewStart.ShouldBe(new LogTime(39_000));
        replay.Pan(TimeSpan.FromHours(-1));
        replay.ViewStart.ShouldBe(LogTime.Zero);
        replay.Pan(TimeSpan.FromHours(10));
        replay.ViewStart.ShouldBe(replay.Model.ShouldNotBeNull().End - replay.ViewSpan);
    }

    [Fact]
    public async Task Panning_does_not_move_the_playhead()
    {
        var replay = await ReplayOfRunAAsync();

        replay.Pan(TimeSpan.FromMinutes(5));

        replay.Position.ShouldBe(LogTime.KeyStart);
    }

    // The tooltip

    [Fact]
    public async Task The_tooltip_names_the_Pull_under_the_pointer()
    {
        var replay = await ReplayOfRunAAsync();

        var boss = replay.HitTest(TimelineRow.Pulls, new LogTime(560_000), TimeSpan.Zero).ShouldNotBeNull();
        var trash = replay.HitTest(TimelineRow.Pulls, new LogTime(60_000), TimeSpan.Zero).ShouldNotBeNull();

        boss.Title.ShouldBe("Hoardmonger");
        boss.Detail.ShouldBe("Boss Pull 4 · 8:51 – 9:51 · 1:00");
        trash.Title.ShouldBe("Pull 1");
        trash.Detail.ShouldBe("Trash Pull 1 · 0:31 – 1:31 · 1:00");
        replay.HitTest(TimelineRow.Pulls, new LogTime(200_000), TimeSpan.Zero).ShouldBeNull();
        replay.HitTest(TimelineRow.Axis, new LogTime(300_000), TimeSpan.Zero).ShouldBeNull();
    }

    [Fact]
    public async Task The_clock_text_is_formatted_from_Key_start()
    {
        var replay = await ReplayOfRunAAsync();

        replay.SeekTo(new LogTime(LogTime.KeyStart.Milliseconds + (10 * 60 * 1000) + 2400));

        replay.PositionText.ShouldBe("10:02.4");
    }

    [Fact]
    public async Task Disposing_the_Replay_twice_is_harmless()
    {
        var replay = await ReplayOfRunAAsync();

        replay.Dispose();

        Should.NotThrow(replay.Dispose);
    }
}
