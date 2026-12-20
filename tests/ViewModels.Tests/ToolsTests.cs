using Microsoft.Extensions.Logging.Abstractions;
using Runwind.Core.Locations;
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
    // Under the harness's home folder, with this system's separators: the line shortens it to "~".
    private static readonly string Own = Path.Combine(Path.DirectorySeparatorChar.ToString(), "home", "nobody", "bin", "yt-dlp");

    private readonly Harness _harness;
    private readonly WarcraftLogsSession _session;
    private readonly StatusBarViewModel _statusBar;

    public ToolsTests()
    {
        var auth = new InMemoryWarcraftLogsAuthSource(TimeProvider.System);
        auth.AddClient("id", "secret");
        var session = new WarcraftLogsSession(auth, new InMemoryCredentialsStore { Saved = new("id", "secret") }, TimeProvider.System, NullLogger<WarcraftLogsSession>.Instance);
        session.LoadSavedAsync(CancellationToken.None).GetAwaiter().GetResult();
        _session = session;
        _harness = new Harness(session);
        _statusBar = new StatusBarViewModel(session, _harness.Budget, _harness.Time, new AppInfo("0.1.0"), _harness.GameDataView, _harness.ToolsView, _harness.RecorderView);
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
            ("libmpv", StatusState.Ok, "2.5", null),
            ("gpu-screen-recorder", StatusState.Ok, "6.1.7", null),
            ("ffmpeg", StatusState.Ok, "7.1.1", null),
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

    [Fact]
    public async Task Setting_a_path_with_Change_clears_the_error_shows_the_version_and_survives_a_restart()
    {
        _harness.YtDlp.Installed = new ToolState.Missing("yt-dlp is not on PATH.");
        _harness.YtDlp.At[Own] = new ToolState.Found(Own, "2026.11.30");
        await _harness.ToolSession.CheckAllAsync(Cancel);
        _harness.Files.Next = new FilePick.Chosen(Own);

        await Listed(Tool.YtDlp).ChangeCommand.ExecuteAsync(null);

        var line = Listed(Tool.YtDlp);
        (line.State, line.Path, line.Version, line.Line, line.HasUserPath).ShouldBe((StatusState.Ok, Path.Combine("~", "bin", "yt-dlp"), "2026.11.30", null, true));
        _statusBar.Overall.ShouldBe(StatusState.Ok);

        _harness.Restart();
        await _harness.ViewSettings.LoadAsync(Cancel);
        await _harness.ToolSession.CheckAllAsync(Cancel);

        _harness.ToolsView.Items.First(item => item.Tool == Tool.YtDlp).Version.ShouldBe("2026.11.30");
    }

    [Fact]
    public async Task A_path_with_nothing_there_stays_on_screen_and_red_until_the_default_is_used_again()
    {
        await _harness.ToolSession.CheckAllAsync(Cancel);
        _harness.Files.Next = new FilePick.Chosen("/opt/nothing");

        await Listed(Tool.Libmpv).ChangeCommand.ExecuteAsync(null);

        (Listed(Tool.Libmpv).State, Listed(Tool.Libmpv).Path, Listed(Tool.Libmpv).Line).ShouldBe((StatusState.Missing, "/opt/nothing", "Not found"));

        await Listed(Tool.Libmpv).UseDefaultCommand.ExecuteAsync(null);

        (Listed(Tool.Libmpv).State, Listed(Tool.Libmpv).Path, Listed(Tool.Libmpv).HasUserPath).ShouldBe((StatusState.Ok, "libmpv.so.2", false));
        _harness.ViewSettingsStore.Saved.ToolPaths.ShouldBeNull();
    }

    [Fact]
    public async Task Leaving_the_file_dialog_changes_nothing()
    {
        await _harness.ToolSession.CheckAllAsync(Cancel);
        _harness.Files.Next = new FilePick.Cancelled();

        await Listed(Tool.Deno).ChangeCommand.ExecuteAsync(null);

        (Listed(Tool.Deno).Path, Listed(Tool.Deno).Error).ShouldBe(("/usr/bin/deno", null));
        _harness.ViewSettingsStore.Writes.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_file_dialog_that_cannot_open_is_said_on_the_line()
    {
        _harness.Files.Next = new FilePick.Unavailable("Couldn't open a file dialog.");

        await Listed(Tool.Deno).ChangeCommand.ExecuteAsync(null);

        Listed(Tool.Deno).Error.ShouldBe("Couldn't open a file dialog.");
    }

    [Fact]
    public async Task A_path_that_cannot_be_saved_still_counts_and_says_so()
    {
        _harness.Deno.At[Own] = new ToolState.Found(Own, "2.9.0");
        _harness.ViewSettingsStore.SaveFailure = new IOException("disk full");
        _harness.Files.Next = new FilePick.Chosen(Own);

        await Listed(Tool.Deno).ChangeCommand.ExecuteAsync(null);

        (Listed(Tool.Deno).Version, Listed(Tool.Deno).Error).ShouldBe(("2.9.0", SettingsViewModel.CouldNotSave));
    }

    [Fact]
    public async Task Reset_view_settings_keeps_the_tool_paths()
    {
        _harness.Deno.At[Own] = new ToolState.Found(Own, "2.9.0");
        await _harness.ToolSession.SetPathAsync(Tool.Deno, Own, Cancel);

        await _harness.ViewSettings.ResetAsync(Cancel);

        _harness.ViewSettings.ToolPathOf(Tool.Deno).ShouldBe(Own);
        _harness.ViewSettingsStore.Saved.ToolPaths.ShouldNotBeNull()["Deno"].ShouldBe(Own);
    }

    [Fact]
    public async Task Opening_Settings_or_the_status_list_looks_again()
    {
        await _harness.ToolSession.CheckAllAsync(Cancel);
        _harness.YtDlp.Installed = new ToolState.Missing("yt-dlp is not on PATH.");

        _statusBar.ToggleOpenCommand.Execute(null);

        Listed(Tool.YtDlp).State.ShouldBe(StatusState.Missing);

        _harness.YtDlp.Installed = new ToolState.Found("/usr/bin/yt-dlp", "2026.12.07");
        var settings = _harness.NewSettings(_session);
        settings.Opened();

        settings.Tools.Items[0].Version.ShouldBe("2026.12.07");
    }

    [Fact]
    public async Task A_missing_recorder_tool_is_a_red_Not_found_in_Settings_and_the_status_icon_stays_calm()
    {
        _harness.GpuScreenRecorder.Installed = new ToolState.Missing("gpu-screen-recorder is not on PATH.");
        _harness.Ffmpeg.Installed = new ToolState.Missing("ffmpeg is not on PATH.");

        await _harness.ToolSession.CheckAllAsync(Cancel);

        foreach (var tool in new[] { Tool.GpuScreenRecorder, Tool.Ffmpeg })
        {
            Listed(tool).State.ShouldBe(StatusState.Missing);
            Listed(tool).Line.ShouldBe("Not found");
            Listed(tool).TooltipDetail.ShouldBe($"{tool.Name()} is not on PATH.");
        }

        _statusBar.Tools.StatusItems.Select(item => item.Tool).ShouldBe([Tool.YtDlp, Tool.Deno, Tool.Libmpv]);
        _statusBar.Overall.ShouldBe(StatusState.Ok);
    }

    [Fact]
    public async Task gpu_screen_recorder_older_than_6_1_7_is_too_old()
    {
        _harness.GpuScreenRecorder.Installed = new ToolState.TooOld("/usr/bin/gpu-screen-recorder", "6.1.6", "6.1.7");

        await _harness.ToolSession.CheckAllAsync(Cancel);

        Listed(Tool.GpuScreenRecorder).State.ShouldBe(StatusState.Missing);
        Listed(Tool.GpuScreenRecorder).Line.ShouldBe("Too old: 6.1.7 or newer is needed");
        Listed(Tool.GpuScreenRecorder).Version.ShouldBe("6.1.6");
        _harness.ToolSession.ProblemOf(Tool.GpuScreenRecorder).ShouldBe(new ToolProblem(Tool.GpuScreenRecorder, TooOld: true));
    }

    [Fact]
    public async Task What_gpu_screen_recorder_can_do_is_kept_and_read_again_when_its_path_changes()
    {
        await _harness.ToolSession.CheckAllAsync(Cancel);
        _harness.ToolSession.RecorderInfo.ShouldBe(new GpuScreenRecorderInfo(RecorderCodecs.H264 | RecorderCodecs.Hevc | RecorderCodecs.Av1, RecorderCaptureOptions.Portal));

        _harness.GpuScreenRecorder.At[Own] = new ToolState.Found(Own, "6.2.0") { RecorderInfo = new GpuScreenRecorderInfo(RecorderCodecs.H264, RecorderCaptureOptions.None) };
        await _harness.ToolSession.SetPathAsync(Tool.GpuScreenRecorder, Own, Cancel);

        _harness.ToolSession.RecorderInfo.ShouldBe(new GpuScreenRecorderInfo(RecorderCodecs.H264, RecorderCaptureOptions.None));
        _harness.GpuScreenRecorder.Probed.ShouldBe([null, Own]);
    }
}
