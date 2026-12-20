using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging.Testing;
using Runwind.Core.Recording;
using Runwind.Core.Settings;
using Runwind.Core.WarcraftLogs;
using Runwind.Testing;
using Runwind.ViewModels.Status;
using Shouldly;

namespace Runwind.ViewModels.Tests;

// The Combat logging row of the Recorder group, over the real addon session and settings and an in-memory addon folder, game and Recorder.
public class CombatLoggingTests
{
    private const string Logs = "/mnt/games/World of Warcraft/_retail_/Logs";

    private readonly Harness _harness;
    private readonly StatusBarViewModel _statusBar;

    public CombatLoggingTests()
    {
        // Warcraft Logs connected, so that the status icon is calm unless the Recorder says otherwise.
        var auth = new InMemoryWarcraftLogsAuthSource(TimeProvider.System);
        auth.AddClient("id", "secret");
        var session = new WarcraftLogsSession(auth, new InMemoryCredentialsStore { Saved = new("id", "secret") }, TimeProvider.System, NullLogger<WarcraftLogsSession>.Instance);
        session.LoadSavedAsync(CancellationToken.None).GetAwaiter().GetResult();
        _harness = new Harness(session);
        _statusBar = new StatusBarViewModel(session, _harness.Budget, _harness.Time, new AppInfo("0.1.0"), _harness.GameDataView, _harness.ToolsView, _harness.RecorderView);
    }

    private CombatLoggingViewModel Row => _statusBar.Recorder.CombatLogging;

    private async Task ReadyAsync(AddonState addon, CombatLogFacts? log = null, bool autoRecord = true)
    {
        _harness.Addon.State = addon;
        _harness.RecorderSource.Log = log;
        await _harness.RecorderSettings.SetAutoRecordAsync(autoRecord, TestContext.Current.CancellationToken);
        await _harness.RecorderSettings.SetWowLogsFolderAsync(Logs, TestContext.Current.CancellationToken);
        await _harness.AddonSession.RefreshAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public void Until_the_WoW_folder_is_known_the_row_is_not_listed()
    {
        Row.IsVisible.ShouldBeFalse();
        Row.CanInstall.ShouldBeFalse();
    }

    [Fact]
    public async Task An_installed_addon_with_a_good_log_is_a_calm_row_with_the_addons_version()
    {
        await ReadyAsync(new AddonState(AddonInstall.Current, []), new CombatLogFacts("12.1.7", true));

        Row.IsVisible.ShouldBeTrue();
        Row.State.ShouldBe(StatusState.Ok);
        Row.Summary.ShouldBe("Runwind addon 1.0.0");
        Row.Detail.ShouldBeNull();
        Row.CanInstall.ShouldBeFalse();
        _statusBar.Overall.ShouldBe(StatusState.Ok);
    }

    [Fact]
    public async Task An_addon_that_is_not_installed_is_amber_and_Install_addon_installs_it()
    {
        await ReadyAsync(new AddonState(AddonInstall.NotInstalled, []));

        Row.State.ShouldBe(StatusState.Warning);
        Row.Summary.ShouldBe("Runwind's addon isn't installed");
        Row.CanInstall.ShouldBeTrue();
        _statusBar.Overall.ShouldBe(StatusState.Warning);

        await Row.InstallCommand.ExecuteAsync(null);

        _harness.Addon.Copies.ShouldBe(1);
        Row.State.ShouldBe(StatusState.Ok);
        Row.CanInstall.ShouldBeFalse();
        _statusBar.Overall.ShouldBe(StatusState.Ok);
    }

    [Fact]
    public async Task Installing_while_the_game_runs_says_to_restart_it_and_closing_the_game_clears_that()
    {
        _harness.Game.Running = true;
        await ReadyAsync(new AddonState(AddonInstall.NotInstalled, []));

        await Row.InstallCommand.ExecuteAsync(null);

        Row.State.ShouldBe(StatusState.Ok);
        Row.Detail.ShouldBe("Restart WoW to load the addon.");

        _harness.Game.Running = false;
        await _harness.AddonSession.RefreshAsync(TestContext.Current.CancellationToken);

        Row.Detail.ShouldBeNull();
    }

    [Fact]
    public async Task An_older_installed_copy_is_updated_without_a_question_and_a_running_game_is_told_to_restart()
    {
        _harness.Game.Running = true;

        await ReadyAsync(new AddonState(AddonInstall.Older, []));

        _harness.Addon.Copies.ShouldBe(1);
        _harness.Addon.State.Install.ShouldBe(AddonInstall.Current);
        Row.State.ShouldBe(StatusState.Ok);
        Row.Detail.ShouldBe("Restart WoW to load the addon.");
    }

    [Fact]
    public async Task An_older_installed_copy_with_the_game_closed_is_updated_with_nothing_to_say()
    {
        await ReadyAsync(new AddonState(AddonInstall.Older, []));

        _harness.Addon.Copies.ShouldBe(1);
        Row.Detail.ShouldBeNull();
    }

    [Fact]
    public async Task A_conflicting_addon_stops_the_install_hides_Install_addon_and_names_what_to_remove()
    {
        await ReadyAsync(new AddonState(AddonInstall.NotInstalled, ["SimpleCombatLogger"]));

        Row.State.ShouldBe(StatusState.Warning);
        Row.Summary.ShouldBe("SimpleCombatLogger is installed");
        Row.CanInstall.ShouldBeFalse();
        Row.Detail.ShouldNotBeNull().ShouldContain("Remove SimpleCombatLogger");

        await Row.InstallCommand.ExecuteAsync(null);

        _harness.Addon.Copies.ShouldBe(0);
        _statusBar.Overall.ShouldBe(StatusState.Warning);
    }

    [Fact]
    public async Task Removing_the_other_addon_brings_Install_addon_back_the_next_time_it_looks()
    {
        await ReadyAsync(new AddonState(AddonInstall.NotInstalled, ["AutoInstanceLog"]));
        Row.CanInstall.ShouldBeFalse();

        _harness.Addon.State = new AddonState(AddonInstall.NotInstalled, []);
        _harness.RecorderSource.Current = new RecorderStatus.Following();
        await _harness.AddonSession.RefreshAsync(TestContext.Current.CancellationToken);

        Row.CanInstall.ShouldBeTrue();
    }

    [Fact]
    public async Task A_conflict_that_turns_up_after_ours_is_installed_warns_and_leaves_ours_in_place()
    {
        await ReadyAsync(new AddonState(AddonInstall.Current, []), new CombatLogFacts("12.1.7", true));
        Row.State.ShouldBe(StatusState.Ok);

        _harness.Addon.State = new AddonState(AddonInstall.Current, ["AutoCombatLogger"]);
        _harness.RecorderSource.Current = new RecorderStatus.Following(); // a key starts or ends: the row looks again

        Row.State.ShouldBe(StatusState.Warning);
        Row.Summary.ShouldBe("AutoCombatLogger is installed too");
        Row.CanInstall.ShouldBeFalse();
        _harness.Addon.Copies.ShouldBe(0);
    }

    [Fact]
    public async Task A_log_from_a_newer_game_build_than_the_addon_says_to_update_Runwind_and_drives_the_icon()
    {
        await ReadyAsync(new AddonState(AddonInstall.Current, []), new CombatLogFacts("12.2.0", true));

        Row.State.ShouldBe(StatusState.Warning);
        Row.Summary.ShouldBe("Runwind's addon is out of date for 12.2.0, update Runwind");
        Row.CanInstall.ShouldBeFalse();
        _statusBar.Overall.ShouldBe(StatusState.Warning);
    }

    [Fact]
    public async Task A_log_without_advanced_lines_warns_naming_the_game_option_and_clears_when_advanced_lines_come()
    {
        await ReadyAsync(new AddonState(AddonInstall.Current, []), new CombatLogFacts("12.1.7", false));

        Row.State.ShouldBe(StatusState.Warning);
        Row.Summary.ShouldBe("The combat log has no advanced lines");
        Row.Detail.ShouldNotBeNull().ShouldContain("System → Network → Advanced Combat Logging");

        _harness.RecorderSource.Log = new CombatLogFacts("12.1.7", true);

        Row.State.ShouldBe(StatusState.Ok);
    }

    [Fact]
    public async Task A_failed_install_shows_why_and_the_row_stays_amber_with_Install_addon_to_try_again()
    {
        _harness.Addon.FailWith = "The folder is read-only.";
        await ReadyAsync(new AddonState(AddonInstall.NotInstalled, []));

        await Row.InstallCommand.ExecuteAsync(null);

        Row.State.ShouldBe(StatusState.Warning);
        Row.Summary.ShouldBe("The addon couldn't be installed");
        Row.Detail.ShouldNotBeNull().ShouldContain("The folder is read-only.");
        Row.CanInstall.ShouldBeTrue();

        _harness.Addon.FailWith = null;
        await Row.InstallCommand.ExecuteAsync(null);

        Row.State.ShouldBe(StatusState.Ok);
    }

    [Fact]
    public async Task A_failed_install_is_forgotten_when_another_WoW_folder_is_chosen()
    {
        _harness.Addon.FailWith = "The folder is read-only.";
        await ReadyAsync(new AddonState(AddonInstall.NotInstalled, []));
        await Row.InstallCommand.ExecuteAsync(null);
        Row.Summary.ShouldBe("The addon couldn't be installed");

        await _harness.RecorderSettings.SetWowLogsFolderAsync("/mnt/other/World of Warcraft/_retail_/Logs", TestContext.Current.CancellationToken);

        Row.Summary.ShouldBe("Runwind's addon isn't installed");
    }

    [Fact]
    public async Task A_failed_install_is_forgotten_when_a_look_finds_the_addon_installed_after_all()
    {
        _harness.Addon.FailWith = "The folder is read-only.";
        await ReadyAsync(new AddonState(AddonInstall.NotInstalled, []));
        await Row.InstallCommand.ExecuteAsync(null);

        _harness.Addon.State = new AddonState(AddonInstall.Current, []);
        await _harness.AddonSession.RefreshAsync(TestContext.Current.CancellationToken);

        Row.State.ShouldBe(StatusState.Ok);
    }

    [Fact]
    public async Task Loading_the_saved_settings_looks_at_the_addon_folder_with_no_other_prompt()
    {
        _harness.Addon.State = new AddonState(AddonInstall.Older, []);
        _harness.RecorderSettingsStore.Saved = new RecorderSettings(AutoRecord: true, WowLogsFolder: Logs);

        await _harness.RecorderSettings.LoadAsync(TestContext.Current.CancellationToken);

        _harness.Addon.Copies.ShouldBe(1);
        _harness.AddonSession.State.ShouldNotBeNull().Install.ShouldBe(AddonInstall.Current);
    }

    [Fact]
    public async Task A_failed_install_the_user_asked_for_is_an_error_and_a_failed_automatic_update_a_warning()
    {
        var logger = new FakeLogger<RunwindAddonSession>();
        var addon = new InMemoryRunwindAddon { FailWith = "The folder is read-only.", State = new AddonState(AddonInstall.Older, []) };
        var session = new RunwindAddonSession(_harness.RecorderSettings, addon, _harness.Game, _harness.RecorderSource, logger);
        await _harness.RecorderSettings.SetWowLogsFolderAsync(Logs, TestContext.Current.CancellationToken);

        await session.RefreshAsync(TestContext.Current.CancellationToken);
        logger.Collector.GetSnapshot().ShouldContain(record => record.Level == LogLevel.Warning && record.Message.Contains("read-only"));
        logger.Collector.GetSnapshot().ShouldNotContain(record => record.Level == LogLevel.Error);

        addon.State = new AddonState(AddonInstall.NotInstalled, []);
        await session.InstallAsync(TestContext.Current.CancellationToken);
        logger.Collector.GetSnapshot().ShouldContain(record => record.Level == LogLevel.Error && record.Message.Contains("read-only"));
    }

    [Fact]
    public async Task With_Auto_record_off_the_group_and_its_warnings_do_not_touch_the_icon()
    {
        await ReadyAsync(new AddonState(AddonInstall.NotInstalled, []), autoRecord: false);

        _statusBar.Recorder.IsVisible.ShouldBeFalse();
        _statusBar.Overall.ShouldBe(StatusState.Ok);
    }
}
