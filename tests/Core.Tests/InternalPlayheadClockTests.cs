using Microsoft.Extensions.Time.Testing;
using Runwind.Core.Time;
using Shouldly;

namespace Runwind.Core.Tests;

public class InternalPlayheadClockTests
{
    private static readonly LogTime End = new(600_000);

    private readonly FakeTimeProvider _time = new();

    private InternalPlayheadClock Clock(LogTime? start = null) => new(_time, start ?? LogTime.KeyStart, End);

    [Fact]
    public void It_starts_where_it_is_told_and_stands_still()
    {
        var clock = Clock();

        clock.Position.ShouldBe(LogTime.KeyStart);
        clock.IsPlaying.ShouldBeFalse();
        _time.Advance(TimeSpan.FromSeconds(30));
        clock.Position.ShouldBe(LogTime.KeyStart);
    }

    [Fact]
    public void Playing_moves_the_playhead_in_real_time()
    {
        var clock = Clock();

        clock.Play();
        _time.Advance(TimeSpan.FromMilliseconds(2500));

        clock.IsPlaying.ShouldBeTrue();
        clock.Position.ShouldBe(new LogTime(11_500));
    }

    [Fact]
    public void Pausing_holds_the_playhead_where_it_was()
    {
        var clock = Clock();
        clock.Play();
        _time.Advance(TimeSpan.FromSeconds(3));

        clock.Pause();
        _time.Advance(TimeSpan.FromSeconds(10));

        clock.IsPlaying.ShouldBeFalse();
        clock.Position.ShouldBe(new LogTime(12_000));
    }

    [Fact]
    public void Playing_again_carries_on_from_the_pause()
    {
        var clock = Clock();
        clock.Play();
        _time.Advance(TimeSpan.FromSeconds(3));
        clock.Pause();
        _time.Advance(TimeSpan.FromSeconds(10));

        clock.Play();
        _time.Advance(TimeSpan.FromSeconds(1));

        clock.Position.ShouldBe(new LogTime(13_000));
    }

    [Fact]
    public void Seeking_while_playing_carries_on_from_the_new_place()
    {
        var clock = Clock();
        clock.Play();
        _time.Advance(TimeSpan.FromSeconds(3));

        clock.Seek(new LogTime(100_000));
        _time.Advance(TimeSpan.FromSeconds(1));

        clock.Position.ShouldBe(new LogTime(101_000));
    }

    [Fact]
    public void Seeking_is_kept_inside_the_Run()
    {
        var clock = Clock();

        clock.Seek(new LogTime(-5000));
        clock.Position.ShouldBe(LogTime.Zero);
        clock.Seek(new LogTime(9_999_999));
        clock.Position.ShouldBe(End);
    }

    [Fact]
    public void It_ticks_about_sixty_times_a_second_while_it_plays_and_not_after_a_pause()
    {
        var clock = Clock();
        var changes = 0;
        clock.Changed += (_, _) => changes++;

        clock.Play();
        changes.ShouldBe(1);
        _time.Advance(TimeSpan.FromMilliseconds(160));
        changes.ShouldBe(11);

        clock.Pause();
        var afterPause = changes;
        _time.Advance(TimeSpan.FromSeconds(5));
        changes.ShouldBe(afterPause);
    }

    [Fact]
    public void It_stops_by_itself_at_the_end_of_the_Run()
    {
        var clock = Clock(new LogTime(599_000));
        clock.Play();

        _time.Advance(TimeSpan.FromSeconds(2));

        clock.IsPlaying.ShouldBeFalse();
        clock.Position.ShouldBe(End);
    }

    [Fact]
    public void Playing_from_the_end_starts_again_at_Key_start()
    {
        var clock = Clock(End);

        clock.Play();
        _time.Advance(TimeSpan.FromSeconds(1));

        clock.Position.ShouldBe(new LogTime(10_000));
    }

    [Fact]
    public void Changes_arrive_in_the_context_that_pressed_play()
    {
        var context = new RecordingContext();
        var clock = Clock();
        var seen = 0;
        clock.Changed += (_, _) => seen++;
        SynchronizationContext.SetSynchronizationContext(context);
        try
        {
            clock.Play();
            seen = 0;

            _time.Advance(TimeSpan.FromMilliseconds(48));

            context.Posted.ShouldBe(3);
            seen.ShouldBe(0);
            context.RunPosted();
            seen.ShouldBe(3);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(null);
            clock.Dispose();
        }
    }

    [Fact]
    public void Disposing_a_playing_clock_stops_its_timer()
    {
        var clock = Clock();
        var changes = 0;
        clock.Play();
        clock.Changed += (_, _) => changes++;

        clock.Dispose();
        _time.Advance(TimeSpan.FromSeconds(1));

        changes.ShouldBe(0);
    }

    private sealed class RecordingContext : SynchronizationContext
    {
        private readonly List<(SendOrPostCallback Callback, object? State)> _queue = [];

        public int Posted => _queue.Count;

        public override void Post(SendOrPostCallback d, object? state) => _queue.Add((d, state));

        public void RunPosted()
        {
            foreach (var (callback, state) in _queue)
            {
                callback(state);
            }

            _queue.Clear();
        }
    }
}
