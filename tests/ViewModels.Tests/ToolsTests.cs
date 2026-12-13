using Microsoft.Extensions.Logging.Abstractions;
using Runwind.Core.Tools;
using Runwind.Core.WarcraftLogs;
using Runwind.Testing;
using Runwind.ViewModels.Status;
using Runwind.ViewModels.Tools;
using Shouldly;

namespace Runwind.ViewModels.Tests;

// The tools as the status list and Settings show them: the real ToolsSession over in-memory probes.
public sealed class ToolsTests
{
    private readonly Harness _harness;
    private readonly StatusBarViewModel _statusBar;

    public ToolsTests()
    {
        var auth = new InMemoryWarcraftLogsAuthSource(TimeProvider.System);
        auth.AddClient("id", "secret");
        var session = new WarcraftLogsSession(auth, new InMemoryCredentialsStore { Saved = new("id", "secret") }, TimeProvider.System, NullLogger<WarcraftLogsSession>.Instance);
        session.LoadSavedAsync(CancellationToken.None).GetAwaiter().GetResult();
        _harness = new Harness(session);
        _statusBar = new StatusBarViewModel(session, _harness.Budget, _harness.Time, new AppInfo("0.1.0"), _harness.GameDataView, _harness.ToolsView);
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private ToolViewModel Listed(Tool tool) => _statusBar.Tools.Items.Single(item => item.Tool == tool);

    [Fact]
    public async Task Each_tool_is_listed_with_its_version_and_all_is_well()
    {
        await _harness.ToolSession.CheckAllAsync(Cancel);

        _statusBar.Tools.Items.Select(item => (item.Name, item.State, item.Version, item.Line)).ShouldBe(
        [
            ("yt-dlp", StatusState.Ok, "2026.12.06", null),
            ("Deno", StatusState.Ok, "2.9.8", null),
            ("libmpv", StatusState.Ok, "0.40.0", null),
        ]);
        _statusBar.Overall.ShouldBe(StatusState.Ok);
    }

    [Fact]
    public async Task A_missing_tool_is_a_red_cross_and_turns_the_status_icon_red()
    {
        _harness.YtDlp.Installed = new ToolState.Missing("yt-dlp is not on PATH.");

        await _harness.ToolSession.CheckAllAsync(Cancel);

        Listed(Tool.YtDlp).State.ShouldBe(StatusState.Missing);
        Listed(Tool.YtDlp).Line.ShouldBe("Not found");
        Listed(Tool.YtDlp).TooltipTitle.ShouldBe("Not found");
        Listed(Tool.YtDlp).TooltipDetail.ShouldBe("yt-dlp is not on PATH.");
        Listed(Tool.Deno).State.ShouldBe(StatusState.Ok);
        _statusBar.Overall.ShouldBe(StatusState.Error);
    }

    [Fact]
    public async Task A_tool_that_is_too_old_is_a_named_failure()
    {
        _harness.Deno.Installed = new ToolState.TooOld("/usr/bin/deno", "1.46.3", "2.3.0");

        await _harness.ToolSession.CheckAllAsync(Cancel);

        Listed(Tool.Deno).State.ShouldBe(StatusState.Missing);
        Listed(Tool.Deno).Line.ShouldBe("Too old: 2.3.0 or newer is needed");
        Listed(Tool.Deno).Version.ShouldBe("1.46.3");
        _statusBar.Overall.ShouldBe(StatusState.Error);
    }
}
