using Runwind.Core.Time;
using Shouldly;

namespace Runwind.Core.Tests;

public class LogTimeTests
{
    [Fact]
    public void Key_start_is_nine_seconds_after_dungeonstart()
    {
        LogTime.KeyStart.ShouldBe(new LogTime(9000));
    }

    [Fact]
    public void Times_order_and_do_arithmetic_with_lengths()
    {
        (new LogTime(1000) < new LogTime(2000)).ShouldBeTrue();
        (new LogTime(2000) >= new LogTime(2000)).ShouldBeTrue();
        (new LogTime(1000) + TimeSpan.FromSeconds(5)).ShouldBe(new LogTime(6000));
        (new LogTime(1000) - TimeSpan.FromSeconds(5)).ShouldBe(new LogTime(-4000));
        (new LogTime(9000) - new LogTime(4000)).ShouldBe(TimeSpan.FromSeconds(5));
        new LogTime(-5).Clamp(LogTime.Zero, new LogTime(10)).ShouldBe(LogTime.Zero);
        new LogTime(50).Clamp(LogTime.Zero, new LogTime(10)).ShouldBe(new LogTime(10));
        LogTime.FromSeconds(1.2345).ShouldBe(new LogTime(1235));
    }
}
