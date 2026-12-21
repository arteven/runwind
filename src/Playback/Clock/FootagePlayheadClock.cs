using Microsoft.Extensions.Logging;
using Runwind.Core.Footage;
using Runwind.Core.Time;

namespace Runwind.Playback.Clock;

/// <summary>
/// The playhead clock that follows the video in the Footage player, through a <see cref="Sync"/>.
/// The player reports its position now and then; in between, the playhead moves on from the last one
/// by the time that has passed, times the <see cref="Speed"/>, so that it moves smoothly.
/// </summary>
/// <remarks>
/// <para>
/// What the user asks for shows at once: until the player has settled (or the video is even open),
/// the playhead stays where it was put and <see cref="IsPlaying"/> says what was asked. Commands go to
/// the player one after another, in the order asked.
/// </para>
/// <para>
/// A video that ends before the Run does (a partial Recording, after capture stopped mid-key) doesn't end the playhead: it runs on along
/// the Log, on the time provider's clock, from where the video ends. Seeking back into the video, or playing from there, hands it back.
/// </para>
/// <para>
/// Its events arrive in the context it was made in, the UI thread's: the player raises its own on
/// another thread.
/// </para>
/// </remarks>
public sealed class FootagePlayheadClock : IFootagePlayheadClock, IDisposable
{
    /// <summary>How often a playing clock raises <see cref="Changed"/>: about 60 times a second.</summary>
    public static readonly TimeSpan TickInterval = TimeSpan.FromMilliseconds(16);

    /// <summary>
    /// How far the playhead runs on past the last position the player reported. A video that stops
    /// (a stream buffering) stops the playhead with it.
    /// </summary>
    public static readonly TimeSpan MaxExtrapolation = TimeSpan.FromMilliseconds(500);

    // A seek that lands this close to its target is on it: the difference is how the stream counts time.
    private const long SeekToleranceMs = 3;

    // A video that stopped this close to its end has ended.
    private const long EndToleranceMs = 250;

    private readonly IFootagePlayer _player;
    private readonly TimeProvider _timeProvider;
    private readonly Sync _sync;
    private readonly ILogger<FootagePlayheadClock> _logger;
    private readonly SynchronizationContext? _context = SynchronizationContext.Current;
    private readonly Lock _gate = new();

    // The end of the Run: the playhead never goes past it.
    private LogTime _end;

    private bool _open;
    private bool _failed;
    private bool _disposed;
    private bool _wantsPlaying;
    private PlaybackSpeed _speed = PlaybackSpeed.Default;
    private bool _speedRefused;

    // Where the playhead is put while it doesn't follow the video: before it is open, while commands
    // are on their way, and after it failed.
    private LogTime _held;

    // The video as last reported.
    private FootageTime _video;
    private long _videoStamp;
    private bool _videoPlaying;

    // Past the end of the video the playhead runs along the Log by itself, from _runOutBase as it stood at _runOutStamp.
    private bool _runOut;
    private LogTime _runOutBase;
    private long _runOutStamp;
    private bool _runOutPlaying;

    private int _pending;
    private int _latestSeek;
    private FootageTime? _sought;
    private int _stepsBeforeOpen;
    private Task _commands = Task.CompletedTask;
    private ITimer? _timer;

    /// <param name="opened">Completes when the video is open in <paramref name="player"/>, or can't be.</param>
    /// <param name="start">Where the playhead begins.</param>
    /// <param name="end">The end of the Run. The playhead never goes past it.</param>
    public FootagePlayheadClock(
        IFootagePlayer player,
        TimeProvider timeProvider,
        Sync sync,
        Task<FootageOpenOutcome> opened,
        LogTime start,
        LogTime end,
        ILogger<FootagePlayheadClock> logger)
    {
        _player = player;
        _timeProvider = timeProvider;
        _sync = sync;
        _end = end;
        _logger = logger;
        _held = start.Clamp(LogTime.Zero, end);
        _player.StateChanged += OnPlayerStateChanged;
        _player.FootageFailed += OnPlayerFootageFailed;
        _ = StartWhenOpenAsync(opened);
    }

    public event EventHandler? Changed;

    public event EventHandler<FootageFailedEventArgs>? Failed;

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
                return IsPlayingLocked();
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
                if (_disposed || value == _speed)
                {
                    return;
                }

                // Held where it is while the player is told, so that it doesn't jump.
                _held = PositionLocked();
                _wantsPlaying = IsPlayingLocked();
                if (_runOut)
                {
                    _runOutBase = _held;
                    _runOutStamp = _timeProvider.GetTimestamp();
                }

                _speed = value;
                _speedRefused = false;
            }

            if (IsOpen)
            {
                SendSpeed();
            }
        }
    }

    public bool IsSpeedRefused
    {
        get
        {
            lock (_gate)
            {
                return _speedRefused;
            }
        }
    }

    public FootageTime VideoPosition
    {
        get
        {
            lock (_gate)
            {
                return _runOut ? _sync.ToFootage(PositionLocked()) : Following ? VideoLocked() : _sync.ToFootage(_held);
            }
        }
    }

    public FootageTime? VideoDuration => _player.Duration;

    public void Play()
    {
        bool restart;
        var runsOut = false;
        lock (_gate)
        {
            if (_disposed || _failed || IsPlayingLocked())
            {
                return;
            }

            _held = PositionLocked();
            _wantsPlaying = true;
            // Playing from the end starts again from Key start.
            restart = _held >= _end;
            if (restart)
            {
                _held = LogTime.KeyStart.Clamp(LogTime.Zero, _end);
            }

            // From past the end of the video there is nothing for the player to play: the Log goes on by itself.
            if (IsPastVideoLocked(_held))
            {
                BeginRunOutLocked(_held, playing: true);
                runsOut = true;
            }
            else
            {
                _runOut = false;
            }
        }

        if (runsOut)
        {
            if (restart && IsOpen)
            {
                SendSeek();
            }
        }
        else if (IsOpen)
        {
            if (restart)
            {
                SendSeek();
            }

            Send(token => _player.PlayAsync(token));
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Pause()
    {
        var pausedRunOut = false;
        lock (_gate)
        {
            if (_disposed || !IsPlayingLocked())
            {
                return;
            }

            _held = PositionLocked();
            _wantsPlaying = false;
            if (_runOut)
            {
                // The player is at the end of its video already: only the Log was running.
                _runOutBase = _held;
                _runOutPlaying = false;
                UpdateTimerLocked();
                pausedRunOut = true;
            }
        }

        if (IsOpen && !pausedRunOut)
        {
            Send(token => _player.PauseAsync(token));
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Seek(LogTime position)
    {
        bool resume;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            var wasPlaying = IsPlayingLocked();
            _held = position.Clamp(LogTime.Zero, _end);
            if (IsPastVideoLocked(_held))
            {
                // Held past the end of the video, where it runs on if it was running.
                BeginRunOutLocked(_held, wasPlaying);
                resume = false;
            }
            else
            {
                // Back inside the video: the player takes over, and plays on if the Log was running by itself.
                resume = _runOut && _runOutPlaying;
                if (_runOut)
                {
                    _runOut = false;
                    _wantsPlaying = resume;
                    UpdateTimerLocked();
                }
            }
        }

        if (IsOpen)
        {
            SendSeek();
            if (resume)
            {
                Send(token => _player.PlayAsync(token));
            }
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void EndAt(LogTime end)
    {
        lock (_gate)
        {
            _end = end;
            _held = _held.Clamp(LogTime.Zero, end);
        }
    }

    public void StepForward() => Step(+1);

    public void StepBack() => Step(-1);

    /// <summary>Stops following and closes the video.</summary>
    public void Dispose()
    {
        if (StopFollowing())
        {
            // Asked for at once, ahead of anything the next clock asks of the same player.
            _ = CloseAsync();
        }
    }

    public void LetGo()
    {
        bool pause;
        lock (_gate)
        {
            // A pause still waiting its turn would be dropped with the rest, and the video left playing.
            pause = _open && !_failed && !IsPlayingLocked() && _player.IsPlaying;
        }

        if (StopFollowing() && pause)
        {
            _ = _player.PauseAsync(CancellationToken.None);
        }
    }

    // False when it had already stopped.
    private bool StopFollowing()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return false;
            }

            _disposed = true;
            UpdateTimerLocked();
        }

        _player.StateChanged -= OnPlayerStateChanged;
        _player.FootageFailed -= OnPlayerFootageFailed;
        return true;
    }

    private bool IsOpen
    {
        get
        {
            lock (_gate)
            {
                return _open && !_failed && !_disposed;
            }
        }
    }

    private async Task StartWhenOpenAsync(Task<FootageOpenOutcome> opened)
    {
        try
        {
            if (await opened is not FootageOpenOutcome.Ready)
            {
                return;
            }
        }
        catch (OperationCanceledException)
        {
            // Left, or another video was chosen: there is nothing to follow.
            return;
        }

        int steps;
        bool play;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            play = _wantsPlaying;
            _open = true;
            steps = _stepsBeforeOpen;
            _stepsBeforeOpen = 0;
        }

        // The player may still be at the speed an earlier video was left at.
        SendSpeed();
        SendSeek();
        for (var i = 0; i < Math.Abs(steps); i++)
        {
            SendStep(Math.Sign(steps));
        }

        if (play)
        {
            Send(token => _player.PlayAsync(token));
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void Step(int frames)
    {
        var stoppedRunningOn = false;
        lock (_gate)
        {
            if (_disposed || _failed)
            {
                return;
            }

            _held = PositionLocked();
            _wantsPlaying = false;
            if (_runOut)
            {
                // Past the end of the video there is no frame to step to: the Log stops where it is.
                _runOutBase = _held;
                _runOutPlaying = false;
                UpdateTimerLocked();
                stoppedRunningOn = true;
            }
            else if (!_open)
            {
                _stepsBeforeOpen += frames;
            }
        }

        if (!stoppedRunningOn && IsOpen)
        {
            SendStep(frames);
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void SendSpeed()
    {
        var speed = Speed;
        Send(async token =>
        {
            var taken = false;
            try
            {
                var result = await _player.SetSpeedAsync(speed, token);
                taken = result is not FootagePlayerResult.Failed;
                return result;
            }
            finally
            {
                lock (_gate)
                {
                    _speedRefused = !taken;
                }
            }
        });
    }

    private void SendStep(int frames) =>
        Send(token => frames > 0 ? _player.StepForwardAsync(token) : _player.StepBackAsync(token));

    // Sends the player to where the playhead is held. Of the seeks still waiting only the last is sent.
    private void SendSeek()
    {
        FootageTime target;
        int seek;
        lock (_gate)
        {
            target = _sync.ToFootage(_held);
            _sought = target;
            seek = ++_latestSeek;
        }

        Send(token => seek == _latestSeek
            ? _player.SeekAsync(target, token)
            : Task.FromResult<FootagePlayerResult>(new FootagePlayerResult.Done(target)));
    }

    // Counted at once, so that the playhead holds; then run after the commands before it.
    private void Send(Func<CancellationToken, Task<FootagePlayerResult>> command)
    {
        Task previous;
        var done = new TaskCompletionSource();
        lock (_gate)
        {
            _pending++;
            UpdateTimerLocked();
            previous = _commands;
            _commands = done.Task;
        }

        _ = RunAsync(previous, command, done);
    }

    private async Task RunAsync(Task previous, Func<CancellationToken, Task<FootagePlayerResult>> command, TaskCompletionSource done)
    {
        await previous;
        try
        {
            if (IsOpen && await command(CancellationToken.None) is FootagePlayerResult.Failed failed)
            {
                _logger.LogWarning("The Footage player failed a command: {Reason}", failed.Reason);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "A command to the Footage player failed");
        }
        finally
        {
            lock (_gate)
            {
                if (--_pending == 0 && _open && !_failed)
                {
                    FollowVideoLocked();
                }

                UpdateTimerLocked();
            }

            done.SetResult();
        }

        if (!_disposed)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private async Task CloseAsync()
    {
        try
        {
            await _player.CloseAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Closing the Footage failed");
        }
    }

    // On the player's thread.
    private void OnPlayerStateChanged(object? sender, EventArgs e)
    {
        bool pastTheEnd;
        lock (_gate)
        {
            // While commands are on their way the playhead shows where it was asked to be.
            if (_disposed || _failed || !_open || _pending > 0)
            {
                return;
            }

            var wasPlaying = _videoPlaying;
            FollowVideoLocked();
            if (wasPlaying && !_videoPlaying && !_runOut && VideoEndedLocked())
            {
                // The video ran out before the Run did: the playhead goes on along the Log from where the video ends.
                BeginRunOutLocked(_sync.ToLog(_player.Duration!.Value), playing: true);
            }

            UpdateTimerLocked();
            pastTheEnd = IsPlayingLocked() && PositionLocked() >= _end;
        }

        Post(() =>
        {
            if (pastTheEnd)
            {
                Pause();
            }

            Changed?.Invoke(this, EventArgs.Empty);
        });
    }

    // On the player's thread.
    private void OnPlayerFootageFailed(object? sender, FootageFailedEventArgs e)
    {
        lock (_gate)
        {
            if (_disposed || _failed || !_open)
            {
                return;
            }

            // Held where it was, and still asked to play if it was: whoever takes over goes on from both.
            _held = PositionLocked();
            _wantsPlaying = IsPlayingLocked();
            _runOut = false;
            _failed = true;
            UpdateTimerLocked();
        }

        Post(() =>
        {
            Changed?.Invoke(this, EventArgs.Empty);
            Failed?.Invoke(this, e);
        });
    }

    private void Tick()
    {
        bool atTheEnd;
        lock (_gate)
        {
            if (_timer is null)
            {
                return;
            }

            atTheEnd = PositionLocked() >= _end;
        }

        Post(() =>
        {
            if (atTheEnd)
            {
                Pause();
            }

            Changed?.Invoke(this, EventArgs.Empty);
        });
    }

    private void Post(Action raise)
    {
        if (_context is null)
        {
            Raise();
        }
        else
        {
            _context.Post(_ => Raise(), null);
        }

        void Raise()
        {
            // A clock left behind says nothing more.
            if (!_disposed)
            {
                raise();
            }
        }
    }

    private void FollowVideoLocked()
    {
        var position = _player.Position;
        _video = _sought is { } sought && Math.Abs(position.Milliseconds - sought.Milliseconds) <= SeekToleranceMs ? sought : position;
        _videoStamp = _timeProvider.GetTimestamp();
        _videoPlaying = _player.IsPlaying;
        _wantsPlaying = _videoPlaying;
    }

    private bool Following => _open && !_failed && _pending == 0;

    private bool IsPlayingLocked() => _runOut ? _runOutPlaying : Following ? _videoPlaying : _wantsPlaying;

    private LogTime PositionLocked()
    {
        return _runOut ? RunOutLocked() : Following ? _sync.ToLog(VideoLocked()).Clamp(LogTime.Zero, _end) : _held;
    }

    // The video has stopped at its end, and the Run goes on after it.
    private bool VideoEndedLocked() =>
        _player.Duration is { } duration
        && _video.Milliseconds >= duration.Milliseconds - EndToleranceMs
        && _sync.ToLog(duration) < _end;

    // The playhead is past the last frame of the video, which is known and ends before the Run does.
    private bool IsPastVideoLocked(LogTime position) =>
        _open && !_failed && _player.Duration is { } duration
        && _sync.ToFootage(position).Milliseconds >= duration.Milliseconds
        && _sync.ToLog(duration) < _end;

    private void BeginRunOutLocked(LogTime from, bool playing)
    {
        _runOut = true;
        _runOutBase = from.Clamp(LogTime.Zero, _end);
        _runOutStamp = _timeProvider.GetTimestamp();
        _runOutPlaying = playing;
        _wantsPlaying = playing;
        UpdateTimerLocked();
    }

    private LogTime RunOutLocked()
    {
        if (!_runOutPlaying)
        {
            return _runOutBase;
        }

        var since = _timeProvider.GetElapsedTime(_runOutStamp);
        return (_runOutBase + TimeSpan.FromMilliseconds(since.TotalMilliseconds * _speed.Rate)).Clamp(LogTime.Zero, _end);
    }

    // Where the video is: the last position reported, moved on by the time since while it plays.
    private FootageTime VideoLocked()
    {
        if (!_videoPlaying)
        {
            return _video;
        }

        var since = _timeProvider.GetElapsedTime(_videoStamp);
        return new FootageTime(_video.Milliseconds + (long)(Math.Min(since.TotalMilliseconds, MaxExtrapolation.TotalMilliseconds) * _speed.Rate));
    }

    // Ticks only while the playhead can move by itself.
    private void UpdateTimerLocked()
    {
        var moving = !_disposed && (_runOut ? _runOutPlaying : Following && _videoPlaying);
        if (moving)
        {
            _timer ??= _timeProvider.CreateTimer(_ => Tick(), null, TickInterval, TickInterval);
        }
        else
        {
            _timer?.Dispose();
            _timer = null;
        }
    }
}
