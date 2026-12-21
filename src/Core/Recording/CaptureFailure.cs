namespace Runwind.Core.Recording;

/// <summary>
/// Screen capture of the running game isn't working: it didn't start (after the automatic retry), or it stopped during a key.
/// It stays until capture runs again (or the game closes).
/// </summary>
/// <param name="Reason">What the capture engine said, for the tooltip and the diagnostic log.</param>
/// <param name="Summary">The red Screen capture row's line: <see cref="DidNotStart"/> or <see cref="Stopped"/>.</param>
public sealed record CaptureFailure(string Reason, string Summary = CaptureFailure.DidNotStart)
{
    /// <summary>The red Screen capture row's line when capture never got to frames, and the reason of a Run kept without video.</summary>
    public const string DidNotStart = "Screen capture didn't start";

    /// <summary>The red Screen capture row's line when capture ended or stalled during a key: the video was kept up to there.</summary>
    public const string Stopped = "Screen capture stopped";

    /// <summary>The reason a Run's video is partial when capture stopped during its key. What the engine said goes to the log.</summary>
    public const string StoppedReason = "capture stopped";
}
