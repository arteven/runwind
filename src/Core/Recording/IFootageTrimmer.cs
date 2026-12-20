using Runwind.Core.Time;

namespace Runwind.Core.Recording;

/// <summary>
/// Cuts the end off a recording and says how long one is. An extension point with one production adapter (ffmpeg, through
/// the process runner, in the Recorder), and a scripted fake for tests.
/// </summary>
public interface IFootageTrimmer
{
    /// <summary>How long the video is; null when it can't be told (no ffmpeg, an unreadable file).</summary>
    Task<FootageTime?> DurationOfAsync(string file, CancellationToken cancellationToken);

    /// <summary>
    /// Cuts the video to its first <paramref name="keep"/> by stream copy, which keeps what is there and re-encodes nothing, and
    /// replaces <paramref name="file"/> with the result. The file is left as it was when this fails.
    /// </summary>
    Task<TrimResult> TrimAsync(string file, FootageTime keep, CancellationToken cancellationToken);
}

/// <summary>What trimming came to. A closed type.</summary>
public abstract record TrimResult
{
    private TrimResult() { }

    public sealed record Trimmed : TrimResult;

    public sealed record Failed(string Reason) : TrimResult;
}
