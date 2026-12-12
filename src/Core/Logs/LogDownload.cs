using Runwind.Core.WarcraftLogs;

namespace Runwind.Core.Logs;

/// <summary>
/// How far a Log download is: <paramref name="Done"/> of <paramref name="Total"/> requests answered.
/// <paramref name="ResumesAt"/> is set while the download waits for the Warcraft Logs points budget, and says when it carries on.
/// </summary>
public readonly record struct LogProgress(int Done, int Total, DateTimeOffset? ResumesAt = null);

/// <summary>What downloading a Log came to. A closed type; nothing is kept unless it is <see cref="Downloaded"/>.</summary>
public abstract record LogDownloadResult
{
    private LogDownloadResult() { }

    /// <summary>Every response of the Log, and the locator that names the fight it matched.</summary>
    public sealed record Downloaded(LogLocator Resolved, IReadOnlyList<LogFile> Files) : LogDownloadResult;

    /// <summary>The report has no fight that is this Run.</summary>
    public sealed record Mismatched(IReadOnlyList<LogDifference> Differences) : LogDownloadResult;

    /// <summary>The report is private.</summary>
    public sealed record Private : LogDownloadResult;

    /// <summary>The host knows no such report.</summary>
    public sealed record NotFound : LogDownloadResult;

    /// <summary>The host kept limiting requests after the download had waited for it several times. <paramref name="ResetsIn"/> is how long it last said, when it said.</summary>
    public sealed record RateLimited(TimeSpan? ResetsIn) : LogDownloadResult;

    /// <summary>The host refused Runwind's API client.</summary>
    public sealed record CredentialsRejected : LogDownloadResult;

    /// <summary>No usable answer: offline, a timeout or a server error.</summary>
    public sealed record Unavailable(string Reason) : LogDownloadResult;

    /// <summary>The host answered with something Runwind can't read.</summary>
    public sealed record Unreadable(string Reason) : LogDownloadResult;
}
