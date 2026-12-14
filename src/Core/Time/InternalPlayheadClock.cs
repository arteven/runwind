namespace Runwind.Core.Time;

/// <summary>
/// The playhead clock that runs on its own, from <see cref="TimeProvider"/>: used when there is no
/// Footage to follow. The position is worked out from the time since play began, so it is exact
/// whenever it is read; the timer only tells listeners when to look. It stops by itself at the end
/// of the Run.
/// </summary>
public sealed class InternalPlayheadClock : IPlayheadClock, IDisposable
{
    /// <summary>How often a playing clock raises <see cref="Changed"/>: about 60 times a second.</summary>
    public static readonly TimeSpan TickInterval = TimeSpan.FromMilliseconds(16);

    private readonly TimeProvider _timeProvider;
    private readonly LogTime _end;
    private readonly Lock _gate = new();
    private long _anchorMilliseconds;
    private long _anchorTimestamp;
    private bool _isPlaying;
    private PlaybackSpeed _speed = PlaybackSpeed.Default;
    private ITimer? _timer;
    private SynchronizationContext? _context;

    /// <param name="start">Where the playhead begins.</param>
    /// <param name="end">The end of the Run. The playhead never goes past it.</param>
    public InternalPlayheadClock(TimeProvider timeProvider, LogTime start, LogTime end)
    {
        _timeProvider = timeProvider;
        _end = end;
        _anchorMilliseconds = start.Clamp(LogTime.Zero, end).Milliseconds;
    }

    public event EventHandler? Changed;

    public LogTime Position
    {
        get
        {
            lock (_gate)
            {
                return PositionLocked();
            }
        }
    }

    public bool IsPlaying
    {
        get
        {
            lock (_gate)
            {
                return _isPlaying;
            }
        }
    }

    public PlaybackSpeed Speed
    {
        get
        {
            lock (_gate)
            {
                return _speed;
            }
        }

        set
        {
            lock (_gate)
            {
                // What has passed so far passed at the old speed.
                _anchorMilliseconds = PositionLocked().Milliseconds;
                _anchorTimestamp = _timeProvider.GetTimestamp();
                _speed = value;
            }
        }
    }

    public void Play()
    {
        lock (_gate)
        {
            if (_isPlaying)
            {
                return;
            }

            if (PositionLocked() >= _end)
            {
                // Playing from the end starts again from Key start.
                _anchorMilliseconds = LogTime.KeyStart.Clamp(LogTime.Zero, _end).Milliseconds;
            }

            _anchorTimestamp = _timeProvider.GetTimestamp();
            _isPlaying = true;
            _context = SynchronizationContext.Current;
            _timer = _timeProvider.CreateTimer(_ => Tick(), null, TickInterval, TickInterval);
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Pause()
    {
        lock (_gate)
        {
            if (!_isPlaying)
            {
                return;
            }

            StopLocked();
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Seek(LogTime position)
    {
        lock (_gate)
        {
            _anchorMilliseconds = position.Clamp(LogTime.Zero, _end).Milliseconds;
            _anchorTimestamp = _timeProvider.GetTimestamp();
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_isPlaying)
            {
                StopLocked();
            }
        }
    }

    // Playing: the position moves with the time since play began. Not playing: where it was left.
    private LogTime PositionLocked()
    {
        if (!_isPlaying)
        {
            return new LogTime(_anchorMilliseconds);
        }

        var elapsed = _timeProvider.GetElapsedTime(_anchorTimestamp);
        return new LogTime(_anchorMilliseconds + (long)(elapsed.TotalMilliseconds * _speed.Rate)).Clamp(LogTime.Zero, _end);
    }

    // Holds the position where it is and stops the timer.
    private void StopLocked()
    {
        _anchorMilliseconds = PositionLocked().Milliseconds;
        _isPlaying = false;
        _timer?.Dispose();
        _timer = null;
    }

    // On a timer thread: stop at the end of the Run, then tell listeners where the UI context can hear it.
    private void Tick()
    {
        SynchronizationContext? context;
        lock (_gate)
        {
            if (!_isPlaying)
            {
                return;
            }

            if (PositionLocked() >= _end)
            {
                StopLocked();
            }

            context = _context;
        }

        if (context is null)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
        else
        {
            context.Post(_ => Changed?.Invoke(this, EventArgs.Empty), null);
        }
    }
}
