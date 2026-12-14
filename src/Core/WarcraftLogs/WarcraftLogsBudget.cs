using Microsoft.Extensions.Logging;

namespace Runwind.Core.WarcraftLogs;

/// <summary>The points Warcraft Logs last reported spent this hour. <paramref name="ResetsAt"/> is when the hour's count starts again, when it said.</summary>
public sealed record PointsReading(double Spent, double Limit, DateTimeOffset? ResetsAt);

/// <summary>
/// How the hourly Warcraft Logs points budget stands: the last reading an answer carried, and the
/// waits for the budget to come back. A Log download records both, and the status bar shows them.
/// </summary>
/// <remarks>
/// Raises <see cref="Changed"/> on whatever thread ran the awaiting caller, which is the UI thread
/// for a user action. Never logs anything about the client or the token.
/// </remarks>
public sealed class WarcraftLogsBudget(TimeProvider timeProvider, ILogger<WarcraftLogsBudget> logger)
{
    private readonly Lock _gate = new();
    private readonly List<Waiting> _waits = [];
    private PointsReading? _points;

    public event EventHandler? Changed;

    /// <summary>The last reading, or null when none has come in or its hour is over.</summary>
    public PointsReading? Points
    {
        get
        {
            lock (_gate)
            {
                return _points is { ResetsAt: { } resetsAt } && resetsAt <= timeProvider.GetUtcNow() ? null : _points;
            }
        }
    }

    /// <summary>When the latest of the waits for points ends, or null when nothing is waiting.</summary>
    public DateTimeOffset? ResumesAt
    {
        get
        {
            lock (_gate)
            {
                return _waits.Count == 0 ? null : _waits.Max(wait => wait.ResumesAt);
            }
        }
    }

    /// <summary>Takes what an answer says the budget stands at.</summary>
    public void Record(RateLimit limit)
    {
        var resetsAt = limit.ResetsIn is { } resetsIn ? timeProvider.GetUtcNow() + resetsIn : (DateTimeOffset?)null;
        lock (_gate)
        {
            _points = new PointsReading(limit.PointsSpentThisHour, limit.LimitPerHour, resetsAt);
        }

        logger.LogDebug("Warcraft Logs points: {PointsSpent} of {PointsLimit} spent this hour, resets at {ResetsAt}", limit.PointsSpentThisHour, limit.LimitPerHour, resetsAt);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Notes that a download is waiting for the budget to come back at <paramref name="resumesAt"/>. Dispose when it carries on.</summary>
    public IDisposable Wait(DateTimeOffset resumesAt)
    {
        var wait = new Waiting(this, resumesAt);
        lock (_gate)
        {
            _waits.Add(wait);
        }

        Changed?.Invoke(this, EventArgs.Empty);
        return wait;
    }

    private void End(Waiting wait)
    {
        lock (_gate)
        {
            _waits.Remove(wait);
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    private sealed class Waiting(WarcraftLogsBudget budget, DateTimeOffset resumesAt) : IDisposable
    {
        public DateTimeOffset ResumesAt { get; } = resumesAt;

        public void Dispose() => budget.End(this);
    }
}
