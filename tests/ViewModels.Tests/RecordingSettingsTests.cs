using Microsoft.Extensions.Logging.Abstractions;
using Runwind.Core.Locations;
using Runwind.Core.Settings;
using Runwind.Core.WarcraftLogs;
using Runwind.Testing;
using Runwind.ViewModels.Recording;
using Runwind.ViewModels.Status;
using Shouldly;

namespace Runwind.ViewModels.Tests;

// The Auto-record switch and Settings → Recording, over the real Core with an in-memory settings store and recordings folder.
public class RecordingSettingsTests
{
    private readonly Harness _harness;
    private readonly ShellViewModel _shell;

    public RecordingSettingsTests()
    {
        var session = new WarcraftLogsSession(new InMemoryWarcraftLogsAuthSource(TimeProvider.System), new InMemoryCredentialsStore(), TimeProvider.System, NullLogger<WarcraftLogsSession>.Instance);
        _harness = new Harness(session);
        var statusBar = new StatusBarViewModel(session, _harness.Budget, _harness.Time, new AppInfo("0.1.0"), _harness.GameDataView, _harness.ToolsView, _harness.RecorderView);
        _shell = new ShellViewModel(session, _harness.Library, _harness.NewSettings(session), statusBar, _harness.Replays, _harness.ViewSettings, _harness.GameData, _harness.RunLibrary, _harness.ToolSession, _harness.Footage);
    }

    private RecordingSettingsViewModel Recording => _shell.Settings.Recording;

    private string DefaultFolder => _harness.Locations.DefaultRecordingsDir;

    private async Task ToggleAsync()
    {
        _shell.Library.Recording.ToggleAutoRecordCommand.Execute(null);
        await _shell.Library.Recording.SaveTask;
    }

    [Fact]
    public void Auto_record_is_off_at_first_and_nothing_else_of_the_recorder_shows()
    {
        Recording.AutoRecord.ShouldBeFalse();
        Recording.AutoRecordTooltip.ShouldBe("Auto-record off");
        Recording.ShowsDetails.ShouldBeFalse();
        Recording.ShowsFolderError.ShouldBeFalse();
    }

    [Fact]
    public async Task The_switch_on_the_Library_bar_and_the_Settings_line_are_the_same_setting()
    {
        ReferenceEquals(_shell.Library.Recording, _shell.Settings.Recording).ShouldBeTrue();

        await ToggleAsync();

        Recording.AutoRecord.ShouldBeTrue();
        Recording.AutoRecordTooltip.ShouldBe("Auto-record on");
        Recording.ShowsDetails.ShouldBeTrue();

        Recording.AutoRecord = false;
        await Recording.SaveTask;

        _shell.Library.Recording.AutoRecord.ShouldBeFalse();
        _shell.Library.Recording.AutoRecordTooltip.ShouldBe("Auto-record off");
    }

    [Fact]
    public async Task Changing_the_switch_tells_the_views_it_changed()
    {
        var changed = new List<string?>();
        Recording.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        await ToggleAsync();

        changed.ShouldContain(nameof(RecordingSettingsViewModel.AutoRecord));
        changed.ShouldContain(nameof(RecordingSettingsViewModel.AutoRecordTooltip));
        changed.ShouldContain(nameof(RecordingSettingsViewModel.ShowsDetails));
    }

    [Fact]
    public async Task Turning_it_on_makes_the_recordings_folder_and_saves_the_setting()
    {
        await ToggleAsync();

        _harness.RecordingsFolder.Made.ShouldBe([DefaultFolder]);
        _harness.RecorderSettingsStore.Saved.AutoRecord.ShouldBe(true);
        Recording.FolderShown.ShouldBe($"~{Path.DirectorySeparatorChar}Videos{Path.DirectorySeparatorChar}Runwind");
        Recording.ShowsFolderError.ShouldBeFalse();
    }

    [Fact]
    public async Task Turning_it_off_makes_no_folder()
    {
        await ToggleAsync();
        _harness.RecordingsFolder.Checked.Clear();

        await ToggleAsync();

        _harness.RecordingsFolder.Checked.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_folder_that_cannot_be_written_says_so_and_the_switch_stays_on()
    {
        _harness.RecordingsFolder.Unwritable.Add(DefaultFolder);

        await ToggleAsync();

        Recording.AutoRecord.ShouldBeTrue();
        Recording.FolderError.ShouldBe($"Can't write to ~{Path.DirectorySeparatorChar}Videos{Path.DirectorySeparatorChar}Runwind");
        Recording.ShowsFolderError.ShouldBeTrue();
        _harness.RecordingsFolder.Made.ShouldBeEmpty();
    }

    [Fact]
    public async Task With_Auto_record_off_a_folder_problem_shows_nowhere()
    {
        _harness.RecordingsFolder.Unwritable.Add(DefaultFolder);
        await ToggleAsync();

        await ToggleAsync();

        Recording.ShowsFolderError.ShouldBeFalse();
        Recording.ShowsDetails.ShouldBeFalse();
    }

    [Fact]
    public async Task Change_chooses_another_folder_checks_it_and_clears_the_problem()
    {
        _harness.RecordingsFolder.Unwritable.Add(DefaultFolder);
        await ToggleAsync();
        _harness.FolderPicker.Next = new FolderPick.Chosen("/mnt/video/Runwind");

        await Recording.ChangeFolderCommand.ExecuteAsync(null);

        Recording.FolderPath.ShouldBe("/mnt/video/Runwind");
        Recording.ShowsFolderError.ShouldBeFalse();
        _harness.RecordingsFolder.Made.ShouldBe(["/mnt/video/Runwind"]);
        _harness.RecorderSettingsStore.Saved.RecordingsFolder.ShouldBe("/mnt/video/Runwind");
        _harness.FolderPicker.Asked.ShouldBe([DefaultFolder]);
    }

    [Fact]
    public async Task Change_to_a_folder_that_cannot_be_written_names_that_folder()
    {
        await ToggleAsync();
        _harness.RecordingsFolder.Unwritable.Add("/mnt/ro");
        _harness.FolderPicker.Next = new FolderPick.Chosen("/mnt/ro");

        await Recording.ChangeFolderCommand.ExecuteAsync(null);

        Recording.FolderError.ShouldBe("Can't write to /mnt/ro");
    }

    [Fact]
    public async Task A_cancelled_folder_dialog_changes_nothing()
    {
        await ToggleAsync();

        await Recording.ChangeFolderCommand.ExecuteAsync(null);

        Recording.FolderPath.ShouldBe(DefaultFolder);
        Recording.ShowsFolderError.ShouldBeFalse();
    }

    [Fact]
    public async Task A_folder_dialog_that_cannot_be_shown_says_why()
    {
        await ToggleAsync();
        _harness.FolderPicker.Next = new FolderPick.Unavailable("Couldn't open a folder dialog.");

        await Recording.ChangeFolderCommand.ExecuteAsync(null);

        Recording.FolderError.ShouldBe("Couldn't open a folder dialog.");
    }

    [Fact]
    public async Task Open_folder_opens_the_recordings_folder()
    {
        await ToggleAsync();

        await Recording.OpenFolderCommand.ExecuteAsync(null);

        _harness.Folders.Opened.ShouldBe([DefaultFolder]);
        Recording.ShowsFolderError.ShouldBeFalse();
    }

    [Fact]
    public async Task A_folder_that_cannot_be_opened_says_so()
    {
        await ToggleAsync();
        _harness.Folders.Fails = true;

        await Recording.OpenFolderCommand.ExecuteAsync(null);

        Recording.FolderError.ShouldBe("Couldn't open this folder.");
    }

    [Fact]
    public async Task The_start_stop_times_start_at_the_rules_defaults_and_are_saved_when_changed()
    {
        Recording.TailSeconds.ShouldBe(5);
        Recording.GraceMinutes.ShouldBe(2);
        Recording.SilenceMinutes.ShouldBe(10);

        Recording.TailSeconds = 8;
        await Recording.SaveTask;
        Recording.SilenceMinutes = 20;
        await Recording.SaveTask;
        Recording.GraceMinutes = 3;
        await Recording.SaveTask;

        Recording.TimesError.ShouldBeNull();
        _harness.RecorderSettingsStore.Saved.ShouldBe(new RecorderSettings(TailSeconds: 8, GraceMinutes: 3, SilenceMinutes: 20));
    }

    [Fact]
    public async Task A_time_the_rules_cannot_work_with_is_refused_with_the_reason()
    {
        Recording.GraceMinutes = 12;
        await Recording.SaveTask;

        Recording.TimesError.ShouldBe("Grace after leaving must be shorter than Stop after silence.");
        Recording.ShowsTimesError.ShouldBeTrue();
        _harness.RecorderSettings.Rules.Grace.ShouldBe(TimeSpan.FromMinutes(2));
        _harness.RecorderSettingsStore.Writes.ShouldBeEmpty();

        Recording.GraceMinutes = 4;
        await Recording.SaveTask;

        Recording.ShowsTimesError.ShouldBeFalse();
    }

    [Fact]
    public async Task A_setting_that_cannot_be_saved_says_so_and_still_applies()
    {
        _harness.RecorderSettingsStore.SaveFailure = new IOException("read-only");

        await ToggleAsync();

        Recording.AutoRecord.ShouldBeTrue();
        Recording.SaveError.ShouldBe(SettingsViewModel.CouldNotSave);
    }

    [Fact]
    public async Task The_settings_persist_across_a_restart_and_the_folder_is_checked_again_at_start()
    {
        await ToggleAsync();
        _harness.FolderPicker.Next = new FolderPick.Chosen("/mnt/video/Runwind");
        await Recording.ChangeFolderCommand.ExecuteAsync(null);
        Recording.TailSeconds = 9;
        await Recording.SaveTask;
        _harness.RecordingsFolder.Unwritable.Add("/mnt/video/Runwind");

        _harness.Restart();
        var restarted = _harness.Recording;
        await restarted.LoadAsync(TestContext.Current.CancellationToken);

        restarted.ShouldNotBeSameAs(Recording);
        restarted.AutoRecord.ShouldBeTrue();
        restarted.FolderPath.ShouldBe("/mnt/video/Runwind");
        restarted.TailSeconds.ShouldBe(9);
        restarted.FolderError.ShouldBe("Can't write to /mnt/video/Runwind");
    }

    [Fact]
    public async Task Starting_the_app_reads_the_recorder_settings()
    {
        _harness.RecorderSettingsStore.Saved = new RecorderSettings(AutoRecord: true);

        await _shell.StartAsync(TestContext.Current.CancellationToken);

        Recording.AutoRecord.ShouldBeTrue();
        _harness.RecordingsFolder.Made.ShouldBe([DefaultFolder]);
    }

    [Fact]
    public async Task Reset_view_settings_leaves_the_recorder_settings_alone()
    {
        await ToggleAsync();
        Recording.TailSeconds = 9;
        await Recording.SaveTask;

        _shell.Settings.ResetViewSettingsCommand.Execute(null);
        await _shell.Settings.SaveTask;

        Recording.AutoRecord.ShouldBeTrue();
        Recording.TailSeconds.ShouldBe(9);
        _harness.RecorderSettingsStore.Saved.ShouldBe(new RecorderSettings(AutoRecord: true, TailSeconds: 9));
    }

    [Fact]
    public async Task Opening_Settings_checks_the_folder_again_and_forgets_old_complaints()
    {
        _harness.RecordingsFolder.Unwritable.Add(DefaultFolder);
        await ToggleAsync();
        Recording.GraceMinutes = 12;
        await Recording.SaveTask;
        _harness.RecordingsFolder.Unwritable.Clear();

        _shell.Settings.Opened();
        await Recording.CheckTask;

        Recording.ShowsFolderError.ShouldBeFalse();
        Recording.ShowsTimesError.ShouldBeFalse();
        Recording.GraceMinutes.ShouldBe(2);
    }
}
