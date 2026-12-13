using Runwind.Core.Time;

namespace Runwind.Core.Footage;

/// <summary>
/// Plays one piece of Footage: the seam between Runwind and a video player (mpv in production).
/// </summary>
/// <remarks>
/// <para>
/// Positions are <see cref="FootageTime"/>, counted from 0 at the start of the video. They are exact:
/// <see cref="SeekAsync"/> lands on the requested time, and a step moves one frame. Each command
/// finishes once the player has settled, so the position it returns is the one the viewer sees.
/// </para>
/// <para>
/// Events are raised on the player's own thread, not the UI thread. The playhead clock moves them
/// onto the UI thread: ViewModels bind to that clock, never to this player.
/// </para>
/// <para>Only one command runs at a time: a second waits for the first.</para>
/// </remarks>
public interface IFootagePlayer : IAsyncDisposable
{
    /// <summary>Where the video is now. <c>0</c> until Footage is open.</summary>
    FootageTime Position { get; }

    /// <summary>The length of the open Footage, or null while it is unknown (nothing open, or a stream not yet measured).</summary>
    FootageTime? Duration { get; }

    bool IsPlaying { get; }

    /// <summary>Raised when <see cref="Position"/>, <see cref="Duration"/> or <see cref="IsPlaying"/> changes.</summary>
    event EventHandler? StateChanged;

    /// <summary>
    /// Raised when the open Footage fails while it is open: the file is unreadable, or a stream drops or stops
    /// before its end. The position stays where it got to. An open that fails also returns <see cref="FootagePlayerResult.Failed"/>.
    /// </summary>
    event EventHandler<FootageFailedEventArgs>? FootageFailed;

    /// <summary>Opens Footage, paused at the start. Replaces any Footage already open.</summary>
    Task<FootagePlayerResult> OpenAsync(FootageSource source, CancellationToken cancellationToken);

    /// <summary>
    /// Lets go of the open Footage, so nothing plays or downloads. With nothing open it does nothing,
    /// and it never starts a player that was not running.
    /// </summary>
    Task<FootagePlayerResult> CloseAsync(CancellationToken cancellationToken);

    Task<FootagePlayerResult> PlayAsync(CancellationToken cancellationToken);

    Task<FootagePlayerResult> PauseAsync(CancellationToken cancellationToken);

    /// <summary>Sets how fast the open Footage plays, its sound keeping its pitch. It holds until set again.</summary>
    Task<FootagePlayerResult> SetSpeedAsync(PlaybackSpeed speed, CancellationToken cancellationToken);

    /// <summary>Jumps to exactly <paramref name="target"/> and leaves playing or paused as it was. The target is clamped to the video.</summary>
    Task<FootagePlayerResult> SeekAsync(FootageTime target, CancellationToken cancellationToken);

    /// <summary>Moves one frame forward and pauses.</summary>
    Task<FootagePlayerResult> StepForwardAsync(CancellationToken cancellationToken);

    /// <summary>Moves one frame back and pauses.</summary>
    Task<FootagePlayerResult> StepBackAsync(CancellationToken cancellationToken);
}

/// <summary>Why the open Footage stopped working.</summary>
public sealed class FootageFailedEventArgs(string reason) : EventArgs
{
    public string Reason { get; } = reason;
}
