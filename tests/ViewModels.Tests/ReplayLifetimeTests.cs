using Microsoft.Extensions.Logging.Abstractions;
using Runwind.Core.Time;
using Runwind.Core.WarcraftLogs;
using Runwind.Testing;
using Runwind.ViewModels.Replay;
using Runwind.ViewModels.Status;
using Shouldly;

namespace Runwind.ViewModels.Tests;

// A Replay screen's clock and its life: the clock comes from the registry, the screen follows the one it
// got, and once the screen is left nothing it started can reach it, whatever was still in flight.
public class ReplayLifetimeTests
{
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

    private readonly ScriptedPlayheadClockFactory _clocks = new();
    private readonly InMemoryLogParser _parser = new();
    private readonly Harness _harness;
    private readonly ShellViewModel _shell;
    private readonly string _logLink;

    public ReplayLifetimeTests()
    {
        var auth = new InMemoryWarcraftLogsAuthSource(TimeProvider.System);
        auth.AddClient("client-id-1234", "super-secret-5678");
        var credentials = new InMemoryCredentialsStore { Saved = new WarcraftLogsCredentials("client-id-1234", "super-secret-5678") };
        var session = new WarcraftLogsSession(auth, credentials, TimeProvider.System, NullLogger<WarcraftLogsSession>.Instance);
        _harness = new Harness(session, _parser, _clocks);
        _harness.Know(RunA);
        _logLink = _harness.KnowLogOf(RunA);
        _shell = new ShellViewModel(session, _harness.Library, _harness.NewSettings(session), new StatusBarViewModel(session, _harness.Budget, _harness.Time, new AppInfo("0.1.0"), _harness.GameDataView, _harness.ToolsView, _harness.RecorderView), _harness.Replays, _harness.ViewSettings, _harness.GameData, _harness.RunLibrary, _harness.ToolSession, _harness.Footage);
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private async Task<ReplayViewModel> OpenReplayAsync()
    {
        await _shell.StartAsync(Cancel);
        _harness.Library.Link = RunA.Link;
        _harness.Library.LogLink = _logLink;
        await _harness.Library.OpenCommand.ExecuteAsync(null);
        _harness.Library.Runs.Single().OpenCommand.Execute(null);
        return _shell.CurrentScreen.ShouldBeOfType<ReplayViewModel>();
    }

    [Fact]
    public async Task The_screen_follows_the_clock_the_registry_made_for_it()
    {
        var replay = await OpenReplayAsync();
        await replay.LoadTask;
        var clock = _clocks.Clocks.ShouldHaveSingleItem();

        replay.TogglePlayCommand.Execute(null);
        clock.Advance(TimeSpan.FromSeconds(3));

        replay.IsPlaying.ShouldBeTrue();
        replay.Position.ShouldBe(new LogTime(12_000));
    }

    [Fact]
    public async Task Leaving_the_screen_lets_go_of_the_clock()
    {
        var replay = await OpenReplayAsync();
        await replay.LoadTask;
        var clock = _clocks.Clocks.ShouldHaveSingleItem();

        replay.BackCommand.Execute(null);

        clock.IsDisposed.ShouldBeTrue();
        clock.ListenerCount.ShouldBe(0);
    }

    [Fact]
    public async Task A_tick_that_arrives_after_the_screen_is_left_changes_nothing()
    {
        var replay = await OpenReplayAsync();
        await replay.LoadTask;
        var clock = _clocks.Clocks.Single();
        replay.TogglePlayCommand.Execute(null);
        var where = replay.Position;

        replay.Dispose();
        clock.Advance(TimeSpan.FromSeconds(10));

        replay.Position.ShouldBe(where);
    }

    [Fact]
    public async Task A_build_that_finishes_after_the_screen_is_left_makes_no_clock_and_shows_nothing()
    {
        var gate = new TaskCompletionSource();
        _parser.Gate = gate.Task;
        var replay = await OpenReplayAsync();
        await Task.Run(() => SpinWait.SpinUntil(() => _parser.Parsed.Count == 1, TimeSpan.FromSeconds(10)), Cancel);

        replay.Dispose();
        gate.SetResult();
        await replay.LoadTask;

        _clocks.Clocks.ShouldBeEmpty();
        replay.ShowsTimeline.ShouldBeFalse();
        replay.ErrorMessage.ShouldBeNull();
    }
}
