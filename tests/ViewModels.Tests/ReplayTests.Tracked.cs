using Runwind.Core.Library;
using Runwind.Core.Replay;
using Runwind.Testing;
using Runwind.ViewModels.Replay;
using Shouldly;

namespace Runwind.ViewModels.Tests;

// Tracking any party member from their lane header: the rows their role expands into, and the choice kept with the Run.
public partial class ReplayTests
{
    private static readonly TimelineRow[] DpsRows =
    [
        TimelineRow.Defensives, TimelineRow.Externals, TimelineRow.DispelsAndInterrupts, TimelineRow.Debuffs, TimelineRow.Casts,
    ];

    private static TimelineRow[] RowKindsOf(ReplayViewModel replay, int lane) =>
        [.. replay.Layout.Rows.Where(row => row.Lane == lane && row.Row > TimelineRow.Lane).Select(row => row.Row)];

    private static bool[] TrackedLanes(ReplayViewModel replay) =>
        [.. replay.Layout.Rows.Where(row => row.Row == TimelineRow.Lane).Select(row => row.IsExpanded)];

    private async Task ToggleTrackedAsync(ReplayViewModel replay, int lane)
    {
        replay.ToggleTrackedCommand.Execute(lane);
        await replay.SaveTask;
    }

    private IEnumerable<TrackedChange> KeptChanges() => _harness.Store.Runs.Single().TrackedChanges;

    [Fact]
    public async Task Every_lane_can_be_tracked_and_only_the_healer_s_is_at_first()
    {
        var replay = await ReplayOfRunAAsync();

        replay.Layout.Rows.Where(row => row.Row == TimelineRow.Lane).ShouldAllBe(row => row.CanExpand);
        TrackedLanes(replay).ShouldBe([false, true, false, false, false]);
    }

    [Fact]
    public async Task Tracking_a_DPS_expands_their_lane_into_the_category_rows_without_healing_cooldowns()
    {
        var replay = await ReplayOfRunAAsync();

        await ToggleTrackedAsync(replay, Dps1Lane);

        RowKindsOf(replay, Dps1Lane).ShouldBe(DpsRows);
        TrackedLanes(replay).ShouldBe([false, true, true, false, false]);
    }

    [Fact]
    public async Task Untracking_the_healer_and_tracking_a_DPS_survives_reopening_the_Run()
    {
        var replay = await ReplayOfRunAAsync();
        await ToggleTrackedAsync(replay, HealerLane);
        await ToggleTrackedAsync(replay, Dps1Lane);
        replay.Dispose();

        var reopened = await ReopenAfterRestartAsync();

        TrackedLanes(reopened).ShouldBe([false, false, true, false, false]);
        RowKindsOf(reopened, Dps1Lane).ShouldBe(DpsRows);
        RowKindsOf(reopened, HealerLane).ShouldBeEmpty();
    }

    [Fact]
    public async Task Leaving_the_Replay_and_opening_the_Run_again_keeps_the_choice()
    {
        var replay = await ReplayOfRunAAsync();
        await ToggleTrackedAsync(replay, Dps1Lane);
        replay.BackCommand.Execute(null);

        Library.Runs.Single().OpenCommand.Execute(null);
        var reopened = _shell.CurrentScreen.ShouldBeOfType<ReplayViewModel>();
        await reopened.LoadTask;

        TrackedLanes(reopened).ShouldBe([false, true, true, false, false]);
    }

    [Fact]
    public async Task Another_Run_still_opens_with_the_healer_tracked()
    {
        var replay = await ReplayOfRunAAsync();
        await ToggleTrackedAsync(replay, HealerLane);
        await ToggleTrackedAsync(replay, Dps1Lane);
        replay.BackCommand.Execute(null);

        // The same key another day, with the same players: its Log is Run A's.
        var again = new RaiderIoRunJson
        {
            Season = RunA.Season,
            Id = 1003,
            Dungeon = RunA.Dungeon,
            Level = RunA.Level,
            Region = RunA.Region,
            CompletedAt = RunA.CompletedAt.AddDays(1),
            ClearTime = RunA.ClearTime,
            Timer = RunA.Timer,
            Chests = RunA.Chests,
        };
        _harness.Know(again);
        await OpenRunAsync(again, _runALogLink);
        var other = _harness.Replays.Create(Library.Runs.Single(row => row.Run.Origin == again.Origin).Run);
        other.StartLoading();
        await other.LoadTask;

        TrackedLanes(other).ShouldBe([false, true, false, false, false]);
    }

    [Fact]
    public async Task The_Run_keeps_only_what_differs_from_the_role_defaults_keyed_by_name_and_realm()
    {
        var replay = await ReplayOfRunAAsync();
        KeptChanges().ShouldBeEmpty();

        await ToggleTrackedAsync(replay, HealerLane);
        await ToggleTrackedAsync(replay, Dps1Lane);

        KeptChanges().ShouldBe([new("Healer1", "hyjal", Tracked: false), new("Dps1", "hyjal", Tracked: true)]);

        await ToggleTrackedAsync(replay, HealerLane);
        await ToggleTrackedAsync(replay, Dps1Lane);

        KeptChanges().ShouldBeEmpty();
    }

    [Fact]
    public async Task A_choice_that_could_not_be_saved_applies_and_says_so_on_the_lane()
    {
        var replay = await ReplayOfRunAAsync();
        _harness.Store.SaveFailure = new IOException("disk full");

        await ToggleTrackedAsync(replay, Dps1Lane);

        TrackedLanes(replay).ShouldBe([false, true, true, false, false]);
        var warning = replay.Layout.Of(TimelineRow.Lane, Dps1Lane).Warning.ShouldNotBeNull();
        (warning.Title, warning.Detail).ShouldBe(("Couldn't save this", "It lasts until Runwind closes."));

        // The next save that works takes the mark away: it wrote the whole Run.
        _harness.Store.SaveFailure = null;
        await ToggleTrackedAsync(replay, HealerLane);
        replay.Layout.Of(TimelineRow.Lane, Dps1Lane).Warning.ShouldBeNull();
    }
}
