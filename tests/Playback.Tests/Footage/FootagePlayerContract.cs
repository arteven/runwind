using Runwind.Core.Footage;
using Runwind.Core.Time;
using Shouldly;

namespace Runwind.Playback.Tests.Footage;

/// <summary>
/// What every Footage player must do, run against each adapter: the scripted one in Testing and mpv.
/// The sample Footage is 2 s at 30 fps (60 frames) with one keyframe at the start, so an exact seek has to decode forward.
/// </summary>
public abstract class FootagePlayerContract : IAsyncLifetime
{
    protected IFootagePlayer Player { get; private set; } = null!;

    /// <summary>A source that opens: the 2 s, 30 fps sample.</summary>
    protected abstract FootageSource Sample { get; }

    /// <summary>A source that does not exist.</summary>
    protected abstract FootageSource Missing { get; }

    protected abstract IFootagePlayer CreatePlayer();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync()
    {
        Player = CreatePlayer();
        return ValueTask.CompletedTask;
    }

    public ValueTask DisposeAsync() => Player.DisposeAsync();

    [Fact]
    public async Task Opening_the_Footage_leaves_it_paused_at_the_start_with_its_length_known()
    {
        var result = await Player.OpenAsync(Sample, Cancel);

        result.ShouldBe(new FootagePlayerResult.Done(new FootageTime(0)));
        Player.Position.ShouldBe(new FootageTime(0));
        Player.IsPlaying.ShouldBeFalse();
        (await WaitForDuration()).ShouldBe(new FootageTime(2000));
    }

    [Fact]
    public async Task A_seek_lands_exactly_on_the_requested_frame()
    {
        await Player.OpenAsync(Sample, Cancel);

        (await Player.SeekAsync(new FootageTime(1000), Cancel)).ShouldBe(new FootagePlayerResult.Done(new FootageTime(1000)));
        Player.Position.ShouldBe(new FootageTime(1000));

        (await Player.SeekAsync(new FootageTime(400), Cancel)).ShouldBe(new FootagePlayerResult.Done(new FootageTime(400)));
    }

    [Fact]
    public async Task A_step_moves_one_frame_forward_and_one_frame_back()
    {
        await Player.OpenAsync(Sample, Cancel);
        await Player.SeekAsync(new FootageTime(1000), Cancel);

        // Frame 30 sits at 1000 ms and frame 31 at 1033.3 ms.
        (await Player.StepForwardAsync(Cancel)).ShouldBe(new FootagePlayerResult.Done(new FootageTime(1033)));
        (await Player.StepBackAsync(Cancel)).ShouldBe(new FootagePlayerResult.Done(new FootageTime(1000)));
        Player.IsPlaying.ShouldBeFalse();
    }

    [Fact]
    public async Task Stepping_back_from_the_first_frame_stays_on_it_and_finishes()
    {
        await Player.OpenAsync(Sample, Cancel);

        (await Player.StepBackAsync(Cancel)).ShouldBe(new FootagePlayerResult.Done(new FootageTime(0)));
    }

    [Fact]
    public async Task Stepping_forward_from_the_last_frame_stays_on_it_and_finishes()
    {
        await Player.OpenAsync(Sample, Cancel);
        // Frame 59, the last, sits at 1966.7 ms.
        await Player.SeekAsync(new FootageTime(1967), Cancel);

        var result = await Player.StepForwardAsync(Cancel);

        result.ShouldBeOfType<FootagePlayerResult.Done>().Position.Milliseconds.ShouldBeInRange(1966, 1967);
    }

    [Fact]
    public async Task A_seek_while_playing_keeps_playing()
    {
        await Player.OpenAsync(Sample, Cancel);
        await Player.PlayAsync(Cancel);

        (await Player.SeekAsync(new FootageTime(500), Cancel)).ShouldBeOfType<FootagePlayerResult.Done>();

        Player.IsPlaying.ShouldBeTrue();
    }

    [Fact]
    public async Task Playing_and_pausing_change_whether_the_Footage_is_playing()
    {
        await Player.OpenAsync(Sample, Cancel);

        (await Player.PlayAsync(Cancel)).ShouldBeOfType<FootagePlayerResult.Done>();
        Player.IsPlaying.ShouldBeTrue();

        (await Player.PauseAsync(Cancel)).ShouldBeOfType<FootagePlayerResult.Done>();
        Player.IsPlaying.ShouldBeFalse();
    }

    [Theory]
    [InlineData(0.5)]
    [InlineData(4)]
    public async Task The_speed_of_open_Footage_can_be_set_paused_or_playing(double rate)
    {
        var speed = PlaybackSpeed.FromRate(rate).ShouldNotBeNull();
        await Player.OpenAsync(Sample, Cancel);

        (await Player.SetSpeedAsync(speed, Cancel)).ShouldBeOfType<FootagePlayerResult.Done>();
        Player.IsPlaying.ShouldBeFalse();

        await Player.PlayAsync(Cancel);
        (await Player.SetSpeedAsync(PlaybackSpeed.Default, Cancel)).ShouldBeOfType<FootagePlayerResult.Done>();
        Player.IsPlaying.ShouldBeTrue();
    }

    [Fact]
    public async Task Footage_that_is_not_there_fails_to_open_and_leaves_nothing_open()
    {
        var result = await Player.OpenAsync(Missing, Cancel);

        result.ShouldBeOfType<FootagePlayerResult.Failed>().Reason.ShouldNotBeNullOrWhiteSpace();
        (await Player.SeekAsync(new FootageTime(100), Cancel)).ShouldBeOfType<FootagePlayerResult.NoFootage>();
    }

    [Fact]
    public async Task Commands_before_anything_is_open_say_there_is_no_media()
    {
        (await Player.PlayAsync(Cancel)).ShouldBeOfType<FootagePlayerResult.NoFootage>();
        (await Player.SeekAsync(new FootageTime(100), Cancel)).ShouldBeOfType<FootagePlayerResult.NoFootage>();
        (await Player.StepForwardAsync(Cancel)).ShouldBeOfType<FootagePlayerResult.NoFootage>();
        (await Player.StepBackAsync(Cancel)).ShouldBeOfType<FootagePlayerResult.NoFootage>();
        (await Player.SetSpeedAsync(PlaybackSpeed.Default, Cancel)).ShouldBeOfType<FootagePlayerResult.NoFootage>();
    }

    [Fact]
    public async Task Closing_lets_go_of_the_Footage_and_it_can_be_opened_again()
    {
        await Player.OpenAsync(Sample, Cancel);
        await Player.SeekAsync(new FootageTime(1000), Cancel);
        await Player.PlayAsync(Cancel);

        (await Player.CloseAsync(Cancel)).ShouldBeOfType<FootagePlayerResult.Done>();

        Player.IsPlaying.ShouldBeFalse();
        Player.Position.ShouldBe(new FootageTime(0));
        (await Player.PlayAsync(Cancel)).ShouldBeOfType<FootagePlayerResult.NoFootage>();
        (await Player.OpenAsync(Sample, Cancel)).ShouldBe(new FootagePlayerResult.Done(new FootageTime(0)));
        (await Player.SeekAsync(new FootageTime(400), Cancel)).ShouldBe(new FootagePlayerResult.Done(new FootageTime(400)));
    }

    [Fact]
    public async Task Closing_with_nothing_open_does_nothing()
    {
        (await Player.CloseAsync(Cancel)).ShouldBeOfType<FootagePlayerResult.Done>();
    }

    // mpv reports the duration through an observed property, a moment after the open finishes.
    private async Task<FootageTime?> WaitForDuration()
    {
        for (var i = 0; i < 100 && Player.Duration is null; i++)
        {
            await Task.Delay(20, Cancel);
        }

        return Player.Duration;
    }
}
