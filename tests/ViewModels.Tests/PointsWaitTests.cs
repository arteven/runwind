using Microsoft.Extensions.Logging.Abstractions;
using Runwind.Core.Logs;
using Runwind.Core.WarcraftLogs;
using Runwind.Testing;
using Runwind.ViewModels.Status;
using Shouldly;

namespace Runwind.ViewModels.Tests;

// The Warcraft Logs points budget running out mid-download, through the Library screen and the status bar
// over the real Core: an amber wait that ends by itself, not a failure. The fake clock starts at 12:00 UTC.
public class PointsWaitTests
{
    private const string ClientId = "client-id-1234";
    private const string ClientSecret = "super-secret-5678";
    private const string Code = "aBcDeFgH12345678";

    // A whole download is 11 requests: the report's fights, the fight, the abilities and eight event streams.
    private const int Requests = 11;

    private static readonly RaiderIoRunJson Run = new()
    {
        Season = "season-tww-3",
        Id = 100,
        Dungeon = "Den of Nalorakk",
        Level = 24,
        ClearTime = TimeSpan.FromMilliseconds(1707217),
        Timer = new TimeSpan(0, 33, 0),
    };

    private readonly InMemoryWarcraftLogsAuthSource _auth = new(TimeProvider.System);
    private readonly InMemoryCredentialsStore _credentials = new();
    private readonly Harness _harness;
    private readonly StatusBarViewModel _statusBar;

    public PointsWaitTests()
    {
        _auth.AddClient(ClientId, ClientSecret);
        var session = new WarcraftLogsSession(_auth, _credentials, TimeProvider.System, NullLogger<WarcraftLogsSession>.Instance);
        _harness = new Harness(session);
        _harness.Know(Run);
        _harness.LogSource.Add(new WarcraftLogsReportJson { Code = Code, Fights = [new WarcraftLogsReportJson.Fight(3, KeystoneTime: 1707217)] });
        _statusBar = new StatusBarViewModel(session, _harness.Budget, _harness.Time, new AppInfo("0.1.0"), _harness.GameDataView, _harness.ToolsView, _harness.RecorderView);
    }

    private LibraryViewModel Library => _harness.Library;

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private async Task ConnectedAsync()
    {
        _credentials.Saved = new WarcraftLogsCredentials(ClientId, ClientSecret);
        await Library.LoadAsync(Cancel);
        await _harness.Session.LoadSavedAsync(Cancel);
    }

    // Starts opening the Run with its Log and returns while the download is still going.
    private Task StartOpening()
    {
        Library.Link = Run.Link;
        Library.LogLink = $"https://www.warcraftlogs.com/reports/{Code}";
        return Library.OpenCommand.ExecuteAsync(null);
    }

    [Fact]
    public async Task A_used_up_budget_turns_the_Log_line_amber_with_the_reset_time_and_the_download_resumes_by_itself()
    {
        await ConnectedAsync();
        _harness.LogSource.UsePointsUpAfter(4, TimeSpan.FromMinutes(20));

        var opening = StartOpening();

        var row = Library.Runs.Single();
        opening.IsCompleted.ShouldBeFalse();
        row.LogStatus.State.ShouldBe(StatusState.Warning);
        row.LogStatus.Text.ShouldBe("Warcraft Logs points used up · resumes 12:20");
        row.LogStatus.ShowsWait.ShouldBeTrue();
        row.ShowsNoLog.ShouldBeFalse();
        row.HasLog.ShouldBeFalse();

        _harness.Time.Advance(TimeSpan.FromMinutes(19));
        opening.IsCompleted.ShouldBeFalse();
        row.LogStatus.ShowsWait.ShouldBeTrue();

        _harness.Time.Advance(TimeSpan.FromMinutes(1));
        await opening;

        row.HasLog.ShouldBeTrue();
        row.LogStatus.IsShown.ShouldBeFalse();
        Library.ErrorMessage.ShouldBeNull();
    }

    [Fact]
    public async Task Nothing_already_downloaded_is_fetched_again_on_resume()
    {
        await ConnectedAsync();
        _harness.LogSource.UsePointsUpAfter(4, TimeSpan.FromMinutes(20));

        var opening = StartOpening();
        _harness.Time.Advance(TimeSpan.FromMinutes(20));
        await opening;

        // One extra request: the refused one, asked again. Every other request was made once.
        var requests = _harness.LogSource.Requests;
        requests.Count.ShouldBe(Requests + 1);
        requests.Distinct().Count().ShouldBe(Requests);
        requests[4].ShouldBe(requests[5]);
    }

    [Fact]
    public async Task The_status_bar_goes_amber_while_waiting_and_lists_the_points_when_it_is_over()
    {
        await ConnectedAsync();
        _statusBar.Overall.ShouldBe(StatusState.Ok);
        _harness.LogSource.UsePointsUpAfter(4, TimeSpan.FromMinutes(20));

        var opening = StartOpening();

        _statusBar.Overall.ShouldBe(StatusState.Warning);
        _statusBar.WarcraftLogs.State.ShouldBe(StatusState.Warning);
        _statusBar.WarcraftLogs.Summary.ShouldBe("Points used up · resumes 12:20");
        _statusBar.WarcraftLogs.Detail.ShouldBe("4 of 3600 points spent this hour");

        _harness.Time.Advance(TimeSpan.FromMinutes(20));
        await opening;

        _statusBar.Overall.ShouldBe(StatusState.Ok);
        _statusBar.WarcraftLogs.Summary.ShouldBe($"Connected · {Requests}/3600 points this hour");
    }

    [Fact]
    public async Task The_popover_lists_the_points_after_a_download_that_never_ran_out()
    {
        await ConnectedAsync();
        _statusBar.WarcraftLogs.Summary.ShouldBe("Connected");

        await StartOpening();

        _statusBar.WarcraftLogs.Summary.ShouldBe($"Connected · {Requests}/3600 points this hour");
    }

    [Fact]
    public async Task A_reading_from_an_hour_ago_is_not_shown()
    {
        await ConnectedAsync();
        await StartOpening();

        _harness.Time.Advance(TimeSpan.FromHours(1));
        _harness.Budget.Points.ShouldBeNull();
    }

    [Fact]
    public async Task A_reset_time_the_answer_leaves_out_falls_back_to_the_last_reading()
    {
        await ConnectedAsync();
        _harness.LogSource.UsePointsUpAfter(4, resetsIn: null);

        var opening = StartOpening();

        // The reading the answers carried says the hour resets in an hour: the wait follows it.
        Library.Runs.Single().LogStatus.Text.ShouldBe("Warcraft Logs points used up · resumes 13:00");
        _harness.Time.Advance(TimeSpan.FromHours(1));
        await opening;
        Library.Runs.Single().HasLog.ShouldBeTrue();
    }

    [Fact]
    public async Task With_no_reset_time_and_no_reading_the_wait_is_a_minute()
    {
        await ConnectedAsync();
        _harness.LogSource.UsePointsUpAfter(0, resetsIn: null);

        var opening = StartOpening();

        Library.Runs.Single().LogStatus.Text.ShouldBe("Warcraft Logs points used up · resumes 12:01");
        _harness.Time.Advance(TimeSpan.FromMinutes(1));
        await opening;
        Library.Runs.Single().HasLog.ShouldBeTrue();
    }

    [Fact]
    public async Task A_budget_that_keeps_refusing_ends_as_one_red_line_not_an_endless_wait()
    {
        await ConnectedAsync();
        _harness.LogSource.Forced = new LogResponse.RateLimited(TimeSpan.FromMinutes(5));

        var opening = StartOpening();
        for (var wait = 0; wait < 10 && !opening.IsCompleted; wait++)
        {
            _harness.Time.Advance(TimeSpan.FromMinutes(5));
        }

        await opening;
        var row = Library.Runs.Single();
        row.HasLog.ShouldBeFalse();
        row.LogStatus.State.ShouldBe(StatusState.Error);
        row.LogStatus.Text.ShouldBe("Warcraft Logs is still limiting requests. Try again later.");
        _statusBar.Overall.ShouldBe(StatusState.Ok);
    }

    [Fact]
    public async Task Closing_the_screen_mid_wait_ends_the_wait_without_a_crash()
    {
        await ConnectedAsync();
        _harness.LogSource.UsePointsUpAfter(4, TimeSpan.FromMinutes(20));
        Library.Link = Run.Link;
        Library.LogLink = $"https://www.warcraftlogs.com/reports/{Code}";

        var opening = Library.OpenCommand.ExecuteAsync(null);
        Library.CancelOpenings();

        await opening;
        var row = Library.Runs.Single();
        row.LogStatus.IsShown.ShouldBeFalse();
        row.CanRemove.ShouldBeTrue();
        _statusBar.Overall.ShouldBe(StatusState.Ok);
    }
}
