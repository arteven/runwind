using Runwind.Core.Footage;
using Runwind.Core.Library;
using Runwind.Core.Runs;
using Runwind.Core.Time;
using Runwind.Testing;
using Runwind.ViewModels.Status;
using Shouldly;

namespace Runwind.ViewModels.Tests;

// Refresh from Raider.IO, in the Run's ⋯ menu: Footage linked since the Run was first opened.
public partial class ReplayTests
{
    private const string FirstVideo = "3000000010";
    private const string NewTwitchVideo = "3000000020";
    private const string NewYouTubeVideo = "newYouTube1";

    private static readonly RaiderIoRunJson.Video HealersTwitch = new("twitch", FirstVideo, "Healer1", 95);
    private static readonly RaiderIoRunJson.Video DpsTwitch = new("twitch", NewTwitchVideo, "Dps1", 40);
    private static readonly RaiderIoRunJson.Video TanksYouTube = new("youtube", NewYouTubeVideo, "Tank1");

    // Run A as Raider.IO describes it now, with these videos on it.
    private static RaiderIoRunJson Listing(params RaiderIoRunJson.Video[] videos) => new()
    {
        Season = RunA.Season,
        Id = RunA.Id,
        Dungeon = RunA.Dungeon,
        Level = RunA.Level,
        Region = RunA.Region,
        CompletedAt = RunA.CompletedAt,
        ClearTime = RunA.ClearTime,
        Timer = RunA.Timer,
        Chests = RunA.Chests,
        Videos = videos,
    };

    // Run A with its Log and the healer's Twitch, on the Library; Raider.IO then lists what `now` says.
    private async Task<RunRowViewModel> RowBeforeRefreshAsync(RaiderIoRunJson now, string? logLink = null)
    {
        _harness.Know(Listing(HealersTwitch));
        await StartAsync();
        await OpenRunAsync(RunA, logLink ?? _runALogLink);
        _harness.Know(now);
        return Library.Runs.Single();
    }

    private RunRecord Kept() => _harness.Store.Runs.Single();

    private RunFootage KeptFootage(string videoId) => Kept().Footage.Single(footage => footage.VideoId == videoId);

    [Fact]
    public async Task Refresh_adds_new_Footage_with_its_Sync_state_keeps_existing_Syncs_and_checks_the_new_ones()
    {
        var row = await RowBeforeRefreshAsync(Listing(HealersTwitch, DpsTwitch, TanksYouTube));
        var set = Sync.Here(new FootageTime(200_000), new LogTime(30_000), _harness.Time.GetUtcNow());
        await _harness.RunLibrary.SetSyncAsync(row.Id, FootagePlatform.Twitch, FirstVideo, set, Cancel);
        _harness.Resolver.Checked.Clear();

        await row.RefreshCommand.ExecuteAsync(null);

        Kept().Footage.Select(footage => footage.VideoId).ShouldBe([FirstVideo, NewTwitchVideo, NewYouTubeVideo]);
        KeptFootage(FirstVideo).Sync.ShouldBe(set);
        KeptFootage(NewTwitchVideo).Sync.ShouldBe(Sync.EstimateTwitch(FootageTime.FromSeconds(40)));
        KeptFootage(NewYouTubeVideo).Sync.ShouldBeNull();
        _harness.Resolver.Checked.ShouldBe(
            [new FootageLocator.Twitch(NewTwitchVideo), new FootageLocator.YouTube(NewYouTubeVideo)],
            ignoreOrder: true);
        row.FootagePlatforms.ShouldBe("Twitch, YouTube");
        row.HasLog.ShouldBeTrue();
        row.ShowsRefreshIcon.ShouldBeFalse();
    }

    [Fact]
    public async Task Footage_Raider_IO_no_longer_lists_is_kept_with_its_Sync()
    {
        var row = await RowBeforeRefreshAsync(Listing(DpsTwitch));
        var sync = KeptFootage(FirstVideo).Sync;

        await row.RefreshCommand.ExecuteAsync(null);

        Kept().Footage.Select(footage => footage.VideoId).ShouldBe([FirstVideo, NewTwitchVideo]);
        KeptFootage(FirstVideo).Sync.ShouldBe(sync);
    }

    [Fact]
    public async Task Refreshing_again_adds_nothing_and_checks_nothing()
    {
        var row = await RowBeforeRefreshAsync(Listing(HealersTwitch, DpsTwitch));
        await row.RefreshCommand.ExecuteAsync(null);
        var kept = Kept();
        _harness.Resolver.Checked.Clear();

        await row.RefreshCommand.ExecuteAsync(null);

        Kept().Footage.ShouldBe(kept.Footage);
        _harness.Resolver.Checked.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("dungeon", "Can't refresh: This Log doesn't match the Run: dungeon Den of Nalorakk in the Log, Blinding Vale on Raider.IO. Keeping your copy.")]
    [InlineData("level", "Can't refresh: This Log doesn't match the Run: key level 24 in the Log, 25 on Raider.IO. Keeping your copy.")]
    [InlineData("time", "Can't refresh: This Log doesn't match the Run: clear time 28:27 in the Log, 29:00 on Raider.IO. Keeping your copy.")]
    public async Task A_response_that_no_longer_matches_the_Log_is_refused_and_the_old_snapshot_stays(string what, string reason)
    {
        var changed = new RaiderIoRunJson
        {
            Season = RunA.Season,
            Id = RunA.Id,
            Dungeon = what == "dungeon" ? "Blinding Vale" : RunA.Dungeon,
            Level = what == "level" ? RunA.Level + 1 : RunA.Level,
            ClearTime = what == "time" ? new TimeSpan(0, 29, 0) : RunA.ClearTime,
            Videos = [HealersTwitch, DpsTwitch],
        };
        var row = await RowBeforeRefreshAsync(changed);
        var kept = Kept();
        var snapshot = await _harness.Store.ReadSnapshotAsync(kept.Id, Cancel);

        await row.RefreshCommand.ExecuteAsync(null);

        row.RefreshStatus.State.ShouldBe(StatusState.Error);
        row.RefreshStatus.Tooltip.ShouldBe(reason);
        row.ShowsRefreshIcon.ShouldBeTrue();
        Kept().ShouldBe(kept);
        (await _harness.Store.ReadSnapshotAsync(kept.Id, Cancel)).ShouldBeSameAs(snapshot);
    }

    [Theory]
    [InlineData("gone", "Can't refresh: Raider.IO doesn't know this run any more. Keeping your copy.")]
    [InlineData("offline", "Can't refresh: Can't reach Raider.IO. Keeping your copy.")]
    [InlineData("unreadable", "Can't refresh: Raider.IO sent something Runwind can't read. Keeping your copy.")]
    [InlineData("unsaved", "Can't refresh: the new data couldn't be saved. Keeping your copy.")]
    [InlineData("log", "Can't refresh: no timeline builds from the Log with the new data. Keeping your copy.")]
    [InlineData("bug", "Can't refresh: something went wrong. Details are in the log. Keeping your copy.")]
    public async Task A_refresh_that_fails_keeps_the_Run_as_it_was_and_shows_the_reason_as_a_red_icon(string kind, string reason)
    {
        var row = await RowBeforeRefreshAsync(Listing(HealersTwitch, DpsTwitch));
        var kept = Kept();
        switch (kind)
        {
            case "gone":
                _harness.Origin.Forced = new RunOriginResponse.NotFound();
                break;
            case "offline":
                _harness.Origin.Forced = new RunOriginResponse.Unavailable("Can't reach Raider.IO");
                break;
            case "unreadable":
                _harness.Origin.Forced = new RunOriginResponse.Fetched("not json"u8.ToArray());
                break;
            case "unsaved":
                _harness.Store.ReplaceSnapshotFailure = new IOException("disk full");
                break;
            case "log":
                _harness.Store.ReadLogFailure = new IOException("bad sector");
                break;
            default:
                _harness.Origin.Failure = new InvalidOperationException("bug");
                break;
        }

        await row.RefreshCommand.ExecuteAsync(null);

        row.RefreshStatus.State.ShouldBe(StatusState.Error);
        row.RefreshStatus.Tooltip.ShouldBe(reason);
        Kept().ShouldBe(kept);
        row.CanRefresh.ShouldBeTrue();
        row.CanRemove.ShouldBeTrue();
    }

    [Fact]
    public async Task The_red_icon_of_a_refresh_lasts_until_the_next_attempt_or_a_restart()
    {
        var row = await RowBeforeRefreshAsync(Listing(HealersTwitch, DpsTwitch));
        _harness.Origin.Forced = new RunOriginResponse.NotFound();
        await row.RefreshCommand.ExecuteAsync(null);
        row.ShowsRefreshIcon.ShouldBeTrue();

        var restarted = _harness.Restart();
        await restarted.LoadAsync(Cancel);
        restarted.Runs.Single().ShowsRefreshIcon.ShouldBeFalse();

        _harness.Origin.Forced = null;
        await row.RefreshCommand.ExecuteAsync(null);
        row.ShowsRefreshIcon.ShouldBeFalse();
    }

    [Fact]
    public async Task While_refreshing_the_Footage_column_has_a_ring_and_Refresh_and_Remove_are_disabled()
    {
        var row = await RowBeforeRefreshAsync(Listing(HealersTwitch, DpsTwitch));
        var gate = new TaskCompletionSource();
        _harness.Origin.Gate = gate.Task;

        var refreshing = row.RefreshCommand.ExecuteAsync(null);

        row.ShowsRefreshIcon.ShouldBeTrue();
        row.RefreshStatus.State.ShouldBe(StatusState.Busy);
        row.RefreshStatus.Tooltip.ShouldBe("Refreshing from Raider.IO");
        row.RefreshCommand.CanExecute(null).ShouldBeFalse();
        row.RemoveCommand.CanExecute(null).ShouldBeFalse();
        row.RedownloadLogCommand.CanExecute(null).ShouldBeTrue();
        row.ReplaceLogCommand.CanExecute(null).ShouldBeTrue();
        row.OpenCommand.CanExecute(null).ShouldBeTrue();

        gate.SetResult();
        await refreshing;

        row.ShowsRefreshIcon.ShouldBeFalse();
        row.RefreshCommand.CanExecute(null).ShouldBeTrue();
        row.RemoveCommand.CanExecute(null).ShouldBeTrue();
    }

    [Fact]
    public async Task A_rate_limited_refresh_shows_the_amber_clock_and_resumes_by_itself()
    {
        var row = await RowBeforeRefreshAsync(Listing(HealersTwitch, DpsTwitch));
        _harness.Origin.Forced = new RunOriginResponse.RateLimited(TimeSpan.FromMinutes(2));

        var refreshing = row.RefreshCommand.ExecuteAsync(null);

        row.RefreshStatus.State.ShouldBe(StatusState.Warning);
        row.RefreshStatus.Tooltip.ShouldBe("Raider.IO is limiting requests · resumes 12:02");
        row.RefreshCommand.CanExecute(null).ShouldBeFalse();
        row.CanRemove.ShouldBeFalse();

        _harness.Origin.Forced = null;
        _harness.Time.Advance(TimeSpan.FromMinutes(2));
        await refreshing;

        row.ShowsRefreshIcon.ShouldBeFalse();
        Kept().Footage.Length.ShouldBe(2);
    }

    [Fact]
    public async Task A_refresh_still_rate_limited_after_waiting_gives_up_with_a_red_icon()
    {
        var row = await RowBeforeRefreshAsync(Listing(HealersTwitch, DpsTwitch));
        _harness.Origin.Forced = new RunOriginResponse.RateLimited(null);

        var refreshing = row.RefreshCommand.ExecuteAsync(null);
        while (!refreshing.IsCompleted)
        {
            _harness.Time.Advance(TimeSpan.FromMinutes(1));
            await Task.Yield();
        }

        await refreshing;
        row.RefreshStatus.State.ShouldBe(StatusState.Error);
        row.RefreshStatus.Tooltip.ShouldBe("Can't refresh: Raider.IO is still limiting requests. Keeping your copy.");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Refresh_and_Re_download_run_at_the_same_time_and_neither_loses_data(bool refreshEndsFirst)
    {
        var row = await RowBeforeRefreshAsync(Listing(HealersTwitch, DpsTwitch));
        var filesBefore = KeptFiles();
        var download = HoldNextDownload();
        var answer = new TaskCompletionSource();
        _harness.Origin.Gate = answer.Task;

        var redownloading = row.RedownloadLogCommand.ExecuteAsync(null);
        var refreshing = row.RefreshCommand.ExecuteAsync(null);
        row.ShowsLogIcon.ShouldBeTrue();
        row.ShowsRefreshIcon.ShouldBeTrue();

        if (refreshEndsFirst)
        {
            answer.SetResult();
            await refreshing;
            row.CanRemove.ShouldBeFalse();
            download.SetResult();
            await redownloading;
        }
        else
        {
            download.SetResult();
            await redownloading;
            row.CanRemove.ShouldBeFalse();
            answer.SetResult();
            await refreshing;
        }

        row.ShowsLogIcon.ShouldBeFalse();
        row.ShowsRefreshIcon.ShouldBeFalse();
        KeptFiles().ShouldNotBeSameAs(filesBefore);
        Kept().Footage.Select(footage => footage.VideoId).ShouldBe([FirstVideo, NewTwitchVideo]);
        Kept().Log.ShouldNotBeNull();
        row.HasLog.ShouldBeTrue();
    }

    [Fact]
    public async Task A_Log_attached_while_a_refresh_runs_is_the_one_the_new_snapshot_is_checked_against()
    {
        _harness.Know(Listing(HealersTwitch));
        await StartAsync();
        await OpenRunAsync(RunA);
        _harness.Know(Listing(HealersTwitch, DpsTwitch));
        var row = Library.Runs.Single();
        var answer = new TaskCompletionSource();
        _harness.Origin.Gate = answer.Task;
        var refreshing = row.RefreshCommand.ExecuteAsync(null);

        await OpenRunAsync(RunA, _runALogLink);
        answer.SetResult();
        await refreshing;

        row.ShowsRefreshIcon.ShouldBeFalse();
        Kept().Log.ShouldNotBeNull();
        Kept().Summary.HasLog.ShouldBeTrue();
        Kept().Footage.Length.ShouldBe(2);
    }

    [Fact]
    public async Task A_Run_without_a_Log_is_refreshed_and_its_row_takes_the_new_facts()
    {
        _harness.Know(Listing(HealersTwitch));
        await StartAsync();
        await OpenRunAsync(RunA);
        var row = Library.Runs.Single();
        _harness.Know(new RaiderIoRunJson
        {
            Season = RunA.Season,
            Id = RunA.Id,
            Level = 25,
            Videos = [HealersTwitch, DpsTwitch],
        });
        var changed = new List<string?>();
        row.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        await row.RefreshCommand.ExecuteAsync(null);

        row.DungeonLevel.ShouldBe("Den of Nalorakk +25");
        changed.ShouldContain(nameof(RunRowViewModel.DungeonLevel));
        row.HasLog.ShouldBeFalse();
        row.ShowsNoLog.ShouldBeTrue();
        Kept().Footage.Length.ShouldBe(2);
    }
}
