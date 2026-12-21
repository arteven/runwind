using Runwind.Core.Recording;
using Runwind.Core.Runs;
using Shouldly;

namespace Runwind.Core.Tests;

// The rolling-storage rules, pure: a listing goes in and deletions come out.
public class StoragePolicyTests
{
    private const long Gb = StorageLimits.Gigabyte;

    private static readonly DateTimeOffset Noon = new(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);
    private static readonly StorageLimits Limits = new(CapBytes: 100 * Gb, FloorBytes: 10 * Gb);

    private static readonly RunId A = RunId.Parse("01ARZ3NDEKTSV4RRFFQ69G5FAA");
    private static readonly RunId B = RunId.Parse("01ARZ3NDEKTSV4RRFFQ69G5FAB");
    private static readonly RunId C = RunId.Parse("01ARZ3NDEKTSV4RRFFQ69G5FAC");
    private static readonly RunId D = RunId.Parse("01ARZ3NDEKTSV4RRFFQ69G5FAD");

    private static StoredRun Temporary(RunId id, int hoursAgo, long gb) => new(id, Noon.AddHours(-hoursAgo), gb * Gb, Temporary: true);

    private static StoredRun Saved(RunId id, int hoursAgo, long gb) => new(id, Noon.AddHours(-hoursAgo), gb * Gb, Temporary: false);

    private static StoragePlan Plan(long freeGb, params StoredRun[] runs) => StoragePolicy.Plan(new StorageListing(runs, freeGb * Gb), Limits);

    [Fact]
    public void Within_the_cap_and_over_the_floor_nothing_goes()
    {
        var plan = Plan(400, Temporary(A, 3, 30), Temporary(B, 2, 30));

        plan.Delete.ShouldBeEmpty();
        plan.TemporaryBytes.ShouldBe(60 * Gb);
        plan.FreeBytes.ShouldBe(400 * Gb);
        plan.FloorUnmet.ShouldBeFalse();
    }

    [Fact]
    public void Over_the_cap_the_oldest_goes_by_when_it_ended_not_by_the_order_listed()
    {
        var plan = Plan(400, Temporary(C, 1, 30), Temporary(A, 9, 30), Temporary(B, 5, 30), Temporary(D, 2, 30));

        plan.Delete.ShouldBe([A]);
        plan.TemporaryBytes.ShouldBe(90 * Gb);
    }

    [Fact]
    public void It_deletes_only_as_many_as_it_takes_to_be_within_the_cap()
    {
        var plan = Plan(400, Temporary(A, 4, 60), Temporary(B, 3, 60), Temporary(C, 2, 60));

        plan.Delete.ShouldBe([A, B]);
        plan.TemporaryBytes.ShouldBe(60 * Gb);
    }

    [Fact]
    public void A_Run_that_ended_at_the_same_moment_goes_in_id_order()
    {
        var plan = Plan(400, Temporary(B, 1, 60), Temporary(A, 1, 60));

        plan.Delete.ShouldBe([A]);
    }

    [Fact]
    public void Saved_Runs_are_outside_the_cap_and_never_deleted()
    {
        var plan = Plan(400, Saved(A, 50, 200), Temporary(B, 2, 60), Temporary(C, 1, 30));

        plan.Delete.ShouldBeEmpty();
        plan.TemporaryBytes.ShouldBe(90 * Gb);
    }

    [Fact]
    public void Saved_Runs_count_toward_the_floor_through_the_free_space_but_are_not_deleted_for_it()
    {
        var plan = Plan(4, Saved(A, 50, 200), Temporary(B, 2, 3), Temporary(C, 1, 3));

        // 4 GB free is under the floor: the oldest Temporary Run goes, then the next, and the Saved Run stays.
        plan.Delete.ShouldBe([B, C]);
        plan.FreeBytes.ShouldBe(10 * Gb);
        plan.FloorUnmet.ShouldBeFalse();
    }

    [Fact]
    public void Under_the_floor_the_oldest_goes_until_the_free_space_reaches_it()
    {
        var plan = Plan(6, Temporary(A, 5, 3), Temporary(B, 4, 3), Temporary(C, 3, 3), Temporary(D, 2, 3));

        plan.Delete.ShouldBe([A, B]);
        plan.FreeBytes.ShouldBe(12 * Gb);
        plan.TemporaryBytes.ShouldBe(6 * Gb);
        plan.FloorUnmet.ShouldBeFalse();
    }

    [Fact]
    public void Exactly_at_the_floor_and_at_the_cap_is_within_both()
    {
        var plan = Plan(10, Temporary(A, 2, 50), Temporary(B, 1, 50));

        plan.Delete.ShouldBeEmpty();
        plan.FloorUnmet.ShouldBeFalse();
    }

    [Fact]
    public void With_every_Temporary_Run_gone_and_the_floor_still_unmet_it_says_so()
    {
        var plan = Plan(2, Saved(A, 50, 300), Temporary(B, 2, 3), Temporary(C, 1, 3));

        plan.Delete.ShouldBe([B, C]);
        plan.FreeBytes.ShouldBe(8 * Gb);
        plan.FloorUnmet.ShouldBeTrue();
    }

    [Fact]
    public void With_no_Temporary_Run_at_all_under_the_floor_nothing_is_deleted_and_the_floor_is_unmet()
    {
        var plan = Plan(5, Saved(A, 50, 300));

        plan.Delete.ShouldBeEmpty();
        plan.FloorUnmet.ShouldBeTrue();
    }

    [Fact]
    public void A_Run_with_nothing_on_disk_is_never_deleted_for_space()
    {
        var plan = Plan(5, Temporary(A, 9, 0), Temporary(B, 1, 8));

        plan.Delete.ShouldBe([B]);
    }

    [Fact]
    public void Both_limits_apply_at_once()
    {
        var plan = Plan(8, Temporary(A, 4, 60), Temporary(B, 3, 30), Temporary(C, 2, 30));

        // Over the cap (120 > 100) and under the floor: A goes for the cap, and its 60 GB lifts the free space over the floor.
        plan.Delete.ShouldBe([A]);
        plan.TemporaryBytes.ShouldBe(60 * Gb);
        plan.FreeBytes.ShouldBe(68 * Gb);
    }

    [Fact]
    public void An_empty_listing_plans_nothing()
    {
        var plan = Plan(50);

        plan.Delete.ShouldBeEmpty();
        plan.TemporaryBytes.ShouldBe(0);
    }

    private static bool Unmet(long freeGb, params StoredRun[] runs) => StoragePolicy.IsFloorUnmet(new StorageListing(runs, freeGb * Gb), Limits);

    [Fact]
    public void The_floor_is_not_unmet_while_a_Temporary_Run_that_takes_room_is_left_to_delete()
    {
        // As after a delete that failed: still under the floor, but a Run can still make room.
        Unmet(5, Temporary(A, 1, 3), Saved(B, 2, 100)).ShouldBeFalse();
    }

    [Fact]
    public void The_floor_is_unmet_when_what_is_left_is_Saved_or_takes_no_room()
    {
        Unmet(5, Saved(A, 1, 100), Temporary(B, 2, 0)).ShouldBeTrue();
        Unmet(5).ShouldBeTrue();
    }

    [Fact]
    public void The_floor_is_not_unmet_over_it()
    {
        Unmet(10, Saved(A, 1, 100)).ShouldBeFalse();
    }
}
