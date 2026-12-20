using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Runwind.Core.Footage;
using Runwind.Core.Library;
using Runwind.Core.Runs;
using Runwind.Core.WarcraftLogs;
using Runwind.Testing;
using Shouldly;

namespace Runwind.ViewModels.Tests;

// Opening a Run from a Raider.IO link, through the Library screen's ViewModel over the real Core
// with the in-memory Run origin and Library store.
public class LibraryTests
{
    private const string ClientId = "client-id-1234";
    private const string ClientSecret = "super-secret-5678";

    private readonly InMemoryWarcraftLogsAuthSource _auth = new(TimeProvider.System);
    private readonly InMemoryCredentialsStore _credentials = new();
    private readonly Harness _harness;

    private static readonly RaiderIoRunJson Timed = new()
    {
        Season = "season-tww-3",
        Id = 100,
        Dungeon = "Den of Nalorakk",
        Level = 24,
        Region = "US",
        CompletedAt = new DateTimeOffset(2026, 12, 5, 20, 30, 0, TimeSpan.Zero),
        ClearTime = new TimeSpan(0, 28, 27),
        Timer = new TimeSpan(0, 33, 0),
        Chests = 1,
        Videos = [new("twitch", "2100000001", "Healer1", 90), new("youtube", "abcDEF12345", "Tank1")],
    };

    private static readonly RaiderIoRunJson Depleted = new()
    {
        Season = "season-tww-3",
        Id = 200,
        Dungeon = "Blinding Vale",
        Level = 18,
        Region = "EU",
        CompletedAt = new DateTimeOffset(2026, 12, 1, 18, 0, 0, TimeSpan.Zero),
        ClearTime = new TimeSpan(0, 36, 2),
        Timer = new TimeSpan(0, 33, 0),
        Chests = 0,
        Roster =
        [
            new("Tank1", "tank", "Blood", "Death Knight"),
            new("Healer1", "healer", "Mistweaver", "Monk"),
            new("Dps1", "dps", "Fury", "Warrior"),
        ],
    };

    public LibraryTests()
    {
        _auth.AddClient(ClientId, ClientSecret);
        var session = new WarcraftLogsSession(_auth, _credentials, TimeProvider.System, NullLogger<WarcraftLogsSession>.Instance);
        _harness = new Harness(session);
        _harness.Know(Timed);
        _harness.Know(Depleted);
    }

    private LibraryViewModel Library => _harness.Library;

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private async Task ConnectedAsync()
    {
        _credentials.Saved = new WarcraftLogsCredentials(ClientId, ClientSecret);
        await _harness.Library.LoadAsync(Cancel);
        await _harness.Session.LoadSavedAsync(Cancel);
    }

    private async Task OpenAsync(string link)
    {
        Library.Link = link;
        await Library.OpenCommand.ExecuteAsync(null);
    }

    // The paste field and Open

    [Fact]
    public async Task Until_Warcraft_Logs_is_connected_the_paste_field_and_Open_are_off()
    {
        await Library.LoadAsync(Cancel);
        await _harness.Session.LoadSavedAsync(Cancel);

        Library.CanPaste.ShouldBeFalse();
        Library.Placeholder.ShouldBe("Connect Warcraft Logs first");
        Library.Link = Timed.Link;
        Library.OpenCommand.CanExecute(null).ShouldBeFalse();
    }

    [Fact]
    public async Task Connecting_Warcraft_Logs_turns_the_paste_field_on()
    {
        await Library.LoadAsync(Cancel);
        await _harness.Session.LoadSavedAsync(Cancel);

        Library.ConnectForm.ClientId = ClientId;
        Library.ConnectForm.ClientSecret = ClientSecret;
        await Library.ConnectForm.ConnectCommand.ExecuteAsync(null);

        Library.CanPaste.ShouldBeTrue();
        Library.Placeholder.ShouldBe("Paste a Raider.IO run link");
    }

    [Fact]
    public async Task Open_waits_for_a_link()
    {
        await ConnectedAsync();

        Library.OpenCommand.CanExecute(null).ShouldBeFalse();
        Library.Link = "   ";
        Library.OpenCommand.CanExecute(null).ShouldBeFalse();
        Library.Link = Timed.Link;
        Library.OpenCommand.CanExecute(null).ShouldBeTrue();
    }

    // The filter

    [Fact]
    public async Task Typing_in_the_filter_narrows_the_rows_and_the_count()
    {
        await ConnectedAsync();
        await OpenAsync(Depleted.Link);
        await OpenAsync(Timed.Link);

        Library.Filter = "blinding";

        Library.Runs.Select(row => row.DungeonLevel).ShouldBe(["Blinding Vale +18"]);
        Library.RunCount.ShouldBe(1);
    }

    [Fact]
    public async Task Clearing_the_filter_brings_every_Run_back_newest_first()
    {
        await ConnectedAsync();
        await OpenAsync(Depleted.Link);
        await OpenAsync(Timed.Link);
        Library.Filter = "blinding";

        Library.Filter = string.Empty;

        Library.Runs.Select(row => row.DungeonLevel).ShouldBe(["Den of Nalorakk +24", "Blinding Vale +18"]);
        Library.RunCount.ShouldBe(2);
    }

    [Theory]
    [InlineData("BLINDING", "Blinding Vale +18")]
    [InlineData("+24", "Den of Nalorakk +24")]
    [InlineData("dps2", "Den of Nalorakk +24")]
    [InlineData("twitch", "Den of Nalorakk +24")]
    [InlineData("depleted", "Blinding Vale +18")]
    [InlineData("dec 5", "Den of Nalorakk +24")]
    [InlineData("  vale   depleted  ", "Blinding Vale +18")]
    public async Task The_filter_matches_what_the_table_shows_ignoring_case_and_extra_spaces(string filter, string expected)
    {
        await ConnectedAsync();
        await OpenAsync(Depleted.Link);
        await OpenAsync(Timed.Link);

        Library.Filter = filter;

        Library.Runs.Select(row => row.DungeonLevel).ShouldBe([expected]);
    }

    [Theory]
    [InlineData("eu")]
    [InlineData("us")]
    public async Task The_filter_ignores_the_Region_which_the_table_no_longer_shows(string filter)
    {
        await ConnectedAsync();
        await OpenAsync(Depleted.Link);
        await OpenAsync(Timed.Link);

        Library.Filter = filter;

        Library.Runs.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_filter_finds_Runs_with_no_Log()
    {
        await ConnectedAsync();
        await OpenAsync(Depleted.Link);
        await OpenAsync(Timed.Link);

        Library.Filter = "no log";

        Library.Runs.Count.ShouldBe(2);
    }

    [Fact]
    public async Task Every_word_of_the_filter_must_match()
    {
        await ConnectedAsync();
        await OpenAsync(Depleted.Link);
        await OpenAsync(Timed.Link);

        Library.Filter = "vale us";

        Library.Runs.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_filter_that_matches_nothing_is_an_empty_table_with_a_note_not_an_error()
    {
        await ConnectedAsync();
        await OpenAsync(Timed.Link);

        Library.Filter = "nowhere";

        Library.Runs.ShouldBeEmpty();
        Library.RunCount.ShouldBe(0);
        Library.ShowsNoMatch.ShouldBeTrue();
        Library.NoMatchText.ShouldBe("No Run matches “nowhere”.");
        Library.HasLibraryRuns.ShouldBeTrue();
        Library.ErrorMessage.ShouldBeNull();
        Library.LoadErrorMessage.ShouldBeNull();

        Library.Filter = string.Empty;
        Library.ShowsNoMatch.ShouldBeFalse();
    }

    [Fact]
    public async Task A_blank_filter_is_no_filter()
    {
        await ConnectedAsync();
        await OpenAsync(Timed.Link);

        Library.Filter = "   ";

        Library.Runs.Count.ShouldBe(1);
        Library.ShowsNoMatch.ShouldBeFalse();
    }

    [Fact]
    public async Task The_filter_is_only_available_once_the_Library_has_a_Run()
    {
        await ConnectedAsync();
        Library.HasLibraryRuns.ShouldBeFalse();

        await OpenAsync(Timed.Link);

        Library.HasLibraryRuns.ShouldBeTrue();
    }

    [Fact]
    public async Task Opening_a_Run_the_filter_hides_clears_the_filter_so_it_shows_selected()
    {
        await ConnectedAsync();
        await OpenAsync(Depleted.Link);
        Library.Filter = "blinding";

        await OpenAsync(Timed.Link);

        Library.Filter.ShouldBeEmpty();
        Library.Runs.Count.ShouldBe(2);
        Library.SelectedRun.ShouldBeSameAs(Library.Runs[0]);
    }

    [Fact]
    public async Task A_new_Run_that_matches_the_filter_joins_the_filtered_rows()
    {
        await ConnectedAsync();
        await OpenAsync(Depleted.Link);
        Library.Filter = "e";

        await OpenAsync(Timed.Link);

        Library.Filter.ShouldBe("e");
        Library.Runs.Select(row => row.DungeonLevel).ShouldBe(["Den of Nalorakk +24", "Blinding Vale +18"]);
    }

    [Fact]
    public async Task The_filter_is_not_saved_between_sessions()
    {
        await ConnectedAsync();
        await OpenAsync(Timed.Link);
        Library.Filter = "nalorakk";

        var next = _harness.Restart();
        await next.LoadAsync(Cancel);

        next.Filter.ShouldBeEmpty();
        next.Runs.Count.ShouldBe(1);
    }

    // Opening

    [Fact]
    public async Task A_link_creates_a_Run_that_appears_at_once_as_the_top_row()
    {
        await ConnectedAsync();
        await OpenAsync(Depleted.Link);

        await OpenAsync(Timed.Link);

        Library.Runs.Select(row => row.DungeonLevel).ShouldBe(["Den of Nalorakk +24", "Blinding Vale +18"]);
        Library.RunCount.ShouldBe(2);
        Library.SelectedRun.ShouldBeSameAs(Library.Runs[0]);
        Library.Link.ShouldBeEmpty();
        Library.ErrorMessage.ShouldBeNull();
    }

    [Fact]
    public async Task The_old_raider_io_link_form_opens_the_same_Run()
    {
        await ConnectedAsync();

        await OpenAsync(Timed.OldLink);

        Library.Runs.ShouldHaveSingleItem().DungeonLevel.ShouldBe("Den of Nalorakk +24");
    }

    [Fact]
    public async Task A_row_shows_what_the_Run_is()
    {
        await ConnectedAsync();

        await OpenAsync(Timed.Link);

        var row = Library.Runs.Single();
        row.DungeonLevel.ShouldBe("Den of Nalorakk +24");
        row.Date.ShouldBe("Dec 5");
        row.Clear.ShouldBe("28:27");
        row.Timer.ShouldBe("33:00");
        row.OutcomeText.ShouldBe("+1");
        row.HealerName.ShouldBe("Healer1");
        row.HealerClassSlug.ShouldBe("shaman");
        row.Party.ShouldBe("Tank1  Dps1  Dps2  Dps3");
        row.FootagePlatforms.ShouldBe("Twitch, YouTube");
        row.FootageTooltip.ShouldBe($"Healer1 · Twitch{Environment.NewLine}Tank1 · YouTube");
        row.ShowsNoLog.ShouldBeTrue();
    }

    [Fact]
    public async Task A_depleted_Run_without_Footage_says_so_as_text()
    {
        await ConnectedAsync();

        await OpenAsync(Depleted.Link);

        var row = Library.Runs.Single();
        row.OutcomeText.ShouldBe("Depleted");
        row.Clear.ShouldBe("36:02");
        row.FootagePlatforms.ShouldBe("—");
        row.HealerClassSlug.ShouldBe("monk");
    }

    [Fact]
    public async Task The_date_is_in_the_users_time_zone()
    {
        await ConnectedAsync();
        _harness.Time.SetLocalTimeZone(TimeZoneInfo.CreateCustomTimeZone("test", TimeSpan.FromHours(5), "test", "test"));
        await Library.LoadAsync(Cancel);

        await OpenAsync(Timed.Link);

        // 20:30 UTC on Dec 5 is 01:30 on Dec 6 five hours east.
        Library.Runs.Single().Date.ShouldBe("Dec 6");
    }

    [Fact]
    public async Task The_new_Run_is_kept_with_its_snapshot_and_survives_a_restart()
    {
        await ConnectedAsync();
        await OpenAsync(Timed.Link);

        await _harness.Restart().LoadAsync(Cancel);

        var row = Library.Runs.ShouldHaveSingleItem();
        row.DungeonLevel.ShouldBe("Den of Nalorakk +24");
        row.FootagePlatforms.ShouldBe("Twitch, YouTube");
        (await _harness.Store.ReadFileAsync(row.Id, RaiderIoRunFactsReader.SnapshotFileName, Cancel)).ShouldBe(Timed.ToBytes());
    }

    [Fact]
    public async Task After_a_restart_the_Runs_are_newest_first()
    {
        await ConnectedAsync();
        await OpenAsync(Depleted.Link);
        _harness.Time.Advance(TimeSpan.FromMinutes(1));
        await OpenAsync(Timed.Link);

        await _harness.Restart().LoadAsync(Cancel);

        Library.Runs.Select(row => row.DungeonLevel).ShouldBe(["Den of Nalorakk +24", "Blinding Vale +18"]);
    }

    // The same Run again

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Pasting_the_same_Run_again_in_either_form_creates_no_second_Run_and_selects_its_row(bool oldForm)
    {
        await ConnectedAsync();
        await OpenAsync(Timed.Link);
        await OpenAsync(Depleted.Link);
        var requests = _harness.Origin.Requests.Count;

        await OpenAsync(oldForm ? Timed.OldLink : Timed.Link);

        Library.Runs.Count.ShouldBe(2);
        _harness.Store.Runs.Count.ShouldBe(2);
        Library.SelectedRun.ShouldBeSameAs(Library.Runs[1]);
        Library.ErrorMessage.ShouldBeNull();
        Library.Link.ShouldBeEmpty();
        _harness.Origin.Requests.Count.ShouldBe(requests, "A Run the Library already has is not fetched again.");
    }

    [Fact]
    public async Task A_Run_from_an_earlier_session_is_found_too()
    {
        await ConnectedAsync();
        await OpenAsync(Timed.Link);
        await _harness.Restart().LoadAsync(Cancel);

        await OpenAsync(Timed.OldLink);

        Library.Runs.ShouldHaveSingleItem();
        Library.SelectedRun.ShouldBeSameAs(Library.Runs[0]);
    }

    // Errors

    [Theory]
    [InlineData("hello there")]
    [InlineData("https://example.com/mythic-plus-runs/season-tww-3/100-24-x")]
    public async Task A_bad_link_is_one_red_line_and_no_Run(string text)
    {
        await ConnectedAsync();

        await OpenAsync(text);

        Library.ErrorMessage.ShouldBe("That isn't a Raider.IO run link. It should look like raider.io/mythic-plus-runs/…");
        Library.Runs.ShouldBeEmpty();
        _harness.Store.Runs.ShouldBeEmpty();
        _harness.Origin.Requests.ShouldBeEmpty();
        Library.Link.ShouldBe(text);
    }

    [Fact]
    public async Task An_unknown_Run_is_one_red_line_and_no_Run()
    {
        await ConnectedAsync();

        await OpenAsync("https://raiderio.com/mythic-plus-runs/season-tww-3/999-24-nowhere");

        Library.ErrorMessage.ShouldBe("Raider.IO doesn't know this run. Check the link.");
        Library.Runs.ShouldBeEmpty();
        _harness.Store.Runs.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_network_error_is_one_red_line_and_no_Run()
    {
        await ConnectedAsync();
        _harness.Origin.Forced = new RunOriginResponse.Unavailable("Can't reach Raider.IO");

        await OpenAsync(Timed.Link);

        Library.ErrorMessage.ShouldBe("Can't reach Raider.IO. Check your connection and try again.");
        Library.Runs.ShouldBeEmpty();
        _harness.Store.Runs.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(null, "Raider.IO is limiting requests. Try again in a minute.")]
    [InlineData(45, "Raider.IO is limiting requests. Try again in 45 seconds.")]
    [InlineData(300, "Raider.IO is limiting requests. Try again in 5 minutes.")]
    public async Task A_rate_limit_is_one_red_line_and_no_Run(int? seconds, string message)
    {
        await ConnectedAsync();
        _harness.Origin.Forced = new RunOriginResponse.RateLimited(seconds is null ? null : TimeSpan.FromSeconds(seconds.Value));

        await OpenAsync(Timed.Link);

        Library.ErrorMessage.ShouldBe(message);
        Library.Runs.ShouldBeEmpty();
        _harness.Store.Runs.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_response_Runwind_cannot_read_is_one_red_line_and_a_logged_error()
    {
        await ConnectedAsync();
        _harness.Origin.Add(new RunOrigin.RaiderIo("season-tww-3", 300), "{}"u8.ToArray());

        await OpenAsync("https://raiderio.com/mythic-plus-runs/season-tww-3/300-24-x");

        Library.ErrorMessage.ShouldBe("Raider.IO sent something Runwind can't read. Details are in the log.");
        Library.Runs.ShouldBeEmpty();
        _harness.OpenLogger.Collector.GetSnapshot().ShouldContain(record => record.Level == LogLevel.Error);
    }

    [Fact]
    public async Task A_Run_that_cannot_be_saved_is_one_red_line_and_no_row()
    {
        await ConnectedAsync();
        _harness.Store.AddFailure = new IOException("disk full");

        await OpenAsync(Timed.Link);

        Library.ErrorMessage.ShouldBe("Couldn't save the Run to the Library. Details are in the log.");
        Library.Runs.ShouldBeEmpty();
        _harness.OpenLogger.Collector.GetSnapshot().ShouldContain(record => record.Level == LogLevel.Error);
    }

    [Fact]
    public async Task Anything_unexpected_ends_as_a_message_not_a_crash()
    {
        await ConnectedAsync();
        _harness.Origin.Failure = new InvalidOperationException("boom");

        await OpenAsync(Timed.Link);

        Library.ErrorMessage.ShouldBe("Something went wrong. Details are in the log.");
        Library.Runs.ShouldBeEmpty();
        _harness.OpenLogger.Collector.GetSnapshot().ShouldContain(record => record.Level == LogLevel.Error && record.Exception is InvalidOperationException);
    }

    [Fact]
    public async Task Editing_the_link_clears_the_error()
    {
        await ConnectedAsync();
        await OpenAsync("nonsense");
        Library.ErrorMessage.ShouldNotBeNull();

        Library.Link = "nonsens";

        Library.ErrorMessage.ShouldBeNull();
    }

    [Fact]
    public async Task A_later_good_link_works_after_an_error()
    {
        await ConnectedAsync();
        await OpenAsync("nonsense");

        await OpenAsync(Timed.Link);

        Library.ErrorMessage.ShouldBeNull();
        Library.Runs.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task While_a_Run_is_opening_Open_is_off_so_a_second_press_does_nothing()
    {
        await ConnectedAsync();
        var gate = new TaskCompletionSource();
        _harness.Origin.Gate = gate.Task;
        Library.Link = Timed.Link;

        var opening = Library.OpenCommand.ExecuteAsync(null);

        Library.IsOpening.ShouldBeTrue();
        Library.OpenCommand.CanExecute(null).ShouldBeFalse();
        gate.SetResult();
        await opening;
        Library.IsOpening.ShouldBeFalse();
        Library.Runs.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task A_cancelled_open_creates_nothing_and_shows_nothing()
    {
        await ConnectedAsync();
        using var cancel = new CancellationTokenSource();
        var gate = new TaskCompletionSource();
        _harness.Origin.Gate = gate.Task.WaitAsync(cancel.Token);
        Library.Link = Timed.Link;

        var opening = Library.OpenCommand.ExecuteAsync(null);
        await cancel.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => opening);
        Library.Runs.ShouldBeEmpty();
        Library.ErrorMessage.ShouldBeNull();
        Library.IsOpening.ShouldBeFalse();
    }

    [Fact]
    public async Task Opening_logs_what_happened()
    {
        await ConnectedAsync();

        await OpenAsync(Timed.Link);

        _harness.OpenLogger.Collector.GetSnapshot().ShouldContain(record => record.Level == LogLevel.Information && record.Message.StartsWith("Opened raiderio:season-tww-3/100 as ", StringComparison.Ordinal));
    }
}
