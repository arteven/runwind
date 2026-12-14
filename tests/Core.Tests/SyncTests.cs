using Runwind.Core.Time;
using Shouldly;

namespace Runwind.Core.Tests;

public class SyncTests
{
    // Raider.IO says the Run begins 183.5 s into the video.
    private static readonly Sync Estimate = Sync.EstimateTwitch(new FootageTime(183_500));

    [Fact]
    public void A_Twitch_estimate_puts_dungeonstart_1_7_seconds_before_Raider_IOs_start_time()
    {
        Estimate.Origin.ShouldBe(SyncOrigin.Estimated);
        Estimate.ToFootage(LogTime.Zero).ShouldBe(new FootageTime(181_800));
        Estimate.ToLog(new FootageTime(181_800)).ShouldBe(LogTime.Zero);
    }

    [Fact]
    public void The_two_times_run_at_the_same_rate_on_both_sides_of_the_Anchor()
    {
        Estimate.ToFootage(LogTime.KeyStart).ShouldBe(new FootageTime(190_800));
        Estimate.ToLog(new FootageTime(190_800)).ShouldBe(LogTime.KeyStart);
        Estimate.ToLog(new FootageTime(180_800)).ShouldBe(new LogTime(-1000));
    }
}
