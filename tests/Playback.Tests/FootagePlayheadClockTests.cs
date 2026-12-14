using Microsoft.Extensions.Logging.Abstractions;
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
