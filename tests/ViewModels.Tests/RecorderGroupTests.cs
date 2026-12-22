using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging.Abstractions;
using Runwind.Core.Locations;
using Runwind.Core.Recording;
using Runwind.Core.Settings;
using Runwind.Core.Tools;
using Runwind.Core.WarcraftLogs;
using Runwind.Testing;
using Runwind.ViewModels.Status;
using Shouldly;

namespace Runwind.ViewModels.Tests;

// The Recorder group of the Status popover, over the real settings session and an in-memory Recorder status and WoW folder finder.
public class RecorderGroupTests
{
    private const string Wow = "/mnt/games/World of Warcraft";
    private const string Logs = "/mnt/games/World of Warcraft/_retail_/Logs";

    private readonly Harness _harness;
    private readonly StatusBarViewModel _statusBar;

    public RecorderGroupTests()
    {
        // Warcraft Logs connected, so that the status icon is calm unless the Recorder says otherwise.
        var auth = new InMemoryWarcraftLogsAuthSource(TimeProvider.System);
        auth.AddClient("id", "secret");
        var session = new WarcraftLogsSession(auth, new InMemoryCredentialsStore { Saved = new("id", "secret") }, TimeProvider.System, NullLogger<WarcraftLogsSession>.Instance);
        session.LoadSavedAsync(CancellationToken.None).GetAwaiter().GetResult();
        _harness = new Harness(session);
        _statusBar = new StatusBarViewModel(session, _harness.Budget, _harness.Time, new AppInfo("0.1.0"), _harness.GameDataView, _harness.ToolsView, _harness.RecorderView);
    }

    private RecorderGroupViewModel Group => _statusBar.Recorder;

    private const string Gsr = "/usr/bin/gpu-screen-recorder";

    // Every other row calm, so that the icon follows the Screen capture row alone.
    private async Task MakeAllElseCalmAsync()
    {
        _harness.Addon.State = new AddonState(AddonInstall.Current, []);
        _harness.RecorderSource.Log = new CombatLogFacts("12.1.7", true);
        await _harness.RecorderSettings.SetWowLogsFolderAsync(Logs, TestContext.Current.CancellationToken);
        await _harness.AddonSession.RefreshAsync(TestContext.Current.CancellationToken);
        await _harness.ToolSession.CheckAllAsync(TestContext.Current.CancellationToken);
        _harness.RecorderSource.Current = new RecorderStatus.Following();
    }

    private Task AutoRecordAsync(bool on) => _harness.RecorderSettings.SetAutoRecordAsync(on, TestContext.Current.CancellationToken);

    [Fact]
    public void With_Auto_record_off_the_group_is_not_listed_and_does_not_touch_the_icon()
    {
        Group.IsVisible.ShouldBeFalse();
        _statusBar.Overall.ShouldBe(StatusState.Ok);
    }

    [Fact]
    public async Task With_Auto_record_on_and_no_WoW_folder_it_asks_for_one_in_amber()
    {
        await AutoRecordAsync(true);

        Group.IsVisible.ShouldBeTrue();
        Group.WowFolder.State.ShouldBe(StatusState.Warning);
        Group.WowFolder.Message.ShouldBe("Not found · start WoW, or choose it");
        Group.WowFolder.FixLabel.ShouldBe("Choose folder…");
        Group.WowFolder.Fix.ShouldNotBeNull();
        Group.HasActivity.ShouldBeFalse();
        _statusBar.Overall.ShouldBe(StatusState.Warning);
    }

    [Fact]
    public async Task Choosing_a_WoW_folder_keeps_its_Logs_folder_and_the_group_turns_calm()
    {
        await AutoRecordAsync(true);
        _harness.WowLogs.LogsFolders[Wow] = Logs;
        _harness.FolderPicker.Next = new FolderPick.Chosen(Wow);

        await Group.ChooseFolderCommand.ExecuteAsync(null);

        _harness.RecorderSettings.WowLogsFolder.ShouldBe(Logs);
        Group.WowFolder.State.ShouldBe(StatusState.Ok);
        Group.WowFolder.Fix.ShouldBeNull();
        Group.WowFolder.Tooltip.ShouldBe($"Following the combat log in {Logs}");
        Group.LogsFolder.ShouldBe(Logs);
        Group.State.ShouldBe(StatusState.Ok);
        Group.FolderError.ShouldBeNull();
        _harness.RecorderStatusSaved().ShouldNotBeNull().WowLogsFolder.ShouldBe(Logs);
    }

    [Fact]
    public async Task A_folder_that_is_not_a_WoW_folder_is_refused_with_a_reason_and_none_is_kept()
    {
        await AutoRecordAsync(true);
        _harness.FolderPicker.Next = new FolderPick.Chosen("/home/you/Documents");

        await Group.ChooseFolderCommand.ExecuteAsync(null);

        _harness.RecorderSettings.WowLogsFolder.ShouldBeNull();
        Group.FolderError.ShouldNotBeNull().ShouldContain("isn't a WoW folder");
        Group.WowFolder.Hint.ShouldBe(Group.FolderError);
        Group.WowFolder.Fix.ShouldNotBeNull();
    }

    [Fact]
    public async Task The_space_line_says_what_the_Temporary_recordings_take_and_the_room_left()
    {
        await AutoRecordAsync(true);
        Group.DiskSpace.Hint.ShouldBeNull("the pruner has not looked yet");

        _harness.RecorderSource.Storage = new RecorderStorage(63_400_000_000, StorageLimits.Default, 412_300_000_000, FloorUnmet: false);

        Group.DiskSpace.Hint.ShouldBe("Temporary recordings 63 of 100 GB · 412 GB free");
        Group.DiskSpace.Message.ShouldBeNull();
        Group.DiskSpace.State.ShouldBe(StatusState.Ok);
    }

    [Fact]
    public async Task Under_the_floor_with_no_Temporary_recording_left_an_amber_warning_names_the_floor_and_drives_the_icon()
    {
        _harness.WowLogs.LogsFolders[Wow] = Logs;
        _harness.FolderPicker.Next = new FolderPick.Chosen(Wow);
        await AutoRecordAsync(true);
        await Group.ChooseFolderCommand.ExecuteAsync(null);
        _harness.RecorderSource.Current = new RecorderStatus.Following();

        _harness.RecorderSource.Storage = new RecorderStorage(0, StorageLimits.Default, 7_400_000_000, FloorUnmet: true);

        Group.DiskSpace.Hint.ShouldBe("Temporary recordings 0.0 of 100 GB · 7.4 GB free");
        Group.DiskSpace.Message.ShouldBe("Under 10 GB free, no temporary recordings left to delete");
        Group.DiskSpace.State.ShouldBe(StatusState.Warning);
        _statusBar.Overall.ShouldBe(StatusState.Warning);
        Group.State.ShouldBe(StatusState.Ok, "the key still records");
        Group.Overall.ShouldBe(StatusState.Warning);
    }

    [Theory]
    [InlineData(VideoCodec.Hevc, "HEVC isn't available, recording in H.264")]
    [InlineData(VideoCodec.Av1, "AV1 isn't available, recording in H.264")]
    public async Task A_codec_that_fell_back_to_H264_is_an_amber_warning_that_drives_the_icon_and_the_key_still_records(VideoCodec from, string warning)
    {
        _harness.WowLogs.LogsFolders[Wow] = Logs;
        _harness.FolderPicker.Next = new FolderPick.Chosen(Wow);
        await AutoRecordAsync(true);
        await Group.ChooseFolderCommand.ExecuteAsync(null);
        _harness.RecorderSource.Current = new RecorderStatus.Following();
        Group.CodecWarning.ShouldBeNull();

        _harness.RecorderSource.CodecFallbackFrom = from;

        Group.CodecWarning.ShouldBe(warning);
        Group.Overall.ShouldBe(StatusState.Warning);
        Group.State.ShouldBe(StatusState.Ok, "the key still records");

        _harness.RecorderSource.CodecFallbackFrom = null;

        Group.CodecWarning.ShouldBeNull();
    }

    [Fact]
    public void With_Auto_record_off_a_codec_fallback_shows_nothing()
    {
        _harness.RecorderSource.CodecFallbackFrom = VideoCodec.Hevc;

        Group.CodecWarning.ShouldBeNull();
    }

    [Fact]
    public void With_Auto_record_off_there_is_no_space_line()
    {
        _harness.RecorderSource.Storage = new RecorderStorage(1, StorageLimits.Default, 1, FloorUnmet: true);

        Group.DiskSpace.Hint.ShouldBeNull();
        Group.DiskSpace.Message.ShouldBeNull();
    }

    [Fact]
    public async Task A_cancelled_dialog_changes_nothing()
    {
        await AutoRecordAsync(true);

        await Group.ChooseFolderCommand.ExecuteAsync(null);

        _harness.RecorderSettings.WowLogsFolder.ShouldBeNull();
        Group.FolderError.ShouldBeNull();
    }

    [Fact]
    public async Task The_status_follows_the_Recorder_and_the_mid_key_warnings_show_in_amber()
    {
        _harness.WowLogs.LogsFolders[Wow] = Logs;
        _harness.FolderPicker.Next = new FolderPick.Chosen(Wow);
        await AutoRecordAsync(true);
        await Group.ChooseFolderCommand.ExecuteAsync(null);

        _harness.RecorderSource.Current = new RecorderStatus.Following();
        Group.Summary.ShouldBe("Following the combat log");
        Group.State.ShouldBe(StatusState.Ok);

        _harness.RecorderSource.Current = new RecorderStatus.Following(RecordingWarning.KeyRunningWhenRunwindOpened);
        Group.State.ShouldBe(StatusState.Warning);
        Group.Summary.ShouldBe("A key was already running when Runwind opened");
        Group.Detail.ShouldBe("It isn't recorded. The next key will be.");
        _statusBar.Overall.ShouldBe(StatusState.Warning);

        _harness.RecorderSource.Current = new RecorderStatus.Following(RecordingWarning.KeyRunningWhenLoggingStarted);
        Group.Summary.ShouldBe("Logging started mid-key");

        _harness.RecorderSource.Current = new RecorderStatus.Recording(new RecordingKey("Voidscar Arena", 2923, 16), _harness.Time.GetUtcNow());
        Group.Summary.ShouldBe("Recording Voidscar Arena +16");
        Group.State.ShouldBe(StatusState.Ok);
        Group.Detail.ShouldBeNull();
    }

    [Fact]
    public async Task Turning_Auto_record_off_hides_the_group_again()
    {
        await AutoRecordAsync(true);
        await AutoRecordAsync(false);

        Group.IsVisible.ShouldBeFalse();
        _statusBar.Overall.ShouldBe(StatusState.Ok);
    }

    [Fact]
    public async Task The_rows_are_listed_in_the_order_they_are_fixed()
    {
        await AutoRecordAsync(true);

        Group.Rows.Select(row => row.Name).ShouldBe(["WoW folder", "Combat logging", "gpu-screen-recorder", "ffmpeg", "Screen capture", "Disk space"]);
    }

    [Fact]
    public async Task Until_the_WoW_folder_is_known_Combat_logging_waits_for_it_and_drives_nothing()
    {
        await AutoRecordAsync(true);

        Group.CombatLoggingRow.State.ShouldBe(StatusState.Ok);
        Group.CombatLoggingRow.Value.ShouldBe("Needs the WoW folder");
        Group.CombatLoggingRow.Fix.ShouldBeNull();
    }

    [Fact]
    public async Task The_Combat_logging_row_carries_its_fix_and_its_warning_is_amber()
    {
        _harness.Addon.State = new AddonState(AddonInstall.NotInstalled, []);
        await AutoRecordAsync(true);
        await _harness.RecorderSettings.SetWowLogsFolderAsync(Logs, TestContext.Current.CancellationToken);
        await _harness.AddonSession.RefreshAsync(TestContext.Current.CancellationToken);

        Group.CombatLoggingRow.State.ShouldBe(StatusState.Warning);
        Group.CombatLoggingRow.Message.ShouldBe("Runwind's addon isn't installed");
        Group.CombatLoggingRow.FixLabel.ShouldBe("Install addon");
        await ((IAsyncRelayCommand)Group.CombatLoggingRow.Fix.ShouldNotBeNull()).ExecuteAsync(null);
        _harness.Addon.Copies.ShouldBe(1);
    }

    [Fact]
    public async Task A_tool_that_is_found_is_calm_with_its_version()
    {
        await AutoRecordAsync(true);
        await _harness.ToolSession.CheckAllAsync(TestContext.Current.CancellationToken);

        Group.GpuScreenRecorder.State.ShouldBe(StatusState.Ok);
        Group.GpuScreenRecorder.Value.ShouldBe("6.1.7");
        Group.Ffmpeg.State.ShouldBe(StatusState.Ok);
        Group.Ffmpeg.Value.ShouldBe("7.1.1");
        Group.GpuScreenRecorder.Fix.ShouldBeNull();
    }

    [Fact]
    public async Task A_missing_tool_is_red_Not_found_with_an_install_hint_and_Change_on_its_row_and_turns_the_icon_red()
    {
        _harness.Ffmpeg.Installed = new ToolState.Missing("ffmpeg is not on PATH.");
        await AutoRecordAsync(true);
        await _harness.ToolSession.CheckAllAsync(TestContext.Current.CancellationToken);

        Group.Ffmpeg.State.ShouldBe(StatusState.Missing);
        Group.Ffmpeg.Message.ShouldBe("Not found");
        Group.Ffmpeg.Hint.ShouldBe("Install ffmpeg with your package manager, or choose where it is.");
        Group.Ffmpeg.FixLabel.ShouldBe("Change…");
        Group.Ffmpeg.Fix.ShouldNotBeNull();
        Group.GpuScreenRecorder.State.ShouldBe(StatusState.Ok);
        _statusBar.Overall.ShouldBe(StatusState.Error);
    }

    [Fact]
    public async Task A_gpu_screen_recorder_older_than_6_1_7_is_red_Too_old()
    {
        _harness.GpuScreenRecorder.Installed = new ToolState.TooOld("/usr/bin/gpu-screen-recorder", "6.1.6", "6.1.7");
        await AutoRecordAsync(true);
        await _harness.ToolSession.CheckAllAsync(TestContext.Current.CancellationToken);

        Group.GpuScreenRecorder.State.ShouldBe(StatusState.Missing);
        Group.GpuScreenRecorder.Message.ShouldBe("Too old: 6.1.7 or newer is needed");
        Group.GpuScreenRecorder.Hint.ShouldBeNull();
        _statusBar.Overall.ShouldBe(StatusState.Error);
    }

    [Fact]
    public async Task The_tools_do_not_touch_the_icon_with_Auto_record_off()
    {
        _harness.Ffmpeg.Installed = new ToolState.Missing("ffmpeg is not on PATH.");
        await _harness.ToolSession.CheckAllAsync(TestContext.Current.CancellationToken);

        _statusBar.Overall.ShouldBe(StatusState.Ok);
    }

    [Fact]
    public async Task Before_WoW_has_ever_run_the_Screen_capture_row_is_neutral_and_says_that_KDE_asks()
    {
        await AutoRecordAsync(true);

        Group.ScreenCapture.State.ShouldBe(StatusState.Ok);
        Group.ScreenCapture.Hint.ShouldBe("KDE asks which window to record when WoW starts");
        Group.ScreenCapture.Message.ShouldBeNull();
        Group.ScreenCapture.Fix.ShouldBeNull();
    }

    [Fact]
    public async Task While_the_picker_waits_the_Screen_capture_row_is_amber_and_drives_the_icon()
    {
        await AutoRecordAsync(true);
        await MakeAllElseCalmAsync();

        _harness.Capture.ShowPicker();

        Group.ScreenCapture.State.ShouldBe(StatusState.Warning);
        Group.ScreenCapture.Message.ShouldBe("Choose the World of Warcraft window in the KDE dialog");
        Group.ScreenCapture.Fix.ShouldBeNull();
        Group.Overall.ShouldBe(StatusState.Warning);
        _statusBar.Overall.ShouldBe(StatusState.Warning);
    }

    [Fact]
    public async Task A_declined_picker_is_a_red_row_with_Try_again_that_asks_the_Recorder()
    {
        await AutoRecordAsync(true);
        await MakeAllElseCalmAsync();

        _harness.Capture.DeclinePicker();

        Group.ScreenCapture.State.ShouldBe(StatusState.Error);
        Group.ScreenCapture.Message.ShouldBe("Screen capture was declined");
        Group.ScreenCapture.FixLabel.ShouldBe("Try again");
        _statusBar.Overall.ShouldBe(StatusState.Error);

        Group.ScreenCapture.Fix!.Execute(null);

        _harness.CaptureControl.TryAgainCalls.ShouldBe(1);
    }

    [Fact]
    public async Task Capture_that_did_not_start_is_a_red_row_with_Try_again_that_asks_the_Recorder()
    {
        await AutoRecordAsync(true);
        await MakeAllElseCalmAsync();

        _harness.RecorderSource.CaptureFailure = new CaptureFailure("gpu-screen-recorder showed no frame within 10 s");

        Group.ScreenCapture.State.ShouldBe(StatusState.Error);
        Group.ScreenCapture.Message.ShouldBe("Screen capture didn't start");
        Group.ScreenCapture.Tooltip.ShouldBe("gpu-screen-recorder showed no frame within 10 s");
        Group.ScreenCapture.FixLabel.ShouldBe("Try again");
        _statusBar.Overall.ShouldBe(StatusState.Error);

        Group.ScreenCapture.Fix!.Execute(null);

        _harness.CaptureControl.TryAgainCalls.ShouldBe(1);
    }

    [Fact]
    public async Task The_failure_clears_once_capture_runs_again()
    {
        await AutoRecordAsync(true);
        await MakeAllElseCalmAsync();
        _harness.RecorderSource.CaptureFailure = new CaptureFailure("no frame");

        _harness.RecorderSource.CaptureFailure = null;

        Group.ScreenCapture.State.ShouldBe(StatusState.Ok);
        Group.ScreenCapture.Message.ShouldBeNull();
        _statusBar.Overall.ShouldBe(StatusState.Ok);
    }

    [Fact]
    public async Task Capture_that_stopped_mid_key_is_the_red_Screen_capture_stopped_row_with_Try_again()
    {
        await AutoRecordAsync(true);
        await MakeAllElseCalmAsync();

        _harness.RecorderSource.CaptureFailure = new CaptureFailure("gpu-screen-recorder stopped during the key", CaptureFailure.Stopped);

        Group.ScreenCapture.State.ShouldBe(StatusState.Error);
        Group.ScreenCapture.Message.ShouldBe("Screen capture stopped");
        Group.ScreenCapture.Tooltip.ShouldBe("gpu-screen-recorder stopped during the key");
        Group.ScreenCapture.FixLabel.ShouldBe("Try again");
    }

    [Fact]
    public async Task A_picker_that_waits_after_Try_again_is_amber_not_the_failure_still_on_show()
    {
        await AutoRecordAsync(true);
        await MakeAllElseCalmAsync();
        _harness.RecorderSource.CaptureFailure = new CaptureFailure("no frame");

        _harness.Capture.ShowPicker();

        Group.ScreenCapture.State.ShouldBe(StatusState.Warning);
        Group.ScreenCapture.Message.ShouldBe("Choose the World of Warcraft window in the KDE dialog");
    }

    [Fact]
    public async Task Once_capture_works_the_row_is_calm_with_a_quiet_Choose_window_again_that_asks_the_Recorder()
    {
        await AutoRecordAsync(true);
        await MakeAllElseCalmAsync();
        _harness.Capture.ShowPicker();

        await _harness.Capture.StartAsync(new CaptureSettings("gsr", "/rec", "/token", "/sock", new CaptureFormat()), TestContext.Current.CancellationToken);

        Group.ScreenCapture.State.ShouldBe(StatusState.Ok);
        Group.ScreenCapture.Message.ShouldBeNull();
        Group.ScreenCapture.FixLabel.ShouldBe("Choose window again");
        _statusBar.Overall.ShouldBe(StatusState.Ok);

        Group.ScreenCapture.Fix!.Execute(null);

        _harness.CaptureControl.ChooseWindowAgainCalls.ShouldBe(1);
    }

    [Fact]
    public async Task With_a_window_already_chosen_and_the_game_closed_the_row_offers_Choose_window_again_and_does_not_say_KDE_asks()
    {
        _harness.CaptureControl.HasChosenWindow = true;
        await AutoRecordAsync(true);

        Group.ScreenCapture.State.ShouldBe(StatusState.Ok);
        Group.ScreenCapture.Hint.ShouldBeNull();
        Group.ScreenCapture.FixLabel.ShouldBe("Choose window again");
    }

    [Fact]
    public async Task After_Choose_window_again_the_row_says_that_KDE_asks()
    {
        _harness.CaptureControl.HasChosenWindow = true;
        await AutoRecordAsync(true);

        Group.ScreenCapture.Fix!.Execute(null);

        Group.ScreenCapture.Hint.ShouldBe("KDE asks which window to record when WoW starts");
        Group.ScreenCapture.Fix.ShouldBeNull();
    }

    [Fact]
    public async Task A_desktop_without_the_portal_is_a_red_row_that_beats_every_other_capture_state()
    {
        _harness.GpuScreenRecorder.Installed = new ToolState.Found(Gsr, "6.2.0") { RecorderInfo = new GpuScreenRecorderInfo(RecorderCodecs.H264, RecorderCaptureOptions.None) };
        await _harness.ToolSession.CheckAllAsync(TestContext.Current.CancellationToken);
        await AutoRecordAsync(true);
        _harness.Capture.ShowPicker();

        Group.ScreenCapture.State.ShouldBe(StatusState.Error);
        Group.ScreenCapture.Message.ShouldBe("This desktop doesn't offer screen capture");
        Group.ScreenCapture.Fix.ShouldBeNull();
        _statusBar.Overall.ShouldBe(StatusState.Error);
    }

    [Fact]
    public async Task A_found_gpu_screen_recorder_that_said_nothing_about_capture_options_is_not_a_missing_portal()
    {
        _harness.GpuScreenRecorder.Installed = new ToolState.Found(Gsr, "6.2.0");
        await _harness.ToolSession.CheckAllAsync(TestContext.Current.CancellationToken);
        await AutoRecordAsync(true);

        Group.ScreenCapture.State.ShouldBe(StatusState.Ok);
    }

    [Fact]
    public async Task The_row_follows_the_engine_when_it_changes_on_another_thread()
    {
        await AutoRecordAsync(true);
        await Task.Run(() => _harness.Capture.DeclinePicker(), TestContext.Current.CancellationToken);

        Group.ScreenCapture.State.ShouldBe(StatusState.Error);
    }

    [Fact]
    public async Task A_recordings_folder_that_cannot_be_written_is_a_red_Disk_space_row_with_Change()
    {
        _harness.RecordingsFolder.Unwritable.Add(_harness.RecorderSettings.RecordingsFolder);
        await AutoRecordAsync(true);
        await _harness.Recording.SaveTask;

        Group.DiskSpace.State.ShouldBe(StatusState.Error);
        Group.DiskSpace.Message.ShouldBe($"Can't write to ~{Path.DirectorySeparatorChar}Videos{Path.DirectorySeparatorChar}Runwind");
        Group.DiskSpace.FixLabel.ShouldBe("Change…");
        _statusBar.Overall.ShouldBe(StatusState.Error);
    }

    [Fact]
    public async Task A_writable_recordings_folder_is_a_calm_Disk_space_row()
    {
        await AutoRecordAsync(true);
        await _harness.Recording.SaveTask;

        Group.DiskSpace.State.ShouldBe(StatusState.Ok);
        Group.DiskSpace.Message.ShouldBeNull();
        Group.DiskSpace.Value.ShouldBe($"~{Path.DirectorySeparatorChar}Videos{Path.DirectorySeparatorChar}Runwind");
    }

    [Fact]
    public async Task Everything_fixed_leaves_the_icon_calm_and_the_group_follows_the_log()
    {
        _harness.Addon.State = new AddonState(AddonInstall.Current, []);
        _harness.RecorderSource.Log = new CombatLogFacts("12.1.7", true);
        await AutoRecordAsync(true);
        await _harness.RecorderSettings.SetWowLogsFolderAsync(Logs, TestContext.Current.CancellationToken);
        await _harness.AddonSession.RefreshAsync(TestContext.Current.CancellationToken);
        await _harness.ToolSession.CheckAllAsync(TestContext.Current.CancellationToken);
        _harness.RecorderSource.Current = new RecorderStatus.Following();

        Group.Rows.ShouldAllBe(row => row.State == StatusState.Ok);
        Group.Overall.ShouldBe(StatusState.Ok);
        _statusBar.Overall.ShouldBe(StatusState.Ok);
    }

    [Fact]
    public async Task An_error_wins_over_a_warning_on_the_icon()
    {
        _harness.GpuScreenRecorder.Installed = new ToolState.Missing("gpu-screen-recorder is not on PATH.");
        await AutoRecordAsync(true); // no WoW folder: amber
        await _harness.ToolSession.CheckAllAsync(TestContext.Current.CancellationToken);

        Group.WowFolder.State.ShouldBe(StatusState.Warning);
        _statusBar.Overall.ShouldBe(StatusState.Error);
    }

    [Fact]
    public async Task The_popover_opens_by_itself_the_first_time_Auto_record_is_turned_on_and_not_again()
    {
        _statusBar.IsOpen.ShouldBeFalse();

        await AutoRecordAsync(true);
        _statusBar.IsOpen.ShouldBeTrue();

        _statusBar.IsOpen = false;
        await AutoRecordAsync(false);
        await AutoRecordAsync(true);
        _statusBar.IsOpen.ShouldBeFalse();
    }

    [Fact]
    public async Task Auto_record_stays_on_while_checks_fail()
    {
        _harness.Ffmpeg.Installed = new ToolState.Missing("ffmpeg is not on PATH.");
        await AutoRecordAsync(true);
        await _harness.ToolSession.CheckAllAsync(TestContext.Current.CancellationToken);

        _harness.RecorderSettings.AutoRecord.ShouldBeTrue();
        _statusBar.Overall.ShouldBe(StatusState.Error);
    }
}
