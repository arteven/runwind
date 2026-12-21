using Runwind.Core.Runs;

namespace Runwind.Core.Recording;

/// <summary>One Run that has a Recording on disk, as the policy sees it.</summary>
/// <param name="Id">The Run.</param>
/// <param name="EndedAt">When the Run ended: the oldest goes first.</param>
/// <param name="Bytes">What its Recording takes on disk.</param>
/// <param name="Temporary">True until the user Saves it. A Saved Run is outside the cap and never deleted.</param>
public sealed record StoredRun(RunId Id, DateTimeOffset EndedAt, long Bytes, bool Temporary);

/// <summary>What the Recordings may take: a cap on the Temporary ones, and the free space to leave on the recordings disk.</summary>
public sealed record StorageLimits(long CapBytes, long FloorBytes)
{
    /// <summary>One gigabyte, as the settings and the screens count (decimal, as disks are sold).</summary>
    public const long Gigabyte = 1_000_000_000;

    public const int DefaultCapGb = 100;

    public const int DefaultFloorGb = 10;

    /// <summary>Free space under which a Recording stops cleanly and the Run is partial. The floor is never set below it.</summary>
    public const long StopBytes = 2 * Gigabyte;

    public static StorageLimits Default { get; } = new(DefaultCapGb * Gigabyte, DefaultFloorGb * Gigabyte);
}

/// <summary>What the recordings disk holds now: the Runs that have a Recording and the free space.</summary>
/// <param name="Runs">Every Run with a Recording. A file that no Run names is not here, and neither is the Recording in progress.</param>
/// <param name="FreeBytes">Free space on the recordings disk, which already counts Saved Runs and everything else on it.</param>
public sealed record StorageListing(IReadOnlyList<StoredRun> Runs, long FreeBytes);

/// <summary>What the policy decided.</summary>
/// <param name="Delete">The Runs to delete with their Recordings, oldest first.</param>
/// <param name="TemporaryBytes">What the Temporary Recordings take once <paramref name="Delete"/> is done.</param>
/// <param name="FreeBytes">The free space once <paramref name="Delete"/> is done.</param>
/// <param name="FloorUnmet">True when the free space is still under the floor with no Temporary Run left to delete.</param>
public sealed record StoragePlan(IReadOnlyList<RunId> Delete, long TemporaryBytes, long FreeBytes, bool FloorUnmet);

/// <summary>
/// The rolling-storage rules, pure: a listing goes in and deletions come out.
/// The oldest Temporary Run goes first, by when it ended, until the Temporary Recordings are within the cap and the free space is
/// at or over the floor. Saved Runs are never deleted and are outside the cap, but their space is part of the disk's free space.
/// </summary>
public static class StoragePolicy
{
    public static StoragePlan Plan(StorageListing listing, StorageLimits limits)
    {
        var temporary = listing.Runs
            .Where(CanMakeRoom)
            .OrderBy(run => run.EndedAt)
            .ThenBy(run => run.Id.Value, StringComparer.Ordinal)
            .ToList();

        var total = temporary.Sum(run => run.Bytes);
        var free = listing.FreeBytes;
        var delete = new List<RunId>();
        foreach (var run in temporary)
        {
            if (total <= limits.CapBytes && free >= limits.FloorBytes)
            {
                break;
            }

            delete.Add(run.Id);
            total -= run.Bytes;
            free += run.Bytes;
        }

        return new StoragePlan(delete, total, free, FloorUnmet: free < limits.FloorBytes);
    }

    /// <summary>
    /// True when the free space is under the floor and no Temporary Run is left that going would give room back: the listing as it is
    /// now, after whatever was deleted. A Run that could not be deleted still counts as one left.
    /// </summary>
    public static bool IsFloorUnmet(StorageListing listing, StorageLimits limits) =>
        listing.FreeBytes < limits.FloorBytes && !listing.Runs.Any(CanMakeRoom);

    // A Run with nothing on disk frees nothing by going.
    private static bool CanMakeRoom(StoredRun run) => run.Temporary && run.Bytes > 0;
}
