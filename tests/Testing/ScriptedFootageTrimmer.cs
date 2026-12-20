using Runwind.Core.Recording;
using Runwind.Core.Time;

namespace Runwind.Testing;

/// <summary>A trimmer a test scripts: every video is as long as it is told to be, and a trim only notes what was asked of it.</summary>
public sealed class ScriptedFootageTrimmer : IFootageTrimmer
{
    /// <summary>How long a video is when it has no length of its own; null makes the length unknown.</summary>
    public FootageTime? Duration { get; set; } = FootageTime.FromSeconds(3600);

    /// <summary>Makes every trim fail with this reason.</summary>
    public string? FailTrim { get; set; }

    /// <summary>Makes every trim throw this, as a locked file does.</summary>
    public Exception? ThrowOnTrim { get; set; }

    /// <summary>The trims asked for: the file and how much of it to keep.</summary>
    public List<(string File, FootageTime Keep)> Trims { get; } = [];

    public Task<FootageTime?> DurationOfAsync(string file, CancellationToken cancellationToken) => Task.FromResult(Duration);

    public Task<TrimResult> TrimAsync(string file, FootageTime keep, CancellationToken cancellationToken)
    {
        if (ThrowOnTrim is { } thrown)
        {
            throw thrown;
        }

        if (FailTrim is { } reason)
        {
            return Task.FromResult<TrimResult>(new TrimResult.Failed(reason));
        }

        Trims.Add((file, keep));
        return Task.FromResult<TrimResult>(new TrimResult.Trimmed());
    }
}
