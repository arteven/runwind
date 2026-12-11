using Microsoft.Extensions.Time.Testing;
using Runwind.Core.Runs;
using Shouldly;

namespace Runwind.Core.Tests;

public class RunIdTests
{
    [Fact]
    public void A_new_id_is_a_26_character_ULID_that_reads_back()
    {
        var id = RunId.New(new FakeTimeProvider());

        id.Value.Length.ShouldBe(26);
        RunId.TryParse(id.Value, out var parsed).ShouldBeTrue();
        parsed.ShouldBe(id);
    }

    [Fact]
    public void Ids_sort_by_the_time_they_were_made()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var first = RunId.New(clock);
        clock.Advance(TimeSpan.FromMilliseconds(1));
        var second = RunId.New(clock);
        clock.Advance(TimeSpan.FromDays(400));
        var third = RunId.New(clock);

        new[] { third, first, second }.OrderBy(id => id.Value, StringComparer.Ordinal).ShouldBe([first, second, third]);
    }

    [Fact]
    public void Two_ids_made_at_the_same_moment_still_differ()
    {
        var clock = new FakeTimeProvider();

        RunId.New(clock).ShouldNotBe(RunId.New(clock));
    }

    [Fact]
    public void Ids_made_in_one_process_never_go_backwards_even_when_the_clock_does()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var ids = new List<RunId> { RunId.New(clock) };
        for (var i = 0; i < 50; i++)
        {
            ids.Add(RunId.New(clock));
        }

        // A clock that is a day behind the one before.
        ids.Add(RunId.New(new FakeTimeProvider(new DateTimeOffset(2025, 12, 31, 0, 0, 0, TimeSpan.Zero))));

        ids.Select(id => id.Value).ShouldBe(ids.Select(id => id.Value).Order(StringComparer.Ordinal));
        ids.Distinct().Count().ShouldBe(ids.Count);
    }

    [Theory]
    [InlineData("")]
    [InlineData("01J0KEYAAAAAAAAAAAAAAAAAA")]
    [InlineData("01J0KEYAAAAAAAAAAAAAAAAAAAA")]
    [InlineData("01J0KEYAAAAAAAAAAAAAAAAAAU")]
    [InlineData("81J0KEYAAAAAAAAAAAAAAAAAAA")]
    [InlineData("../../etc/passwd/xxxxxxxxxx")]
    public void Text_that_is_not_a_ULID_is_refused(string text)
    {
        RunId.TryParse(text, out _).ShouldBeFalse();
    }
}
