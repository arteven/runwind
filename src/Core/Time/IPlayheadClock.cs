namespace Runwind.Core.Time;

/// <summary>
/// The Replay's playhead: where in the Run the viewer is, and whether it is moving. ViewModels bind
/// to this and never to the Footage player. It runs on its own (the internal clock) or follows the
/// video (see <see cref="IFootagePlayheadClock"/>).
/// </summary>
public interface IPlayheadClock
{
    LogTime Position { get; }

    bool IsPlaying { get; }

    /// <summary>How fast a playing playhead moves. 1× until it is set. Setting it doesn't move the playhead.</summary>
    PlaybackSpeed Speed { get; set; }

    void Play();

    void Pause();

    /// <summary>Moves the playhead, kept inside the Run. Playing carries on from there.</summary>
    void Seek(LogTime position);

    /// <summary>
    /// Raised when the playhead starts, stops or jumps, and on every tick while it plays. It arrives
    /// in the context that called <see cref="Play"/>, which is the UI thread for a user action.
    /// </summary>
    event EventHandler? Changed;
}
