namespace Runwind.Playback.Mpv;

/// <summary>Where the mpv player puts its video.</summary>
public enum MpvVideoOutput
{
    /// <summary>Into a video surface in the window, through <see cref="MpvRenderContext"/>. mpv holds the video until a surface exists.</summary>
    Surface,

    /// <summary>Nowhere: frames are decoded and timed but not shown. For tests and tools with no window.</summary>
    None,
}

/// <param name="LibraryPath">A libmpv file the user set; tried before the usual names. Null for the usual names only.</param>
/// <param name="Output">Where the video goes.</param>
/// <param name="SearchUsualNames">Whether to try the platform's usual libmpv names after <paramref name="LibraryPath"/>. False pins the player to that path.</param>
public sealed record MpvPlayerOptions(
    string? LibraryPath = null,
    MpvVideoOutput Output = MpvVideoOutput.Surface,
    bool SearchUsualNames = true);
