using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Runwind.Core.Footage;
using Runwind.Core.Library;
using Runwind.Core.Tools;
using Runwind.Core.WarcraftLogs;
using Runwind.Testing;
using Runwind.ViewModels.Replay;
using Runwind.ViewModels.Status;
using Shouldly;

namespace Runwind.ViewModels.Tests;

// The availability check as the Library shows it: the lines under a Run being opened, and the Footage
// column afterwards. The real check workflow over a scripted resolver, in the whole window, since the
// lines go when the Library is left.
public class FootageAvailabilityTests
{
    private const string HealerVideo = "2000000010";
    private const string DpsVideo = "2000000020";

    private static readonly FootageLocator Healers = new FootageLocator.Twitch(HealerVideo);
    private static readonly FootageLocator Dps = new FootageLocator.Twitch(DpsVideo);

    private static readonly RaiderIoRunJson Run = new()
    {
        Season = "season-design-1",
        Id = 1001,
        CompletedAt = new DateTimeOffset(2026, 12, 5, 20, 30, 0, TimeSpan.Zero),
        Videos = [new("twitch", HealerVideo, "Healer1", 95), new("youtube", "abcDEF12345", "Tank1"), new("twitch", DpsVideo, "Dps1", 40)],
    };

    private readonly Harness _harness;
    private readonly WarcraftLogsSession _session;
    private ShellViewModel _shell;

    public FootageAvailabilityTests()
    {
        var auth = new InMemoryWarcraftLogsAuthSource(TimeProvider.System);
        auth.AddClient("client-id-1234", "super-secret-5678");
        var credentials = new InMemoryCredentialsStore { Saved = new WarcraftLogsCredentials("client-id-1234", "super-secret-5678") };
        _session = new WarcraftLogsSession(auth, credentials, TimeProvider.System, NullLogger<WarcraftLogsSession>.Instance);
        _harness = new Harness(_session);
        _harness.Know(Run);
        _shell = NewShell();
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private LibraryViewModel Library => _shell.Library;

    private ScriptedFootageResolver Resolver => _harness.Resolver;

    private RunRowViewModel Row => Library.Runs.ShouldHaveSingleItem();

    private ShellViewModel NewShell() => new(
        _session,
        _harness.Library,
        _harness.NewSettings(_session),
        new StatusBarViewModel(_session, _harness.Budget, _harness.Time, new AppInfo("0.1.0"), _harness.GameDataView, _harness.ToolsView, _harness.RecorderView),
        _harness.Replays,
        _harness.ViewSettings, _harness.GameData, _harness.RunLibrary, _harness.ToolSession, _harness.Footage);

    private async Task OpenLinkAsync()
    {
        await _shell.StartAsync(Cancel);
        Library.Link = Run.Link;
        await Library.OpenCommand.ExecuteAsync(null);
    }

    private static Task ChecksOf(RunRowViewModel row) => Task.WhenAll(row.FootageLines.Select(line => line.Check));

    [Fact]
    public async Task A_new_Run_has_a_line_per_Footage_while_it_is_checked_and_Open_does_not_wait()
    {
        var gate = new TaskCompletionSource();
        Resolver.CheckGate = gate.Task;

        await OpenLinkAsync();

        Row.FootageLines.Select(line => (line.Name, line.IsChecking, line.Problem))
            .ShouldBe([("Healer1 · Twitch", true, null), ("Tank1 · YouTube", true, null), ("Dps1 · Twitch", true, null)]);
        Row.CanOpenReplay.ShouldBeTrue();
        Row.OpenCommand.CanExecute(null).ShouldBeTrue();
    }

    [Fact]
    public async Task Open_shows_beside_the_lines_off_while_the_Log_downloads_and_on_once_it_is_in()
    {
        var checks = new TaskCompletionSource();
        var download = new TaskCompletionSource();
        Resolver.CheckGate = checks.Task;
        _harness.LogSource.Gate = download.Task;
        var logLink = _harness.KnowLogOf(Run);
        await _shell.StartAsync(Cancel);
        Library.Link = Run.Link;
        Library.LogLink = logLink;

        var opening = Library.OpenCommand.ExecuteAsync(null);

        Row.ShowsOpenWithoutHover.ShouldBeTrue();
        Row.ShowsOpenButton.ShouldBeTrue();
        Row.OpenCommand.CanExecute(null).ShouldBeFalse();

        download.SetResult();
        await opening;

        Row.LogStatus.IsShown.ShouldBeFalse();
        Row.ShowsOpenWithoutHover.ShouldBeTrue();
        Row.OpenCommand.CanExecute(null).ShouldBeTrue();
    }

    // Open turning teal is the only sign the Log is in, so it must not go with the last Footage line.
    [Fact]
    public async Task Open_stays_on_the_row_when_every_Footage_checks_out_while_the_Log_downloads()
    {
        var download = new TaskCompletionSource();
        _harness.LogSource.Gate = download.Task;
        var logLink = _harness.KnowLogOf(Run);
        await _shell.StartAsync(Cancel);
        Library.Link = Run.Link;
        Library.LogLink = logLink;

        var opening = Library.OpenCommand.ExecuteAsync(null);
        await ChecksOf(Row);

        Row.FootageLines.ShouldBeEmpty();
        Row.ShowsOpenWithoutHover.ShouldBeTrue();
        Row.OpenCommand.CanExecute(null).ShouldBeFalse();

        download.SetResult();
        await opening;

        Row.ShowsStatusLines.ShouldBeFalse();
        Row.ShowsOpenWithoutHover.ShouldBeTrue();
        Row.OpenCommand.CanExecute(null).ShouldBeTrue();

        Library.OpenSettingsCommand.Execute(null);
        Row.ShowsOpenWithoutHover.ShouldBeFalse();
    }

    [Fact]
    public async Task A_Run_without_a_Log_keeps_Open_for_the_pointer()
    {
        Resolver.CheckGate = new TaskCompletionSource().Task;

        await OpenLinkAsync();

        Row.ShowsOpenWithoutHover.ShouldBeFalse();
        Row.ShowsOpenButton.ShouldBeTrue();
    }

    [Fact]
    public async Task A_line_vanishes_when_its_Footage_checks_out_and_the_block_with_the_last_one()
    {
        var gate = new TaskCompletionSource();
        Resolver.CheckGate = gate.Task;
        await OpenLinkAsync();
        var checks = ChecksOf(Row);

        gate.SetResult();
        await checks;

        Row.FootageLines.ShouldBeEmpty();
        Row.ShowsStatusLines.ShouldBeFalse();
        Row.FootageCells.ShouldAllBe(cell => !cell.IsUnavailable);
        Row.FootagePlatforms.ShouldBe("Twitch, YouTube");
    }

    [Theory]
    [InlineData("the video was removed")]
    [InlineData("the video is private")]
    public async Task Removed_or_private_Footage_stays_on_its_line_and_is_struck_through_in_the_column(string reason)
    {
        Resolver.Set(Healers, new FootageResolution.Unavailable(reason));

        await OpenLinkAsync();

        var line = Row.FootageLines.ShouldHaveSingleItem();
        line.Name.ShouldBe("Healer1 · Twitch");
        line.IsChecking.ShouldBeFalse();
        line.Problem.ShouldBe($"Twitch: {reason} · checked on open");
        line.ShowsProblem.ShouldBeTrue();
        // The healer's and the damage dealer's Twitch differ, so both show.
        Row.FootagePlatforms.ShouldBe("Twitch, Twitch, YouTube");
        Row.FootageCells.Select(cell => (cell.Platform, cell.IsUnavailable))
            .ShouldBe([("Twitch", true), ("Twitch", false), ("YouTube", false)]);
        Row.FootageTooltip.ShouldBe(string.Join(
            Environment.NewLine,
            $"Healer1 · Twitch: {reason} · checked Dec 6",
            "Tank1 · YouTube",
            "Dps1 · Twitch"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_problem_lines_are_gone_once_the_Library_is_left(bool toSettings)
    {
        Resolver.Set(Healers, new FootageResolution.Unavailable("the video was removed"));
        await OpenLinkAsync();
        Row.FootageLines.ShouldNotBeEmpty();

        if (toSettings)
        {
            Library.OpenSettingsCommand.Execute(null);
            _shell.Settings.BackCommand.Execute(null);
        }
        else
        {
            Row.OpenCommand.Execute(null);
            _shell.CurrentScreen.ShouldBeOfType<ReplayViewModel>().BackCommand.Execute(null);
        }

        Row.FootageLines.ShouldBeEmpty();
        Row.ShowsStatusLines.ShouldBeFalse();
        Row.FootageCells[0].IsUnavailable.ShouldBeTrue();
    }

    [Fact]
    public async Task The_last_check_and_its_time_survive_a_restart()
    {
        Resolver.Set(Healers, new FootageResolution.Unavailable("the video was removed"));
        await OpenLinkAsync();
        var checkedAt = _harness.Time.GetUtcNow();

        _harness.Restart();
        _shell = NewShell();
        _harness.Time.Advance(TimeSpan.FromDays(2));
        await _shell.StartAsync(Cancel);

        var kept = _harness.Store.Runs.ShouldHaveSingleItem();
        kept.Footage[0].Check.ShouldBe(new FootageCheck(checkedAt, "the video was removed"));
        kept.Footage[1].Check.ShouldBe(new FootageCheck(checkedAt, null));
        kept.Footage[2].Check.ShouldBe(new FootageCheck(checkedAt, null));
        Row.FootageCells[0].IsUnavailable.ShouldBeTrue();
        Row.FootageTooltip.ShouldContain("checked Dec 6");
        Row.FootageLines.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("tool", "yt-dlp not found")]
    [InlineData("unknown", "Twitch: yt-dlp took too long · checked on open")]
    public async Task A_check_that_learns_nothing_about_the_video_shows_on_its_line_and_is_not_kept(string cause, string problem)
    {
        Resolver.SetCheck(Healers, LearntNothing(cause));

        await OpenLinkAsync();

        Row.FootageLines.ShouldHaveSingleItem().Problem.ShouldBe(problem);
        Row.FootageCells[0].IsUnavailable.ShouldBeFalse();
        _harness.Store.Runs.Single().Footage[0].Check.ShouldBeNull();
    }

    [Theory]
    [InlineData("tool")]
    [InlineData("unknown")]
    public async Task A_check_that_learns_nothing_about_the_video_keeps_what_was_known(string cause)
    {
        Resolver.Set(Healers, new FootageResolution.Unavailable("the video was removed"));
        await OpenLinkAsync();
        var known = _harness.Store.Runs.Single().Footage[0].Check.ShouldNotBeNull();
        Resolver.SetCheck(Healers, LearntNothing(cause));
        _harness.Time.Advance(TimeSpan.FromDays(1));

        Row.OpenCommand.Execute(null);

        _harness.Store.Runs.Single().Footage[0].Check.ShouldBe(known);
    }

    private static FootageAvailability LearntNothing(string cause) =>
        cause == "tool" ? new FootageAvailability.ToolMissing(new ToolProblem(Tool.YtDlp)) : new FootageAvailability.Unknown("yt-dlp took too long");

    [Fact]
    public async Task A_check_that_cannot_be_saved_still_shows_and_the_app_goes_on()
    {
        Resolver.Set(Healers, new FootageResolution.Unavailable("the video was removed"));
        _harness.Store.SaveFailure = new UnauthorizedAccessException("read-only");

        await OpenLinkAsync();

        Row.FootageCells[0].IsUnavailable.ShouldBeTrue();
        Row.FootageLines.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Each_check_is_logged_with_what_it_found()
    {
        Resolver.Set(Healers, new FootageResolution.Unavailable("the video was removed"));

        await OpenLinkAsync();

        var records = _harness.CheckLogger.Collector.GetSnapshot();
        records.ShouldContain(record => record.Level == LogLevel.Warning && record.Message.Contains(HealerVideo) && record.Message.Contains("removed"));
        records.ShouldContain(record => record.Level == LogLevel.Information && record.Message.Contains(DpsVideo));
    }
}
