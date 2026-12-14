using Runwind.Core.Footage;

namespace Runwind.Core.Time;

/// <summary>
/// A playhead clock that follows Footage. Until the video is open, what is asked of it (play, seek,
/// step) is remembered and happens once it is.
/// </summary>
public interface IFootagePlayheadClock : IPlayheadClock
{
    /// <summary>
    /// The Run turns out to end at <paramref name="end"/>: the playhead never goes past it from now on.
    /// For a video that was opened before the Run's model was built, which stays open when it is.
    /// </summary>
    void EndAt(LogTime end);

    /// <summary>
    /// The frame on screen, or the one asked for while the player is on its way to it. Unlike
    /// <see cref="IPlayheadClock.Position"/> it is not held inside the Run.
    /// </summary>
    FootageTime VideoPosition { get; }

    /// <summary>How long the video is; null until the player knows.</summary>
    FootageTime? VideoDuration { get; }

    /// <summary>
    /// True when the player refused the <see cref="IPlayheadClock.Speed"/> last sent to it: the video then plays at
    /// another one. <see cref="IPlayheadClock.Changed"/> is raised once the player has answered.
    /// </summary>
    bool IsSpeedRefused { get; }

    /// <summary>
    /// Stops following and leaves the video open in the player, for another clock to take over: this one
    /// says nothing more, and disposing it no longer closes the video.
    /// </summary>
    void LetGo();

    /// <summary>Pauses and shows the next frame.</summary>
    void StepForward();

    /// <summary>Pauses and shows the frame before.</summary>
    void StepBack();

    /// <summary>
    /// Raised, where <see cref="IPlayheadClock.Changed"/> is, when the open video stops working. The playhead holds
    /// where it was, and <see cref="IPlayheadClock.IsPlaying"/> goes on saying whether it was playing, for the clock
    /// that takes over.
    /// </summary>
    event EventHandler<FootageFailedEventArgs>? Failed;
}
