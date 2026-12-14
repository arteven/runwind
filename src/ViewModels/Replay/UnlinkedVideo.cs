using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Runwind.Core.Footage;
using Runwind.Core.Time;

namespace Runwind.ViewModels.Replay;

/// <summary>
/// The video's side of a Resync, or of Footage that waits for its first Sync: the Footage moving on its
/// own, over its whole length, while the timeline runs apart from it. It goes by a clock made over
/// <see cref="Sync.Unlinked"/>, so that the clock's playhead is the video's own time.
/// </summary>
public sealed partial class UnlinkedVideo : ObservableObject, IDisposable
{
    private readonly IFootagePlayheadClock _clock;

    internal UnlinkedVideo(IFootagePlayheadClock clock)
    {
        _clock = clock;
        _clock.Changed += OnClockChanged;
        _clock.Failed += OnClockFailed;
    }

    /// <summary>Raised when the open video stops working.</summary>
    public event EventHandler<FootageFailedEventArgs>? Failed;

    /// <summary>The frame on screen.</summary>
    public FootageTime Position => _clock.VideoPosition;

    /// <summary>"3:26:31.7".</summary>
    public string PositionText => ReplayTime.Video(Position);

    /// <summary>The video's length as <see cref="PositionText"/> writes it, empty while it isn't known: the clock keeps room for it.</summary>
    public string LastPositionText => _clock.VideoDuration is { } duration ? ReplayTime.Video(duration) : string.Empty;

    /// <summary>How far through the video <see cref="Position"/> is, from 0 to 1; 0 while its length isn't known.</summary>
    public double Progress => _clock.VideoDuration is { Milliseconds: > 0 } duration
        ? Math.Clamp((double)Position.Milliseconds / duration.Milliseconds, 0, 1)
        : 0;

    public bool IsPlaying => _clock.IsPlaying;

    /// <summary>True when the player refused the speed last chosen.</summary>
    public bool IsSpeedRefused => _clock.IsSpeedRefused;

    internal void Play()
    {
        // Playing from the end starts again from the start.
        if (_clock.VideoDuration is { } duration && Position.Milliseconds >= duration.Milliseconds)
        {
            SeekTo(new FootageTime(0));
        }

        _clock.Play();
    }

    internal void Pause() => _clock.Pause();

    internal void SetSpeed(PlaybackSpeed speed) => _clock.Speed = speed;

    /// <summary>Moves the video, kept inside it.</summary>
    public void SeekTo(FootageTime time)
    {
        var end = _clock.VideoDuration?.Milliseconds ?? long.MaxValue;
        _clock.Seek(Sync.Unlinked.ToLog(new FootageTime(Math.Clamp(time.Milliseconds, 0, end))));
    }

    /// <summary>A press or drag on the video's scrubber, <paramref name="fraction"/> of the way along.</summary>
    public void SeekToFraction(double fraction)
    {
        if (_clock.VideoDuration is { } duration)
        {
            SeekTo(new FootageTime((long)Math.Round(duration.Milliseconds * Math.Clamp(fraction, 0, 1))));
        }
    }

    internal void SeekBy(TimeSpan by) => SeekTo(new FootageTime(Position.Milliseconds + (long)by.TotalMilliseconds));

    [RelayCommand]
    private void TogglePlay()
    {
        if (IsPlaying)
        {
            Pause();
        }
        else
        {
            Play();
        }
    }

    [RelayCommand]
    private void StepBack() => _clock.StepBack();

    [RelayCommand]
    private void StepForward() => _clock.StepForward();

    /// <summary>Stops moving the video and leaves it open, for the clock that follows it next.</summary>
    internal void LetGo()
    {
        Unsubscribe();
        _clock.LetGo();
    }

    /// <summary>Closes the video.</summary>
    public void Dispose()
    {
        Unsubscribe();
        (_clock as IDisposable)?.Dispose();
    }

    private void Unsubscribe()
    {
        _clock.Changed -= OnClockChanged;
        _clock.Failed -= OnClockFailed;
    }

    private void OnClockChanged(object? sender, EventArgs e)
    {
        OnPropertyChanged(nameof(Position));
        OnPropertyChanged(nameof(PositionText));
        OnPropertyChanged(nameof(LastPositionText));
        OnPropertyChanged(nameof(Progress));
        OnPropertyChanged(nameof(IsPlaying));
        OnPropertyChanged(nameof(IsSpeedRefused));
    }

    private void OnClockFailed(object? sender, FootageFailedEventArgs e) => Failed?.Invoke(this, e);
}
