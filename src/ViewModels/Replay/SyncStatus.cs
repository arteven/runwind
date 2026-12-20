using System.Globalization;
using Runwind.Core.Time;

namespace Runwind.ViewModels.Replay;

/// <summary>Whether the alignment of video and timeline can be trusted.</summary>
public enum SyncState
{
    /// <summary>Worked out from what Raider.IO says: amber.</summary>
    Estimated,

    /// <summary>Set by the user: teal.</summary>
    SetByUser,

    /// <summary>Read from the recording's own clock: teal.</summary>
    Recorded,

    /// <summary>Video and timeline move separately, to be matched by hand: grey.</summary>
    Unlinked,
}

/// <summary>What the Sync status icon says.</summary>
public sealed record SyncStatus(SyncState State, string Title, string Detail)
{
    internal static SyncStatus Unlinked { get; } =
        new(SyncState.Unlinked, "Unlinked", "Video and timeline move separately. Put both on the same moment, then Sync.");

    internal static SyncStatus Of(Sync sync, TimeZoneInfo timeZone) => sync.Origin switch
    {
        SyncOrigin.Estimated => new(SyncState.Estimated, "Sync estimated", "From the Raider.IO offset − 1.7 s. Check that the video shows countdown “1” at −0:01, or Resync."),
        SyncOrigin.Recorded => new(SyncState.Recorded, "Synced from the recording", "From the recording's clock, good to about 0.2 s. Resync if it looks off."),
        SyncOrigin.Set => new(SyncState.SetByUser, "Synced by you", $"Video {ReplayTime.Video(sync.Anchor.Footage)} = timeline {ReplayTime.Clock(sync.Anchor.Log)}.{SetWith(sync.Setting, timeZone)}"),
        _ => throw new InvalidOperationException($"Unhandled Sync origin {sync.Origin}"),
    };

    // " Set with Key start is here, Dec 9."
    private static string SetWith(SyncSetting? setting, TimeZoneInfo timeZone)
    {
        if (setting is null)
        {
            return string.Empty;
        }

        var mark = setting.Mark switch
        {
            SyncMark.SyncHere => "Sync here",
            SyncMark.KeyStartIsHere => "Key start is here",
            _ => throw new InvalidOperationException($"Unhandled Sync mark {setting.Mark}"),
        };
        return string.Create(CultureInfo.InvariantCulture, $" Set with {mark}, {TimeZoneInfo.ConvertTime(setting.At, timeZone):MMM d}.");
    }
}
