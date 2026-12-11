using Runwind.Core.WarcraftLogs;

namespace Runwind.ViewModels.Status;

/// <summary>A component's state in words: the line it gets, and an optional detail for its tooltip.</summary>
public sealed record StatusDescription(StatusState State, string Summary, string? Detail = null)
{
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
