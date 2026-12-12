using Runwind.ViewModels.Replay;

namespace Runwind.App.Controls.Timeline;

/// <summary>How the two columns of the timeline tell a Tracked lane's rows from the rest.</summary>
internal static class TimelineRowKinds
{
    /// <summary>Whether it is one of the rows under a Tracked player's lane header.</summary>
    public static bool IsUnderLane(this TimelineRowLayout row) => row.Row > TimelineRow.Lane;

    /// <summary>Whether it belongs to an expanded lane, header included.</summary>
    public static bool IsTracked(this TimelineRowLayout row) => row.IsExpanded || row.IsUnderLane();
}
