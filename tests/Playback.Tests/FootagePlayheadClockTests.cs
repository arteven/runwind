using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Runwind.Core.Footage;
using Runwind.Core.Time;
using Runwind.Playback.Clock;
using Runwind.Testing;
using Shouldly;

namespace Runwind.Playback.Tests;

// Handing an open video from one clock to another, with commands still on their way: what the
// scripted player, which answers at once, can't bring about through a screen.
public class FootagePlayheadClockTests
{
    private static readonly FootageSource Video = new FootageSource.LocalFile("run.mp4");

    private static FootagePlayheadClock ClockOver(IFootagePlayer player) => new(
        player,
        TimeProvider.System,
        Sync.Unlinked,
        Task.FromResult<FootageOpenOutcome>(new FootageOpenOutcome.Ready()),
        LogTime.Zero,
        LogTime.FromSeconds(60),
        NullLogger<FootagePlayheadClock>.Instance);

    private static async Task<SlowSeekPlayer> OpenPlayerAsync()
    {
        var scripted = new ScriptedFootagePlayer();
        scripted.AddFootage(Video, FootageTime.FromSeconds(60));
        await scripted.OpenAsync(Video, TestContext.Current.CancellationToken);
        return new SlowSeekPlayer(scripted);
    }

    [Fact]
    public async Task A_clock_that_lets_go_leaves_the_video_open()
    {
        var player = await OpenPlayerAsync();
        var clock = ClockOver(player);

        clock.LetGo();
        clock.Dispose();

        player.Duration.ShouldNotBeNull();
    }

    [Fact]
    public async Task A_pause_still_waiting_its_turn_is_not_lost_when_the_clock_lets_go()
    {
        var player = await OpenPlayerAsync();
        var clock = ClockOver(player);
        clock.Play();
        player.IsPlaying.ShouldBeTrue();

        player.HoldSeeks();
        clock.Seek(LogTime.FromSeconds(10));
        clock.Pause();
        clock.LetGo();

        player.IsPlaying.ShouldBeFalse();
    }

    [Fact]
    public async Task The_frame_asked_for_is_the_video_position_while_the_player_is_on_its_way_to_it()
    {
        var player = await OpenPlayerAsync();
        var clock = ClockOver(player);
        player.HoldSeeks();

        clock.Seek(LogTime.FromSeconds(10));

        clock.VideoPosition.ShouldBe(FootageTime.FromSeconds(10));
    }

    // A Run of a minute whose video, a partial Recording, ends after twenty seconds: the clock, the scripted player and the clock they share.
    private static async Task<(FootagePlayheadClock Clock, ScriptedFootagePlayer Player, FakeTimeProvider Time)> OverAPartialVideoAsync()
    {
        var player = new ScriptedFootagePlayer();
        player.AddFootage(Video, FootageTime.FromSeconds(20));
        await player.OpenAsync(Video, TestContext.Current.CancellationToken);
        var time = new FakeTimeProvider();
        var clock = new FootagePlayheadClock(
            player,
            time,
            Sync.Unlinked,
            Task.FromResult<FootageOpenOutcome>(new FootageOpenOutcome.Ready()),
            LogTime.Zero,
            LogTime.FromSeconds(60),
            NullLogger<FootagePlayheadClock>.Instance);
        return (clock, player, time);
    }

    // The player and the time go on together, as the Replay's tests do.
    private static void Watch(ScriptedFootagePlayer player, FakeTimeProvider time, TimeSpan elapsed)
    {
        var step = TimeSpan.FromMilliseconds(100);
        for (var watched = TimeSpan.Zero; watched < elapsed; watched += step)
        {
            time.Advance(step);
            player.Advance(step);
        }
    }

    [Fact]
    public async Task Past_the_end_of_a_partial_video_the_playhead_carries_on_along_the_Log_and_stops_at_the_end_of_the_Run()
    {
        var (clock, player, time) = await OverAPartialVideoAsync();
        clock.Play();

        Watch(player, time, TimeSpan.FromSeconds(25)); // five seconds past the end of the video

        player.IsPlaying.ShouldBeFalse("the video has ended");
        clock.IsPlaying.ShouldBeTrue("the Log goes on");
        clock.Position.Milliseconds.ShouldBeInRange(25_000L - 150, 25_000L + 150);

        Watch(player, time, TimeSpan.FromSeconds(40));

        clock.Position.ShouldBe(LogTime.FromSeconds(60));
        clock.IsPlaying.ShouldBeFalse("the playhead stops at the end of the Run");
    }

    [Fact]
    public async Task Past_the_end_of_the_video_the_playhead_runs_at_the_speed_asked_for_and_pauses_and_plays_without_the_player()
    {
        var (clock, player, time) = await OverAPartialVideoAsync();
        clock.Play();
        Watch(player, time, TimeSpan.FromSeconds(22));
        var heldAt = clock.Position;

        clock.Pause();
        time.Advance(TimeSpan.FromSeconds(5));
        clock.Position.ShouldBe(heldAt, "paused");
        clock.IsPlaying.ShouldBeFalse();

        clock.Play();
        time.Advance(TimeSpan.FromSeconds(3));

        clock.IsPlaying.ShouldBeTrue();
        player.IsPlaying.ShouldBeFalse("there is no video left to play");
        (clock.Position - heldAt).TotalSeconds.ShouldBe(3, tolerance: 0.2);
    }

    [Fact]
    public async Task Seeking_past_the_end_of_the_video_holds_there_and_seeking_back_hands_the_playhead_to_the_video()
    {
        var (clock, player, time) = await OverAPartialVideoAsync();

        clock.Seek(LogTime.FromSeconds(40));

        clock.Position.ShouldBe(LogTime.FromSeconds(40));
        clock.IsPlaying.ShouldBeFalse();

        clock.Play();
        time.Advance(TimeSpan.FromSeconds(5));
        clock.Position.Milliseconds.ShouldBeInRange(45_000L - 150, 45_000L + 150);

        clock.Seek(LogTime.FromSeconds(10));

        player.IsPlaying.ShouldBeTrue("it was running, so the video plays on from the seek");
        clock.IsPlaying.ShouldBeTrue();
        Watch(player, time, TimeSpan.FromSeconds(2));
        clock.Position.Milliseconds.ShouldBeInRange(12_000L - 300, 12_000L + 300);
    }

    [Fact]
    public async Task A_frame_step_while_running_on_past_the_end_of_the_video_stops_the_playhead_and_says_so()
    {
        var (clock, player, time) = await OverAPartialVideoAsync();
        clock.Play();
        Watch(player, time, TimeSpan.FromSeconds(22));
        clock.IsPlaying.ShouldBeTrue();
        var changes = 0;
        clock.Changed += (_, _) => changes++;

        clock.StepForward();

        clock.IsPlaying.ShouldBeFalse("a step pauses the playhead");
        changes.ShouldBeGreaterThan(0, "the screen has to be told that the playhead stopped");
        var heldAt = clock.Position;
        time.Advance(TimeSpan.FromSeconds(5));
        clock.Position.ShouldBe(heldAt);
    }

    [Fact]
    public async Task A_video_that_is_paused_by_the_user_near_its_end_does_not_start_running_on()
    {
        var (clock, player, time) = await OverAPartialVideoAsync();
        clock.Seek(LogTime.FromSeconds(19));
        clock.Play();
        Watch(player, time, TimeSpan.FromSeconds(0.5));

        clock.Pause();
        var heldAt = clock.Position;
        time.Advance(TimeSpan.FromSeconds(30));

        clock.IsPlaying.ShouldBeFalse();
        clock.Position.ShouldBe(heldAt);
    }

    // The scripted player, with seeks that can be held up.
    private sealed class SlowSeekPlayer(ScriptedFootagePlayer inner) : IFootagePlayer
    {
        private TaskCompletionSource? _held;

        public FootageTime Position => inner.Position;

        public FootageTime? Duration => inner.Duration;

        public bool IsPlaying => inner.IsPlaying;

        public event EventHandler? StateChanged
        {
            add => inner.StateChanged += value;
            remove => inner.StateChanged -= value;
        }

        public event EventHandler<FootageFailedEventArgs>? FootageFailed
        {
            add => inner.FootageFailed += value;
            remove => inner.FootageFailed -= value;
        }

        public void HoldSeeks() => _held = new TaskCompletionSource();

        public Task<FootagePlayerResult> OpenAsync(FootageSource source, CancellationToken cancellationToken) => inner.OpenAsync(source, cancellationToken);

        public Task<FootagePlayerResult> CloseAsync(CancellationToken cancellationToken) => inner.CloseAsync(cancellationToken);

        public Task<FootagePlayerResult> PlayAsync(CancellationToken cancellationToken) => inner.PlayAsync(cancellationToken);

        public Task<FootagePlayerResult> PauseAsync(CancellationToken cancellationToken) => inner.PauseAsync(cancellationToken);

        public Task<FootagePlayerResult> SetSpeedAsync(PlaybackSpeed speed, CancellationToken cancellationToken) => inner.SetSpeedAsync(speed, cancellationToken);

        public async Task<FootagePlayerResult> SeekAsync(FootageTime target, CancellationToken cancellationToken)
        {
            if (_held is { } held)
            {
                await held.Task;
            }

            return await inner.SeekAsync(target, cancellationToken);
        }

        public Task<FootagePlayerResult> StepForwardAsync(CancellationToken cancellationToken) => inner.StepForwardAsync(cancellationToken);

        public Task<FootagePlayerResult> StepBackAsync(CancellationToken cancellationToken) => inner.StepBackAsync(cancellationToken);

        public ValueTask DisposeAsync() => inner.DisposeAsync();
    }
}
