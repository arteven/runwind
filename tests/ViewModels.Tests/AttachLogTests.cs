using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Runwind.Core.Library;
using Runwind.Core.Logs;
using Runwind.Core.WarcraftLogs;
using Runwind.Testing;
using Runwind.ViewModels.Status;
using Shouldly;

namespace Runwind.ViewModels.Tests;

// Attaching a Log while opening a Run, through the Library screen's ViewModel over the real Core
// with the in-memory Run origin, Log source and Library store.
public class AttachLogTests
{
    private const string ClientId = "client-id-1234";
    private const string ClientSecret = "super-secret-5678";
    private const string Code = "aBcDeFgH12345678";

    // 28:27 and a bit: the clear time the Log has to agree with to the millisecond.
    private static readonly RaiderIoRunJson Run = new()
    {
        Season = "season-tww-3",
        Id = 100,
        Dungeon = "Den of Nalorakk",
        Level = 24,
        ClearTime = TimeSpan.FromMilliseconds(1707217),
        Timer = new TimeSpan(0, 33, 0),
    };

    private static readonly WarcraftLogsReportJson.Fight Matching = new(3, KeystoneTime: 1707217);

    private readonly InMemoryWarcraftLogsAuthSource _auth = new(TimeProvider.System);
    private readonly InMemoryCredentialsStore _credentials = new();
    private readonly Harness _harness;

    public AttachLogTests()
    {
        _auth.AddClient(ClientId, ClientSecret);
        var session = new WarcraftLogsSession(_auth, _credentials, TimeProvider.System, NullLogger<WarcraftLogsSession>.Instance);
        _harness = new Harness(session);
        _harness.Know(Run);
        Report(Matching);
    }

    private LibraryViewModel Library => _harness.Library;

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static string LinkTo(string code, string suffix = "") => $"https://www.warcraftlogs.com/reports/{code}{suffix}";

    private void Report(params WarcraftLogsReportJson.Fight[] fights) =>
        _harness.LogSource.Add(new WarcraftLogsReportJson { Code = Code, Fights = fights });

    private async Task ConnectedAsync()
    {
        _credentials.Saved = new WarcraftLogsCredentials(ClientId, ClientSecret);
        await Library.LoadAsync(Cancel);
        await _harness.Session.LoadSavedAsync(Cancel);
    }

    private async Task OpenAsync(string logLink)
    {
        Library.Link = Run.Link;
        Library.LogLink = logLink;
        await Library.OpenCommand.ExecuteAsync(null);
    }

    // The strip

    [Fact]
    public async Task The_Warcraft_Logs_strip_appears_once_a_Raider_IO_link_is_typed()
    {
        await ConnectedAsync();
        Library.ShowsLogLinkStrip.ShouldBeFalse();

        Library.Link = "not a link";
        Library.ShowsLogLinkStrip.ShouldBeFalse();

        Library.Link = Run.Link;
        Library.ShowsLogLinkStrip.ShouldBeTrue();

        Library.Link = string.Empty;
        Library.ShowsLogLinkStrip.ShouldBeFalse();
    }

    [Fact]
    public async Task An_error_under_the_bar_hides_the_strip_until_the_link_is_edited()
    {
        await ConnectedAsync();
        Library.Link = "https://raiderio.com/mythic-plus-runs/season-tww-3/9999-24-nowhere";
        Library.ShowsLogLinkStrip.ShouldBeTrue();

        await Library.OpenCommand.ExecuteAsync(null);
        Library.ErrorMessage.ShouldNotBeNull();
        Library.ShowsLogLinkStrip.ShouldBeFalse();

        Library.Link = Run.Link;
        Library.ShowsLogLinkStrip.ShouldBeTrue();
    }

    [Fact]
    public async Task A_bad_Raider_IO_link_is_refused_without_asking_Warcraft_Logs_for_anything()
    {
        await ConnectedAsync();
        Library.Link = "not a link";
        Library.LogLink = LinkTo(Code);

        await Library.OpenCommand.ExecuteAsync(null);

        Library.ErrorMessage.ShouldNotBeNull();
        Library.Runs.ShouldBeEmpty();
        _harness.LogSource.Requests.ShouldBeEmpty();
    }

    // Attaching

    [Fact]
    public async Task Opening_with_both_links_attaches_the_matching_Log_and_the_status_line_is_gone()
    {
        await ConnectedAsync();

        await OpenAsync(LinkTo(Code, "#fight=3"));

        var row = Library.Runs.Single();
        row.HasLog.ShouldBeTrue();
        row.ShowsNoLog.ShouldBeFalse();
        row.LogStatus.IsShown.ShouldBeFalse();
        row.LogStatus.Text.ShouldBeNull();
        Library.ErrorMessage.ShouldBeNull();
        Library.LogLinkErrorMessage.ShouldBeNull();
        Library.LogLink.ShouldBeEmpty();
        _harness.Store.Runs.Single().Log.ShouldBe(new LogLocator.WarcraftLogs(Code, 3));
        _harness.Store.Runs.Single().Summary.HasLog.ShouldBeTrue();
    }

    [Fact]
    public async Task Opening_with_one_link_leaves_the_Run_without_a_Log_and_asks_Warcraft_Logs_for_nothing()
    {
        await ConnectedAsync();

        await OpenAsync(string.Empty);

        Library.Runs.Single().ShowsNoLog.ShouldBeTrue();
        Library.Runs.Single().LogStatus.IsShown.ShouldBeFalse();
        _harness.LogSource.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_link_naming_another_fight_attaches_the_fight_that_matches()
    {
        Report(new WarcraftLogsReportJson.Fight(1, KeystoneLevel: 20, KeystoneTime: 900000), Matching);
        await ConnectedAsync();

        await OpenAsync(LinkTo(Code, "#fight=1"));

        _harness.Store.Runs.Single().Log.ShouldBe(new LogLocator.WarcraftLogs(Code, 3));
    }

    [Fact]
    public async Task A_link_without_a_fight_searches_the_report()
    {
        Report(new WarcraftLogsReportJson.Fight(1, KeystoneLevel: 20, KeystoneTime: 900000), Matching);
        await ConnectedAsync();

        await OpenAsync(LinkTo(Code));

        _harness.Store.Runs.Single().Log.ShouldBe(new LogLocator.WarcraftLogs(Code, 3));
    }

    [Fact]
    public async Task Every_response_of_the_Log_is_kept_whole_under_the_report_and_fight()
    {
        await ConnectedAsync();

        await OpenAsync(LinkTo(Code));

        var files = _harness.Store.LogFiles[Library.Runs.Single().Id].Select(file => file.Name).ToList();
        files.ShouldBe(
        [
            "report", "fight", "abilities",
            "events-player-casts-1", "events-buffs-1", "events-debuffs-1", "events-damage-taken-1",
            "events-deaths-1", "events-interrupts-1", "events-dispels-1", "events-enemy-casts-1",
        ]);
    }

    [Fact]
    public async Task Event_streams_follow_nextPageTimestamp_until_the_last_page()
    {
        _harness.LogSource.PagesPerStream = 3;
        await ConnectedAsync();

        await OpenAsync(LinkTo(Code));

        var files = _harness.Store.LogFiles[Library.Runs.Single().Id].Select(file => file.Name).ToList();
        files.Count(name => name.StartsWith("events-buffs-", StringComparison.Ordinal)).ShouldBe(3);
        files.Count.ShouldBe(3 + 8 * 3);
        _harness.LogSource.Requests.OfType<WarcraftLogsRequest.Events>().Where(request => request.Stream == LogStream.Buffs).Select(request => request.From)
            .ShouldBe([60000, 120000, 180000]);
    }

    [Fact]
    public async Task The_Log_is_asked_for_party_wide_streams_only_and_never_for_healing()
    {
        await ConnectedAsync();

        await OpenAsync(LinkTo(Code));

        _harness.LogSource.Requests.OfType<WarcraftLogsRequest.Events>().Select(request => request.Stream).Distinct().ShouldBe(Enum.GetValues<LogStream>());
        Enum.GetNames<LogStream>().ShouldNotContain("Healing");
    }

    // Progress

    [Fact]
    public async Task While_the_Log_downloads_the_new_Run_shows_a_status_line_with_a_ring_and_no_No_Log()
    {
        var gate = new TaskCompletionSource();
        _harness.LogSource.Gate = gate.Task;
        await ConnectedAsync();

        Library.Link = Run.Link;
        Library.LogLink = LinkTo(Code);
        var opening = Library.OpenCommand.ExecuteAsync(null);

        var row = Library.Runs.Single();
        row.LogStatus.IsShown.ShouldBeTrue();
        row.LogStatus.State.ShouldBe(StatusState.Busy);
        row.LogStatus.ShowsProgress.ShouldBeTrue();
        row.ShowsNoLog.ShouldBeFalse();
        row.LogStatus.Text.ShouldBe("Downloading Log…");

        gate.SetResult();
        await opening;
        row.LogStatus.IsShown.ShouldBeFalse();
    }

    [Fact]
    public async Task The_status_line_says_how_far_the_download_is()
    {
        await ConnectedAsync();
        await OpenAsync(string.Empty);
        var row = Library.Runs.Single();
        var seen = new List<(string? Text, double Fraction)>();
        row.LogStatus.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(LogStatus.Text))
            {
                seen.Add((row.LogStatus.Text, row.LogStatus.Fraction));
            }
        };

        // The same Run again, now with a Log: it has none yet, so it takes this one.
        await OpenAsync(LinkTo(Code));

        seen.Select(step => step.Text).ShouldContain("Downloading Log…");
        seen.Select(step => step.Text).ShouldContain("Downloading 2 of 11…");
        seen.Select(step => step.Text).ShouldContain("Downloading 11 of 11…");
        seen.Select(step => step.Fraction).ShouldBeInOrder();
        seen[^1].Text.ShouldBeNull();
    }

    // Several at once

    [Fact]
    public async Task Opening_another_Run_while_a_Log_downloads_leaves_the_download_going()
    {
        var other = new RaiderIoRunJson { Season = "season-tww-3", Id = 101, Dungeon = "Blinding Vale", Level = 20 };
        _harness.Know(other);
        var gate = new TaskCompletionSource();
        _harness.LogSource.Gate = gate.Task;
        await ConnectedAsync();
        Library.Link = Run.Link;
        Library.LogLink = LinkTo(Code);
        var first = Library.OpenCommand.ExecuteAsync(null);
        var row = Library.Runs.Single();

        Library.Link = other.Link;
        await Library.OpenCommand.ExecuteAsync(null);
        gate.SetResult();
        await first;

        row.HasLog.ShouldBeTrue();
        row.LogStatus.IsShown.ShouldBeFalse();
        Library.Runs.Count.ShouldBe(2);
    }

    [Fact]
    public async Task Pasting_the_links_of_a_Run_whose_Log_is_on_its_way_does_not_start_a_second_download()
    {
        var gate = new TaskCompletionSource();
        _harness.LogSource.Gate = gate.Task;
        await ConnectedAsync();
        Library.Link = Run.Link;
        Library.LogLink = LinkTo(Code);
        var first = Library.OpenCommand.ExecuteAsync(null);
        var row = Library.Runs.Single();

        var second = OpenAsync(LinkTo(Code));

        second.IsCompletedSuccessfully.ShouldBeTrue();
        _harness.LogSource.Requests.Count.ShouldBe(1);
        row.LogStatus.IsUnderWay.ShouldBeTrue();
        row.CanRemove.ShouldBeFalse();
        Library.SelectedRun.ShouldBe(row);

        gate.SetResult();
        await first;
        row.HasLog.ShouldBeTrue();
    }

    // Failures

    [Fact]
    public async Task A_link_that_is_not_a_Warcraft_Logs_link_is_refused_under_the_field_and_no_Run_is_created()
    {
        await ConnectedAsync();

        await OpenAsync("https://example.com/reports/abc");

        Library.LogLinkErrorMessage.ShouldBe("That isn't a Warcraft Logs report link. It should look like warcraftlogs.com/reports/…");
        Library.Runs.ShouldBeEmpty();
        _harness.Origin.Requests.ShouldBeEmpty();
        Library.Link.ShouldBe(Run.Link);
    }

    [Fact]
    public async Task A_fight_that_does_not_match_leaves_the_Run_without_a_Log_and_a_red_line_names_what_differs()
    {
        Report(new WarcraftLogsReportJson.Fight(3, KeystoneLevel: 23, KeystoneTime: 1707217));
        await ConnectedAsync();

        await OpenAsync(LinkTo(Code, "#fight=3"));

        var row = Library.Runs.Single();
        row.HasLog.ShouldBeFalse();
        row.ShowsNoLog.ShouldBeTrue();
        row.LogStatus.State.ShouldBe(StatusState.Error);
        row.LogStatus.Text.ShouldBe("This Log doesn't match the Run: key level 23 in the Log, 24 on Raider.IO.");
        _harness.Store.LogFiles.ShouldBeEmpty();
        _harness.Store.Runs.Single().Log.ShouldBeNull();
    }

    // Each reason alone, then together: the user learns whether it is the wrong report or the wrong key.
    // The Log's key is the Run's (Den of Nalorakk +24, 28:27.217) with one field altered.
    [Theory]
    [InlineData("Blinding Vale", 24, 1707217L, "dungeon Blinding Vale in the Log, Den of Nalorakk on Raider.IO")]
    [InlineData("Den of Nalorakk", 23, 1707217L, "key level 23 in the Log, 24 on Raider.IO")]
    [InlineData("Den of Nalorakk", 24, 1862000L, "clear time 31:02 in the Log, 28:27 on Raider.IO")]
    public async Task Each_mismatch_reason_alone_is_named_with_both_values(string zone, int level, long time, string reason)
    {
        Report(new WarcraftLogsReportJson.Fight(3, Zone: zone, KeystoneLevel: level, KeystoneTime: time));
        await ConnectedAsync();

        await OpenAsync(LinkTo(Code, "#fight=3"));

        Library.Runs.Single().LogStatus.Text.ShouldBe($"This Log doesn't match the Run: {reason}.");
    }

    [Fact]
    public async Task Several_mismatch_reasons_are_all_named_in_one_line()
    {
        Report(new WarcraftLogsReportJson.Fight(3, Zone: "Blinding Vale", KeystoneLevel: 23, KeystoneTime: 1862000));
        await ConnectedAsync();

        await OpenAsync(LinkTo(Code, "#fight=3"));

        var row = Library.Runs.Single();
        row.LogStatus.Text.ShouldBe(
            "This Log doesn't match the Run: dungeon Blinding Vale in the Log, Den of Nalorakk on Raider.IO. "
            + "Key level 23 in the Log, 24 on Raider.IO. Clear time 31:02 in the Log, 28:27 on Raider.IO.");
        row.LogStatus.State.ShouldBe(StatusState.Error);
        row.HasLog.ShouldBeFalse();
    }

    [Fact]
    public async Task A_fight_that_is_not_Mythic_plus_says_so()
    {
        Report(new WarcraftLogsReportJson.Fight(3, Difficulty: 5, KeystoneLevel: null, KeystoneTime: null));
        await ConnectedAsync();

        await OpenAsync(LinkTo(Code, "#fight=3"));

        Library.Runs.Single().LogStatus.Text.ShouldBe("This Log doesn't match the Run: this fight isn't a Mythic+ run.");
    }

    [Fact]
    public async Task A_mismatched_Log_is_not_kept_even_when_the_download_was_complete()
    {
        Report(new WarcraftLogsReportJson.Fight(3, KeystoneLevel: 23, KeystoneTime: 1707217));
        await ConnectedAsync();

        await OpenAsync(LinkTo(Code));

        _harness.Store.LogFiles.ShouldBeEmpty();
        _harness.Store.Runs.Single().Log.ShouldBeNull();
        Library.Runs.Single().ShowsNoLog.ShouldBeTrue();
    }

    [Fact]
    public async Task A_clear_time_one_millisecond_off_does_not_match()
    {
        Report(new WarcraftLogsReportJson.Fight(3, KeystoneTime: 1707218));
        await ConnectedAsync();

        await OpenAsync(LinkTo(Code));

        Library.Runs.Single().LogStatus.Text.ShouldBe("This Log doesn't match the Run: clear time 28:27.218 in the Log, 28:27.217 on Raider.IO.");
    }

    [Fact]
    public async Task A_private_Log_leaves_the_Run_without_a_Log_and_says_why()
    {
        _harness.LogSource.MakePrivate(Code);
        await ConnectedAsync();

        await OpenAsync(LinkTo(Code));

        var row = Library.Runs.Single();
        row.HasLog.ShouldBeFalse();
        row.LogStatus.State.ShouldBe(StatusState.Error);
        row.LogStatus.Text.ShouldBe("This Log is private. Make it unlisted or public on Warcraft Logs.");
        _harness.Store.LogFiles.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_report_Warcraft_Logs_does_not_know_leaves_the_Run_without_a_Log()
    {
        await ConnectedAsync();

        await OpenAsync(LinkTo("ZzZzZzZz99999999"));

        Library.Runs.Single().LogStatus.Text.ShouldBe("Can't read this Log — it may be private or deleted.");
        Library.Runs.Single().HasLog.ShouldBeFalse();
    }

    [Fact]
    public async Task An_answer_that_cannot_be_read_gets_the_same_words_as_a_deleted_Log()
    {
        _harness.LogSource.Forced = new LogResponse.Fetched("<html>not json</html>"u8.ToArray());
        await ConnectedAsync();

        await OpenAsync(LinkTo(Code));

        var row = Library.Runs.Single();
        row.HasLog.ShouldBeFalse();
        row.LogStatus.State.ShouldBe(StatusState.Error);
        row.LogStatus.Text.ShouldBe("Can't read this Log — it may be private or deleted.");
        _harness.Store.LogFiles.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Unavailable", "Can't reach Warcraft Logs. Try again later.")]
    [InlineData("CredentialsRejected", "Warcraft Logs rejected the API client. Check it in Settings.")]
    public async Task Any_other_fetch_failure_leaves_the_Run_without_a_Log_and_shows_a_red_line(string failure, string text)
    {
        _harness.LogSource.Forced = failure switch
        {
            "Unavailable" => new LogResponse.Unavailable("Can't reach Warcraft Logs"),
            _ => new LogResponse.CredentialsRejected(),
        };
        await ConnectedAsync();

        await OpenAsync(LinkTo(Code));

        var row = Library.Runs.Single();
        row.HasLog.ShouldBeFalse();
        row.LogStatus.State.ShouldBe(StatusState.Error);
        row.LogStatus.Text.ShouldBe(text);
        Library.ErrorMessage.ShouldBeNull();
    }

    [Fact]
    public async Task An_unexpected_failure_is_a_message_not_a_crash_and_is_logged()
    {
        _harness.LogSource.Failure = new InvalidOperationException("boom");
        await ConnectedAsync();

        await OpenAsync(LinkTo(Code));

        Library.Runs.Single().LogStatus.Text.ShouldBe("Something went wrong. Details are in the log.");
        _harness.AttachLogger.Collector.GetSnapshot().ShouldContain(record => record.Level == LogLevel.Error && record.Exception is InvalidOperationException);
    }

    [Fact]
    public async Task A_Log_that_cannot_be_saved_leaves_a_working_Run_without_a_Log()
    {
        _harness.Store.AttachLogFailure = new IOException("disk full");
        await ConnectedAsync();

        await OpenAsync(LinkTo(Code));

        var row = Library.Runs.Single();
        row.HasLog.ShouldBeFalse();
        row.LogStatus.Text.ShouldBe("Couldn't save the Log to the Library. Details are in the log.");
        _harness.Store.Runs.Single().Log.ShouldBeNull();
        _harness.Store.Runs.Single().Summary.HasLog.ShouldBeFalse();
    }

    [Fact]
    public async Task A_Run_whose_Log_failed_takes_a_good_one_when_its_link_is_opened_again()
    {
        _harness.LogSource.MakePrivate(Code);
        await ConnectedAsync();
        await OpenAsync(LinkTo(Code));
        Library.Runs.Single().HasLog.ShouldBeFalse();
        _harness.LogSource.Add(new WarcraftLogsReportJson { Code = "GoodGood12345678", Fights = [Matching] });

        await OpenAsync(LinkTo("GoodGood12345678"));

        Library.Runs.Count.ShouldBe(1);
        Library.Runs.Single().HasLog.ShouldBeTrue();
        Library.Runs.Single().LogStatus.IsShown.ShouldBeFalse();
    }

    [Fact]
    public async Task A_Run_already_in_the_Library_with_its_Log_ignores_a_second_Log_link()
    {
        await ConnectedAsync();
        await OpenAsync(LinkTo(Code));
        var requests = _harness.LogSource.Requests.Count;

        await OpenAsync(LinkTo(Code));

        Library.Runs.Count.ShouldBe(1);
        _harness.LogSource.Requests.Count.ShouldBe(requests);
    }

    [Fact]
    public async Task The_attached_Log_survives_a_restart()
    {
        await ConnectedAsync();
        await OpenAsync(LinkTo(Code, "#fight=3"));

        var restarted = _harness.Restart();
        await restarted.LoadAsync(Cancel);

        var row = restarted.Runs.Single();
        row.HasLog.ShouldBeTrue();
        row.Run.Log.ShouldBe(new LogLocator.WarcraftLogs(Code, 3));
        row.ShowsNoLog.ShouldBeFalse();
    }
}
