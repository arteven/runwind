using Runwind.Core.Time;

namespace Runwind.Testing;

/// <summary>
/// A playhead clock a test drives by hand: it moves only when the test says so, and
/// <see cref="Changed"/> is raised only by <see cref="Advance"/> and by the calls a user makes.
/// </summary>
public sealed class ScriptedPlayheadClock(LogTime start, LogTime end) : IPlayheadClock, IDisposable
{
    public LogTime Position { get; private set; } = start;

    public bool IsPlaying { get; private set; }

    /// <summary>Kept as set. It doesn't change what <see cref="Advance"/> moves by.</summary>
    public PlaybackSpeed Speed { get; set; } = PlaybackSpeed.Default;

    /// <summary>True once the screen that used it let it go.</summary>
    public bool IsDisposed { get; private set; }

    public event EventHandler? Changed;

    public void Play()
    {
        IsPlaying = true;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Pause()
    {
        IsPlaying = false;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Seek(LogTime position)
    {
        Position = position.Clamp(LogTime.Zero, end);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Moves a playing clock on by <paramref name="by"/> (stopping at the end) and raises <see cref="Changed"/>, as a tick would.</summary>
    public void Advance(TimeSpan by)
    {
        Position = (Position + by).Clamp(LogTime.Zero, end);
        if (Position >= end)
        {
            IsPlaying = false;
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>How many listeners <see cref="Changed"/> has, to check a screen let go of it.</summary>
    public int ListenerCount => Changed?.GetInvocationList().Length ?? 0;

    public void Dispose() => IsDisposed = true;
}

/// <summary>Makes <see cref="ScriptedPlayheadClock"/>s for any source and keeps them, so a test can drive the one a screen got.</summary>
public sealed class ScriptedPlayheadClockFactory : IPlayheadClockFactory
{
    public List<ScriptedPlayheadClock> Clocks { get; } = [];

    public bool Handles(PlayheadSource source) => true;

    public IPlayheadClock Create(PlayheadSource source, LogTime start, LogTime end)
    {
        var clock = new ScriptedPlayheadClock(start, end);
        Clocks.Add(clock);
        return clock;
    }
}
