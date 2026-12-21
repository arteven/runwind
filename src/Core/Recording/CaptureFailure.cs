namespace Runwind.Core.Recording;

/// <summary>
/// Screen capture of the running game didn't start, after the automatic retry. It stays until capture runs again (or the game closes).
/// </summary>
/// <param name="Reason">What the capture engine said, for the tooltip and the diagnostic log.</param>
public sealed record CaptureFailure(string Reason)
{
    /// <summary>The red Screen capture row's line, and the reason of a Run kept without video.</summary>
    public const string DidNotStart = "Screen capture didn't start";
}
