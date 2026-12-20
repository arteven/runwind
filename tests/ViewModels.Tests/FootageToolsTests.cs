using Microsoft.Extensions.Logging.Abstractions;
using Runwind.Core.Footage;
using Runwind.Core.Locations;
using Runwind.Core.Tools;
using Runwind.Core.WarcraftLogs;
using Runwind.Testing;
using Runwind.ViewModels.Replay;
using Runwind.ViewModels.Status;
using Shouldly;

namespace Runwind.ViewModels.Tests;

// Footage that needs a tool that can't be had, on the Library's status lines and in the Replay's
// picker: the real workflows and ToolsSession over in-memory probes and a scripted resolver.
public sealed class FootageToolsTests
{
    private const string TwitchVideo = "2000000010";
    private const string YouTubeVideo = "abcDEF12345";
    private const string Own = "/home/nobody/bin/yt-dlp";

    private static readonly RaiderIoRunJson Run = new()
    {
        Season = "season-design-1",
        Id = 1001,
        CompletedAt = new DateTimeOffset(2026, 12, 5, 20, 30, 0, TimeSpan.Zero),
        Videos = [new("twitch", TwitchVideo, "Healer1", 95), new("youtube", YouTubeVideo, "Tank1")],
    };

    private readonly Harness _harness;
    private readonly ShellViewModel _shell;

    public FootageToolsTests()
    {
        var auth = new InMemoryWarcraftLogsAuthSource(TimeProvider.System);
        auth.AddClient("id", "secret");
        var session = new WarcraftLogsSession(auth, new InMemoryCredentialsStore { Saved = new("id", "secret") }, TimeProvider.System, NullLogger<WarcraftLogsSession>.Instance);
        _harness = new Harness(session);
        _harness.Know(Run);
        _harness.Player.AddFootage(ScriptedFootageResolver.StreamOf(TwitchVideo), Core.Time.FootageTime.FromSeconds(3600));
        _shell = new ShellViewModel(
            session,
            _harness.Library,
            _harness.NewSettings(session),
            new StatusBarViewModel(session, _harness.Budget, _harness.Time, new AppInfo("0.1.0"), _harness.GameDataView, _harness.ToolsView, _harness.RecorderView),
            _harness.Replays,
            _harness.ViewSettings,
            _harness.GameData,
            _harness.RunLibrary,
            _harness.ToolSession,
            _harness.Footage);
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private RunRowViewModel Row => _shell.Library.Runs.ShouldHaveSingleItem();

    private void Missing(InMemoryToolProbe tool) => tool.Installed = new ToolState.Missing($"{tool.Tool.Name()} is not on PATH.");

    private async Task OpenLinkAsync()
    {
        await _shell.StartAsync(Cancel);
        _shell.Library.Link = Run.Link;
        await _shell.Library.OpenCommand.ExecuteAsync(null);
        await Task.WhenAll(Row.FootageLines.Select(line => line.Check));
    }

    private async Task<ReplayViewModel> OpenReplayAsync()
    {
        Row.OpenCommand.Execute(null);
        var replay = _shell.CurrentScreen.ShouldBeOfType<ReplayViewModel>();
        await replay.LoadTask;
        await replay.ChecksTask;
        await replay.FootageTask;
        return replay;
    }

    [Fact]
    public async Task Without_yt_dlp_every_Footage_line_says_so_and_offers_Set_path()
    {
        Missing(_harness.YtDlp);

        await OpenLinkAsync();

        Row.FootageLines.Select(line => (line.Name, line.Problem, line.ShowsToolProblem, line.ShowsProblem))
            .ShouldBe([("Healer1 · Twitch", "yt-dlp not found", true, false), ("Tank1 · YouTube", "yt-dlp not found", true, false)]);
        _harness.Resolver.Checked.ShouldBeEmpty();
        Row.FootageCells.ShouldAllBe(cell => !cell.IsUnavailable);

        Row.FootageLines[0].SetPathCommand.Execute(null);

        _shell.CurrentScreen.ShouldBe(_shell.Settings);
        _shell.Settings.Section.ShouldBe(SettingsSection.Tools);
    }

    [Fact]
    public async Task A_missing_Deno_affects_only_YouTube_Footage()
    {
        Missing(_harness.Deno);

        await OpenLinkAsync();

        var line = Row.FootageLines.ShouldHaveSingleItem();
        (line.Name, line.Problem).ShouldBe(("Tank1 · YouTube", "Deno not found"));
    }

    [Fact]
    public async Task A_yt_dlp_too_old_is_named_as_such()
    {
        _harness.YtDlp.Installed = new ToolState.TooOld("/usr/bin/yt-dlp", "2024.01.01", "2025.11.12");

        await OpenLinkAsync();

        Row.FootageLines.Select(line => line.Problem).ShouldBe(["yt-dlp too old", "yt-dlp too old"]);
    }

    [Fact]
    public async Task Without_libmpv_Footage_that_checks_out_still_says_it_cannot_play()
    {
        Missing(_harness.Libmpv);

        await OpenLinkAsync();

        Row.FootageLines.Select(line => line.Problem).ShouldBe(["libmpv not found", "libmpv not found"]);
        _harness.Resolver.Checked.Count.ShouldBe(2);
    }

    [Fact]
    public async Task A_tool_installed_since_is_found_at_the_next_open_without_a_restart()
    {
        Missing(_harness.YtDlp);
        await OpenLinkAsync();

        _harness.YtDlp.Installed = new ToolState.Found("/usr/bin/yt-dlp", "2026.12.06");
        var replay = await OpenReplayAsync();

        replay.Footage.Items.ShouldAllBe(item => item.Problem == null);
        replay.Footage.Selected.ShouldNotBeNull().Pov.ShouldBe("Healer1");
        replay.IsVideoReady.ShouldBeTrue();
    }

    [Fact]
    public async Task The_picker_says_what_is_missing_and_the_Footage_plays_once_its_path_is_set()
    {
        Missing(_harness.YtDlp);
        _harness.YtDlp.At[Own] = new ToolState.Found(Own, "2026.11.30");
        await OpenLinkAsync();
        var replay = await OpenReplayAsync();

        replay.Footage.Items.Select(item => (item.Problem, item.NeedsTool)).ShouldBe([("yt-dlp not found", true), ("yt-dlp not found", true)]);
        replay.Footage.ShowsVideo.ShouldBeFalse();

        replay.Footage.Items[0].SetPathCommand.Execute(null);
        _shell.Settings.Section.ShouldBe(SettingsSection.Tools);
        _harness.Files.Next = new FilePick.Chosen(Own);
        await _shell.Settings.Tools.Items[0].ChangeCommand.ExecuteAsync(null);
        _shell.Settings.BackCommand.Execute(null);
        await replay.ChecksTask;
        await replay.FootageTask;

        _shell.CurrentScreen.ShouldBe(replay);
        replay.Footage.Items.ShouldAllBe(item => item.Problem == null && !item.NeedsTool);
        replay.Footage.ShowsVideo.ShouldBeTrue();
        replay.IsVideoReady.ShouldBeTrue();
    }

    [Fact]
    public async Task In_the_Replay_a_missing_Deno_leaves_the_Twitch_Footage_playing()
    {
        Missing(_harness.Deno);
        await OpenLinkAsync();

        var replay = await OpenReplayAsync();

        replay.Footage.Items.Select(item => (item.Platform, item.Problem)).ShouldBe([("Twitch", null), ("YouTube", "Deno not found")]);
        replay.IsVideoReady.ShouldBeTrue();
    }

    [Fact]
    public async Task A_tool_that_turns_out_to_be_gone_when_played_is_named_and_the_status_icon_follows()
    {
        await OpenLinkAsync();
        _harness.Resolver.Set(new FootageLocator.Twitch(TwitchVideo), new FootageResolution.ToolMissing(new ToolProblem(Tool.YtDlp)));
        Missing(_harness.YtDlp);

        var replay = await OpenReplayAsync();

        replay.Footage.Items[0].Problem.ShouldBe("yt-dlp not found");
        _harness.ToolSession.ProblemOf(Tool.YtDlp).ShouldNotBeNull();
    }

    [Fact]
    public async Task A_tool_coming_back_leaves_another_Footage_that_is_playing_alone()
    {
        Missing(_harness.Deno);
        await OpenLinkAsync();
        var replay = await OpenReplayAsync();
        replay.Footage.Selected.ShouldNotBeNull().Platform.ShouldBe("Twitch");

        _harness.Deno.Installed = new ToolState.Found("/usr/bin/deno", "2.9.8");
        await _harness.ToolSession.CheckAllAsync(Cancel);
        await replay.ChecksTask;
        await replay.FootageTask;

        replay.Footage.Items.ShouldAllBe(item => item.Problem == null);
        replay.Footage.Selected.Platform.ShouldBe("Twitch");
        replay.IsVideoReady.ShouldBeTrue();
        _harness.Resolver.Resolved.ShouldBe([new FootageLocator.Twitch(TwitchVideo)]);
    }

    [Fact]
    public async Task The_chosen_Footage_that_lost_its_tool_while_opening_plays_once_the_tool_is_back()
    {
        await OpenLinkAsync();
        var twitch = new FootageLocator.Twitch(TwitchVideo);
        _harness.Resolver.Set(twitch, new FootageResolution.ToolMissing(new ToolProblem(Tool.YtDlp)));
        Missing(_harness.YtDlp);
        var replay = await OpenReplayAsync();
        replay.IsVideoReady.ShouldBeFalse();

        _harness.Resolver.Reset(twitch);
        _harness.YtDlp.Installed = new ToolState.Found("/usr/bin/yt-dlp", "2026.12.06");
        await _harness.ToolSession.CheckAllAsync(Cancel);
        await replay.ChecksTask;
        await replay.FootageTask;

        replay.Footage.Selected.ShouldNotBeNull().Platform.ShouldBe("Twitch");
        replay.IsVideoReady.ShouldBeTrue();
    }
}
