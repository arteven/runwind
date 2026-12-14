using Microsoft.Extensions.Time.Testing;
using Runwind.Core.Time;
using Runwind.Testing;
using Shouldly;

namespace Runwind.Core.Tests;

public class PlayheadClockRegistryTests
{
    private static readonly LogTime Start = new(5_000);
    private static readonly LogTime End = new(600_000);

    [Fact]
    public void The_internal_adapter_makes_a_clock_that_starts_where_it_is_told()
    {
        var registry = new PlayheadClockRegistry([new InternalPlayheadClockFactory(new FakeTimeProvider())]);

        var clock = registry.Create(new PlayheadSource.Internal(), Start, End);

        clock.ShouldBeOfType<InternalPlayheadClock>().Position.ShouldBe(Start);
        clock.IsPlaying.ShouldBeFalse();
    }

    [Fact]
    public void A_source_no_adapter_handles_fails_with_a_clear_error()
    {
        var registry = new PlayheadClockRegistry([]);

        var failure = Should.Throw<InvalidOperationException>(() => registry.Create(new PlayheadSource.Internal(), Start, End));

        failure.Message.ShouldContain("No playhead clock for");
    }

    [Fact]
    public void An_in_memory_adapter_stands_in_for_the_real_one()
    {
        var factory = new ScriptedPlayheadClockFactory();
        var registry = new PlayheadClockRegistry([factory]);

        var clock = registry.Create(new PlayheadSource.Internal(), Start, End);

        clock.ShouldBeSameAs(factory.Clocks.ShouldHaveSingleItem());
        clock.Position.ShouldBe(Start);
    }
}
