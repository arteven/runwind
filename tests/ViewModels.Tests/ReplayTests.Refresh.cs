using Runwind.Core.Footage;
using Runwind.Core.Library;
using Runwind.Core.Runs;
using Runwind.Core.Time;
using Runwind.Testing;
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
}
