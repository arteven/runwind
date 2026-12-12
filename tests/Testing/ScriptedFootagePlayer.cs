using Runwind.Core.Footage;
using Runwind.Core.Time;

namespace Runwind.Testing;

/// <summary>
/// A Footage player that plays no video: tests script what it knows (<see cref="AddFootage"/>), when
/// it fails (<see cref="UnavailableReason"/>, <see cref="FailFootage"/>) and how playback moves
/// (<see cref="Advance"/>). It keeps to the same contract as the mpv player: exact seeks, one-frame
/// steps, and a position that is only ever a whole millisecond.
/// </summary>
public sealed class ScriptedFootagePlayer : IFootagePlayer
{
    private readonly Dictionary<FootageSource, (FootageTime Duration, double FramesPerSecond)> _footage = [];
    private (FootageTime Duration, double FramesPerSecond)? _open;
    private long _positionMs;
    private bool _playing;

    /// <summary>While set, every command returns <see cref="FootagePlayerResult.PlayerUnavailable"/> (libmpv missing).</summary>
    public string? UnavailableReason { get; set; }

    /// <summary>How far from the target a seek lands: a stream's timestamps can put a frame a millisecond early.</summary>
    public TimeSpan SeekError { get; set; }

    /// <summary>While set, setting a speed fails with this and the video keeps the speed it had.</summary>
    public string? SpeedFailureReason { get; set; }

    public FootageTime Position => new(_positionMs);

    public FootageTime? Duration => _open?.Duration;

    public bool IsPlaying => _open is not null && _playing;

    /// <summary>The speed last set, kept from one video to the next, as mpv keeps it.</summary>
    public PlaybackSpeed Speed { get; private set; } = PlaybackSpeed.Default;

    public event EventHandler? StateChanged;

    public event EventHandler<FootageFailedEventArgs>? FootageFailed;

    /// <summary>Makes <paramref name="source"/> openable. Anything else fails to open, like a file that isn't there.</summary>
    public void AddFootage(FootageSource source, FootageTime duration, double framesPerSecond = 30) =>
        _footage[source] = (duration, framesPerSecond);

    /// <summary>The open Footage fails, as when a stream drops: it closes and <see cref="FootageFailed"/> is raised.</summary>
    public void FailFootage(string reason)
    {
        _open = null;
        _playing = false;
        FootageFailed?.Invoke(this, new FootageFailedEventArgs(reason));
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Lets playback run for <paramref name="elapsed"/>: the position moves on while playing, and stops at the end.</summary>
    public void Advance(TimeSpan elapsed)
    {
        if (!IsPlaying)
        {
            return;
        }

        var end = _open!.Value.Duration.Milliseconds;
        _positionMs = Math.Min(end, _positionMs + (long)(elapsed.TotalMilliseconds * Speed.Rate));
        if (_positionMs == end)
        {
            _playing = false;
        }

        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    public Task<FootagePlayerResult> OpenAsync(FootageSource source, CancellationToken cancellationToken)
    {
        if (UnavailableReason is not null)
        {
            return Result(new FootagePlayerResult.PlayerUnavailable(UnavailableReason));
        }

        _open = null;
        _playing = false;
        _positionMs = 0;
        if (!_footage.TryGetValue(source, out var footage))
        {
            return Result(new FootagePlayerResult.Failed("The video could not be played: loading failed."));
        }

        _open = footage;
        StateChanged?.Invoke(this, EventArgs.Empty);
        return Result(new FootagePlayerResult.Done(Position));
    }

    public Task<FootagePlayerResult> CloseAsync(CancellationToken cancellationToken)
    {
        _open = null;
        _playing = false;
        _positionMs = 0;
        StateChanged?.Invoke(this, EventArgs.Empty);
        return Result(new FootagePlayerResult.Done(Position));
    }

    public Task<FootagePlayerResult> PlayAsync(CancellationToken cancellationToken) => Command(() => _playing = true);

    public Task<FootagePlayerResult> PauseAsync(CancellationToken cancellationToken) => Command(() => _playing = false);

    public Task<FootagePlayerResult> SetSpeedAsync(PlaybackSpeed speed, CancellationToken cancellationToken) =>
        SpeedFailureReason is { } reason && UnavailableReason is null && _open is not null
            ? Result(new FootagePlayerResult.Failed(reason))
            : Command(() => Speed = speed);

    public Task<FootagePlayerResult> SeekAsync(FootageTime target, CancellationToken cancellationToken) =>
        Command(() => _positionMs = Math.Clamp(target.Milliseconds + (long)SeekError.TotalMilliseconds, 0, _open!.Value.Duration.Milliseconds));

    public Task<FootagePlayerResult> StepForwardAsync(CancellationToken cancellationToken) => Step(+1);

    public Task<FootagePlayerResult> StepBackAsync(CancellationToken cancellationToken) => Step(-1);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private Task<FootagePlayerResult> Step(int frames) => Command(() =>
    {
        var (duration, framesPerSecond) = _open!.Value;
        var lastFrame = (long)Math.Ceiling(duration.Milliseconds * framesPerSecond / 1000) - 1;
        var frame = Math.Clamp((long)Math.Round(_positionMs * framesPerSecond / 1000) + frames, 0, lastFrame);
        _positionMs = (long)Math.Round(frame * 1000 / framesPerSecond);
        _playing = false;
    });

    // The commands that need open Footage: pausing, seeking, stepping.
    private Task<FootagePlayerResult> Command(Action apply)
    {
        if (UnavailableReason is not null)
        {
            return Result(new FootagePlayerResult.PlayerUnavailable(UnavailableReason));
        }

        if (_open is null)
        {
            return Result(new FootagePlayerResult.NoFootage());
        }

        apply();
        StateChanged?.Invoke(this, EventArgs.Empty);
        return Result(new FootagePlayerResult.Done(Position));
    }

    private static Task<FootagePlayerResult> Result(FootagePlayerResult result) => Task.FromResult(result);
}
