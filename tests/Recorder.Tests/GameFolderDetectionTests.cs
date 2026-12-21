using Runwind.Core.Settings;
using Runwind.Core.Tools;
using Runwind.Testing;
using Shouldly;

namespace Runwind.Recorder.Tests;

// The WoW folder is found from the running game, with no folder chosen by hand: the main seam over the scripted game process watcher.
public class GameFolderDetectionTests
{
    private const string Lutris = "/mnt/shared/games/wow/_retail_";
    private const string LutrisLogs = "/mnt/shared/games/wow/_retail_/Logs";

    [Fact]
    public async Task With_no_folder_known_the_running_game_gives_it_and_it_is_remembered_and_saved()
    {
        await using var harness = await RecorderHarness.StartedAsync(new RecorderSettings(AutoRecord: true));
        harness.WowLogs.LogsFolders[Lutris] = LutrisLogs;

        await harness.Watcher.AppearAsync(gameFolder: Lutris);

        harness.Settings.WowLogsFolder.ShouldBe(LutrisLogs);
        await RecorderHarness.UntilAsync(() => harness.SettingsStore.Saved.WowLogsFolder == LutrisLogs, "the folder to be saved");
    }

    [Fact]
    public async Task Once_the_folder_is_found_the_log_is_followed_and_capture_starts_for_the_game_that_is_already_running()
    {
        await using var harness = await RecorderHarness.StartedAsync(new RecorderSettings(AutoRecord: true));
        harness.Tools.Found[Tool.GpuScreenRecorder] = "/usr/bin/gpu-screen-recorder";
        harness.WowLogs.LogsFolders[Lutris] = LutrisLogs;

        await harness.Watcher.AppearAsync(gameFolder: Lutris);

        await RecorderHarness.UntilAsync(() => harness.Recorder.Current is Runwind.Core.Recording.RecorderStatus.Following, "following the log");
        await RecorderHarness.UntilAsync(() => harness.Capture.IsRunning, "capture to run");
    }

    [Fact]
    public async Task A_game_that_later_runs_from_another_folder_is_switched_to_silently()
    {
        await using var harness = await RecorderHarness.StartedAsync();
        harness.Tools.Found[Tool.GpuScreenRecorder] = "/usr/bin/gpu-screen-recorder";
        harness.WowLogs.LogsFolders[Lutris] = LutrisLogs;
        await RecorderHarness.UntilAsync(() => harness.Tail.Followed.Contains(RecorderHarness.LogsFolder), "following the first folder");

        await harness.Watcher.AppearAsync(gameFolder: Lutris);

        harness.Settings.WowLogsFolder.ShouldBe(LutrisLogs);
        await RecorderHarness.UntilAsync(() => harness.Tail.Followed.Contains(LutrisLogs), "following the new folder");
        await RecorderHarness.UntilAsync(() => harness.Capture.IsRunning, "capture to run in the new following");
        harness.Settings.WowLogsFolder.ShouldNotBe(RecorderHarness.LogsFolder);
        harness.Capture.Started.Count.ShouldBe(1, "the old following did not start capture only to have it undone");
    }

    [Fact]
    public async Task A_folder_that_is_not_a_retail_folder_is_not_remembered()
    {
        await using var harness = await RecorderHarness.StartedAsync(new RecorderSettings(AutoRecord: true));

        await harness.Watcher.AppearAsync(gameFolder: "/mnt/shared/games/wow/_unknown_");

        harness.Settings.WowLogsFolder.ShouldBeNull();
    }

    [Fact]
    public async Task A_game_whose_folder_could_not_be_read_changes_nothing()
    {
        await using var harness = await RecorderHarness.StartedAsync();

        await harness.Watcher.AppearAsync(gameFolder: null);

        harness.Settings.WowLogsFolder.ShouldBe(RecorderHarness.LogsFolder);
    }
}
