using Runwind.Core.Footage;
using Runwind.Core.Time;
using Runwind.Testing;
using Shouldly;

namespace Runwind.Playback.Tests.Footage;

// The scripted player has to honour the same contract as mpv, or tests built on it prove nothing.
public class ScriptedFootagePlayerContractTests : FootagePlayerContract
{
    private static readonly FootageSource.LocalFile SampleSource = new("clip.mp4");

    protected override FootageSource Sample => SampleSource;

    protected override FootageSource Missing { get; } = new FootageSource.LocalFile("missing.mp4");

    protected override IFootagePlayer CreatePlayer()
    {
        var player = new ScriptedFootagePlayer();
        player.AddFootage(SampleSource, new FootageTime(2000), framesPerSecond: 30);
        return player;
    }
}

public class ScriptedFootagePlayerTests
{
    private static readonly FootageSource.LocalFile Source = new("clip.mp4");

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static ScriptedFootagePlayer PlayerWithSample()
    {
        var player = new ScriptedFootagePlayer();
        player.AddFootage(Source, new FootageTime(2000));
        return player;
    }

    [Fact]
    public async Task A_player_that_is_unavailable_says_so_for_every_command_and_never_throws()
    {
        var player = PlayerWithSample();
        player.UnavailableReason = "libmpv was not found";

        var expected = new FootagePlayerResult.PlayerUnavailable("libmpv was not found");
        (await player.OpenAsync(Source, Cancel)).ShouldBe(expected);
        (await player.SeekAsync(new FootageTime(0), Cancel)).ShouldBe(expected);
        (await player.PlayAsync(Cancel)).ShouldBe(expected);
        (await player.StepForwardAsync(Cancel)).ShouldBe(expected);
    }

    [Fact]
    public async Task Failing_the_media_raises_the_signal_and_closes_the_footage()
    {
        var player = PlayerWithSample();
        await player.OpenAsync(Source, Cancel);
        var reasons = new List<string>();
        player.FootageFailed += (_, args) => reasons.Add(args.Reason);

        player.FailFootage("the stream dropped");

        reasons.ShouldBe(["the stream dropped"]);
        (await player.SeekAsync(new FootageTime(100), Cancel)).ShouldBeOfType<FootagePlayerResult.NoFootage>();
    }

    [Fact]
    public async Task Playback_moves_the_position_on_and_tells_listeners()
    {
        var player = PlayerWithSample();
        await player.OpenAsync(Source, Cancel);
        await player.PlayAsync(Cancel);
        var changes = 0;
        player.StateChanged += (_, _) => changes++;

        player.Advance(TimeSpan.FromMilliseconds(500));

        player.Position.ShouldBe(new FootageTime(500));
        changes.ShouldBe(1);
    }

    [Fact]
    public async Task Playback_stops_at_the_end_of_the_Footage()
    {
        var player = PlayerWithSample();
        await player.OpenAsync(Source, Cancel);
        await player.PlayAsync(Cancel);

        player.Advance(TimeSpan.FromSeconds(10));

        player.Position.ShouldBe(new FootageTime(2000));
        player.IsPlaying.ShouldBeFalse();
    }

    [Fact]
    public async Task Stepping_stops_at_the_first_and_last_frames()
    {
        var player = PlayerWithSample();
        await player.OpenAsync(Source, Cancel);

        (await player.StepBackAsync(Cancel)).ShouldBe(new FootagePlayerResult.Done(new FootageTime(0)));

        await player.SeekAsync(new FootageTime(2000), Cancel);
        // Frame 59 is the last of 60 frames, at 1966.7 ms.
        (await player.StepForwardAsync(Cancel)).ShouldBe(new FootagePlayerResult.Done(new FootageTime(1967)));
    }

    [Fact]
    public async Task A_seek_past_the_end_is_clamped_to_the_Footage()
    {
        var player = PlayerWithSample();
        await player.OpenAsync(Source, Cancel);

        (await player.SeekAsync(new FootageTime(9000), Cancel)).ShouldBe(new FootagePlayerResult.Done(new FootageTime(2000)));
        (await player.SeekAsync(new FootageTime(-5), Cancel)).ShouldBe(new FootagePlayerResult.Done(new FootageTime(0)));
    }
}
