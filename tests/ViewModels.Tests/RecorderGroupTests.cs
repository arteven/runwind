using Microsoft.Extensions.Logging.Abstractions;
using Runwind.Core.Locations;
using Runwind.Core.Recording;
using Runwind.Core.Settings;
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

    private Task AutoRecordAsync(bool on) => _harness.RecorderSettings.SetAutoRecordAsync(on, TestContext.Current.CancellationToken);

    [Fact]
    public void With_Auto_record_off_the_group_is_not_listed_and_does_not_touch_the_icon()
    {
        Group.IsVisible.ShouldBeFalse();
        Group.CanChooseFolder.ShouldBeFalse();
        _statusBar.Overall.ShouldBe(StatusState.Ok);
    }

    [Fact]
    public async Task With_Auto_record_on_and_no_WoW_folder_it_asks_for_one_in_amber()
    {
        await AutoRecordAsync(true);

        Group.IsVisible.ShouldBeTrue();
        Group.State.ShouldBe(StatusState.Warning);
        Group.Summary.ShouldBe("Not found · start WoW, or choose it");
        Group.CanChooseFolder.ShouldBeTrue();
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
        Group.CanChooseFolder.ShouldBeFalse();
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
        Group.Detail.ShouldBe(Group.FolderError);
        Group.CanChooseFolder.ShouldBeTrue();
    }

    [Fact]
    public async Task The_space_line_says_what_the_Temporary_recordings_take_and_the_room_left()
    {
        await AutoRecordAsync(true);
        Group.SpaceLine.ShouldBeNull("the pruner has not looked yet");

        _harness.RecorderSource.Storage = new RecorderStorage(63_400_000_000, StorageLimits.Default, 412_300_000_000, FloorUnmet: false);

        Group.SpaceLine.ShouldBe("Temporary recordings 63 of 100 GB · 412 GB free");
        Group.SpaceWarning.ShouldBeNull();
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

        Group.SpaceLine.ShouldBe("Temporary recordings 0.0 of 100 GB · 7.4 GB free");
        Group.SpaceWarning.ShouldBe("Under 10 GB free, no temporary recordings left to delete");
        _statusBar.Overall.ShouldBe(StatusState.Warning);
        Group.State.ShouldBe(StatusState.Ok, "the key still records");
        Group.Overall.ShouldBe(StatusState.Warning);
    }

    [Fact]
    public void With_Auto_record_off_there_is_no_space_line()
    {
        _harness.RecorderSource.Storage = new RecorderStorage(1, StorageLimits.Default, 1, FloorUnmet: true);

        Group.SpaceLine.ShouldBeNull();
        Group.SpaceWarning.ShouldBeNull();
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
}
