using System.Globalization;
using Runwind.Core.Time;

namespace Runwind.ViewModels.Replay;

/// <summary>What the Sync status icon says: whether the alignment of video and timeline can be trusted.</summary>
/// <param name="IsEstimated">True for the amber estimate; false for a Sync the user set.</param>
public sealed record SyncStatus(bool IsEstimated, string Title, string Detail)
{
    internal static SyncStatus Of(Sync sync) => sync.Origin == SyncOrigin.Estimated
        ? new(true, "Sync estimated", "From the Raider.IO offset − 1.7 s. Check that the video shows countdown “1” at −0:01.")
        : new(false, "Synced by you", $"Video {VideoTime(sync.Anchor.Footage)} = timeline {ReplayTime.Clock(sync.Anchor.Log)}.");

    // "3:16:35.3": a time in the video, which starts at 0.
    private static string VideoTime(FootageTime time)
    {
        var span = TimeSpan.FromMilliseconds(Math.Max(0, time.Milliseconds));
        var text = span.TotalHours >= 1
            ? span.ToString(@"h\:mm\:ss", CultureInfo.InvariantCulture)
            : span.ToString(@"m\:ss", CultureInfo.InvariantCulture);
        return string.Create(CultureInfo.InvariantCulture, $"{text}.{span.Milliseconds / 100}");
    }
}
