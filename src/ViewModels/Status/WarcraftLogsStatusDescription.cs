using System.Globalization;
using Runwind.Core.WarcraftLogs;

namespace Runwind.ViewModels.Status;

/// <summary>A component's state in words: the line it gets, and an optional detail for its tooltip.</summary>
public sealed record StatusDescription(StatusState State, string Summary, string? Detail = null)
{
    /// <summary>
    /// The Warcraft Logs line of the status list: the connection and, once connected, the points. While a
    /// download waits for the points to come back the line is amber with the time it resumes.
    /// </summary>
    public static StatusDescription Of(WarcraftLogsStatus status, WarcraftLogsBudget budget, TimeProvider timeProvider)
    {
        var description = Of(status);
        if (status is not WarcraftLogsStatus.Connected)
        {
            return description;
        }

        var points = budget.Points;
        if (budget.ResumesAt is { } resumesAt)
        {
            return new(
                StatusState.Warning,
                $"Points used up · resumes {ClockText.Of(resumesAt, timeProvider)}",
                points is null ? null : $"{Count(points.Limit)} of {Count(points.Limit)} points spent this hour");
        }

        return points is null ? description : description with { Summary = $"Connected · {Count(points.Spent)}/{Count(points.Limit)} points this hour" };
    }

    // Whole points read cleaner than 212.0; a tenth is as fine as Warcraft Logs reports.
    private static string Count(double points) => Math.Round(points, 1).ToString("0.#", CultureInfo.InvariantCulture);

    public static StatusDescription Of(WarcraftLogsStatus status) => status switch
    {
        WarcraftLogsStatus.NotConnected => new(StatusState.Warning, "Not connected"),
        WarcraftLogsStatus.Checking => new(StatusState.Busy, "Checking"),
        WarcraftLogsStatus.Connected => new(StatusState.Ok, "Connected"),
        WarcraftLogsStatus.Rejected rejected => new(StatusState.Error, "Warcraft Logs rejected the API client", rejected.Reason),
        WarcraftLogsStatus.Unavailable unavailable => new(StatusState.Warning, "Can't check right now", unavailable.Reason),
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, "Unhandled Warcraft Logs status"),
    };
}
