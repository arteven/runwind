using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Runwind.Core.GameData;
using Runwind.Core.WarcraftLogs;
using Runwind.Testing;
using Runwind.ViewModels.Status;
using Shouldly;

namespace Runwind.ViewModels.Tests;

/// <summary>Game data as the status list and Settings show it: when it downloads, and what a failure looks like.</summary>
public sealed class GameDataStatusTests
{
    private const string Newer = "12.1.7.71500";

    private readonly Harness _harness;
    private readonly StatusBarViewModel _statusBar;

    public GameDataStatusTests()
    {
        var auth = new InMemoryWarcraftLogsAuthSource(TimeProvider.System);
        auth.AddClient("id", "secret");
        var session = new WarcraftLogsSession(auth, new InMemoryCredentialsStore { Saved = new("id", "secret") }, TimeProvider.System, NullLogger<WarcraftLogsSession>.Instance);
        session.LoadSavedAsync(CancellationToken.None).GetAwaiter().GetResult();
        _harness = new Harness(session, gameData: true);
        _harness.GameDataSource.Files = SampleGameData.Db2();
        _statusBar = new StatusBarViewModel(session, _harness.Budget, _harness.Time, new AppInfo("0.1.0"), _harness.GameDataView, _harness.ToolsView, _harness.RecorderView);
    }

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private GameDataSourceViewModel Db2 => _statusBar.GameData.Sources[0];

    private InMemoryGameDataSource Source => _harness.GameDataSource;

    private InMemoryGameDataStore Store => _harness.GameDataStore;

    [Fact]
    public async Task A_first_run_downloads_in_the_background_with_a_ring_on_the_status_icon()
    {
        Source.Gate = new TaskCompletionSource();
        Source.ProgressAtGate = 0.62;
        await _harness.GameData.LoadAsync(Cancellation);

        var update = _harness.GameData.UpdateIfDueAsync(Cancellation);
        await Until(() => Db2.Line == "Downloading 62%");

        Db2.Name.ShouldBe("DB2 (wago.tools)");
        Db2.State.ShouldBe(StatusState.Busy);
        _statusBar.Overall.ShouldBe(StatusState.Busy);
        _statusBar.GameData.UpdateCommand.CanExecute(null).ShouldBeFalse();

        Source.Gate.SetResult();
        await update;

        Db2.State.ShouldBe(StatusState.Ok);
        Db2.Line.ShouldBeNull();
        Db2.Copy.ShouldBe("12.1.7.71423 · checked today");
        Db2.SettingsVersion.ShouldBe("build 12.1.7.71423");
        _statusBar.Overall.ShouldBe(StatusState.Ok);
        _statusBar.GameData.UpdateCommand.CanExecute(null).ShouldBeTrue();
        _harness.GameData.Catalog.ShouldNotBeNull();
        Store.Copies[GameDataSourceId.Db2].Info.Version.ShouldBe("12.1.7.71423");
    }

    [Fact]
    public async Task A_copy_checked_within_seven_days_is_left_alone()
    {
        Have(age: TimeSpan.FromDays(6));

        await StartAsync();

        Source.ReleaseRequests.ShouldBe(0);
        Db2.State.ShouldBe(StatusState.Ok);
        Db2.Copy.ShouldBe("12.1.7.71423 · checked 6 days ago");
    }

    [Fact]
    public async Task A_copy_older_than_seven_days_is_replaced_at_start()
    {
        Have(age: TimeSpan.FromDays(7) + TimeSpan.FromMinutes(1));
        Source.Version = Newer;

        await StartAsync();

        Source.Downloads.ShouldBe([Newer]);
        Db2.Copy.ShouldBe($"{Newer} · checked today");
    }

    [Fact]
    public async Task An_old_copy_of_the_version_still_out_is_only_noted_as_checked()
    {
        Have(age: TimeSpan.FromDays(30));

        await StartAsync();

        Source.ReleaseRequests.ShouldBe(1);
        Source.Downloads.ShouldBeEmpty();
        Store.Copies[GameDataSourceId.Db2].Info.CheckedAt.ShouldBe(_harness.Time.GetUtcNow());
        Db2.Copy.ShouldBe("12.1.7.71423 · checked today");
    }

    [Fact]
    public async Task Update_game_data_downloads_a_newer_version_of_a_fresh_copy()
    {
        Have(age: TimeSpan.FromDays(1));
        await StartAsync();
        Source.Version = Newer;

        await _statusBar.GameData.UpdateCommand.ExecuteAsync(null);

        Source.Downloads.ShouldBe([Newer]);
        Store.Copies[GameDataSourceId.Db2].Info.Version.ShouldBe(Newer);
    }

    [Fact]
    public async Task Offline_keeps_the_copy_and_says_it_is_outdated()
    {
        Have(age: TimeSpan.FromDays(8));
        Source.Offline = "offline";

        await StartAsync();

        Db2.State.ShouldBe(StatusState.Warning);
        Db2.Line.ShouldBe("Outdated: offline");
        Db2.TooltipTitle.ShouldBe("Outdated");
        Db2.TooltipDetail.ShouldBe("wago.tools couldn't be reached: offline. Using the Nov 28 copy.");
        _statusBar.Overall.ShouldBe(StatusState.Warning);
        _harness.GameData.Catalog.ShouldNotBeNull();
    }

    [Fact]
    public async Task A_download_that_fails_its_check_is_not_used_and_the_old_copy_stays()
    {
        Have(age: TimeSpan.FromDays(1));
        await StartAsync();
        var catalog = _harness.GameData.Catalog;
        Source.Version = Newer;
        Source.Files = new Dictionary<string, string>(SampleGameData.Db2()) { ["SpellCooldowns"] = "SpellID,DifficultyID,CategoryRecoveryTime\n" };

        await _statusBar.GameData.UpdateCommand.ExecuteAsync(null);

        Store.Copies[GameDataSourceId.Db2].Info.Version.ShouldBe("12.1.7.71423");
        _harness.GameData.Catalog.ShouldBeSameAs(catalog);
        Db2.Name.ShouldBe("DB2 (wago.tools)");
        Db2.State.ShouldBe(StatusState.Error);
        Db2.Line.ShouldBe("Update failed: using the Dec 5 copy");
        Db2.TooltipTitle.ShouldBe("Update failed");
        Db2.TooltipDetail.ShouldBe("The new copy failed its check: SpellCooldowns has no RecoveryTime column. Using the Dec 5 copy.");
        Db2.Copy.ShouldBe("12.1.7.71423");

        // It still works on the old copy: something to see to, not an error.
        _statusBar.Overall.ShouldBe(StatusState.Warning);
        _harness.GameDataLogger.Collector.GetSnapshot().ShouldContain(
            record => record.Level == LogLevel.Warning && record.Message.Contains("SpellCooldowns has no RecoveryTime column", StringComparison.Ordinal));
    }

    [Fact]
    public async Task With_no_copy_at_all_a_failure_says_the_data_is_missing()
    {
        Source.Offline = "offline";
        _harness.OmniCdSource.Offline = "offline";
        _harness.BossModsSource.Offline = "offline";
        _harness.MdtSource.Offline = "offline";

        await StartAsync();

        Db2.State.ShouldBe(StatusState.Missing);
        Db2.Line.ShouldBe("Not downloaded: offline");
        Db2.TooltipTitle.ShouldBe("Missing");
        Db2.TooltipDetail.ShouldBe("wago.tools couldn't be reached: offline.");
        Db2.SettingsVersion.ShouldBe("not downloaded");
        _statusBar.Overall.ShouldBe(StatusState.Error);
        _harness.GameData.Catalog.ShouldBeNull();
    }

    [Fact]
    public async Task The_next_good_download_clears_the_failure()
    {
        Source.Offline = "offline";
        await StartAsync();
        Source.Offline = null;

        await _statusBar.GameData.UpdateCommand.ExecuteAsync(null);

        Db2.State.ShouldBe(StatusState.Ok);
        Db2.Line.ShouldBeNull();
        _statusBar.Overall.ShouldBe(StatusState.Ok);
    }

    [Fact]
    public async Task A_source_that_throws_ends_as_a_failure_not_a_crash()
    {
        Source.Failure = new InvalidOperationException("boom");

        await StartAsync();

        Db2.State.ShouldBe(StatusState.Missing);
        Db2.TooltipDetail.ShouldBe("Something went wrong. Details are in the log.");
        _harness.GameDataLogger.Collector.GetSnapshot().ShouldContain(record => record.Level == LogLevel.Error && record.Exception != null);
    }

    [Fact]
    public async Task A_download_that_cannot_be_saved_leaves_the_old_copy()
    {
        Have(age: TimeSpan.FromDays(8));
        Source.Version = Newer;
        Store.SaveFailure = new IOException("disk full");

        await StartAsync();

        Db2.State.ShouldBe(StatusState.Error);
        Db2.TooltipDetail.ShouldBe("The new copy couldn't be saved. Using the Nov 28 copy.");
        Db2.Copy.ShouldBe("12.1.7.71423");
    }

    [Fact]
    public async Task A_copy_that_cannot_be_read_is_downloaded_again()
    {
        Store.Copies[GameDataSourceId.Db2] = new GameDataCopy(
            new GameDataCopyInfo("12.1.7.71423", 1, _harness.Time.GetUtcNow(), _harness.Time.GetUtcNow()), [1, 2, 3]);

        await StartAsync();

        Source.Downloads.ShouldBe(["12.1.7.71423"]);
        Db2.State.ShouldBe(StatusState.Ok);
    }

    [Fact]
    public async Task Settings_lists_the_same_sources_brought_up_to_date_as_it_opens()
    {
        await StartAsync();
        var session = new WarcraftLogsSession(new InMemoryWarcraftLogsAuthSource(TimeProvider.System), new InMemoryCredentialsStore(), TimeProvider.System, NullLogger<WarcraftLogsSession>.Instance);
        var settings = _harness.NewSettings(session);
        _harness.Time.Advance(TimeSpan.FromDays(2));

        settings.Opened();

        var line = settings.GameData.Sources[0];
        line.SettingsName.ShouldBe("Game data");
        line.SettingsVersion.ShouldBe("build 12.1.7.71423");
        line.TooltipDetail.ShouldBe("Checked 2 days ago");
        settings.GameData.UpdateCommand.CanExecute(null).ShouldBeTrue();
    }

    [Fact]
    public async Task An_update_is_logged()
    {
        await StartAsync();

        _harness.GameDataLogger.Collector.GetSnapshot().ShouldContain(
            record => record.Level == LogLevel.Information && record.Message.Contains("Updated db2 game data to 12.1.7.71423", StringComparison.Ordinal));
    }

    // OmniCD's list, as a source of game data like the DB2 tables

    private GameDataSourceViewModel OmniCd => _statusBar.GameData.Sources[1];

    private InMemoryGameDataSource OmniCdSource => _harness.OmniCdSource;

    [Fact]
    public async Task OmniCD_is_a_source_of_its_own_with_its_own_line_and_version()
    {
        await StartAsync();

        _statusBar.GameData.Sources.Select(source => source.Name).Take(2).ShouldBe(["DB2 (wago.tools)", "OmniCD"]);
        OmniCd.State.ShouldBe(StatusState.Ok);
        OmniCd.SettingsName.ShouldBe("OmniCD");
        OmniCd.SettingsVersion.ShouldBe("v2.8.35.1");
        OmniCd.Copy.ShouldBe("2.8.35.1 · checked today");
        Store.Copies[GameDataSourceId.OmniCd].Info.Version.ShouldBe("2.8.35.1");
        _harness.GameData.Catalog.ShouldNotBeNull().Provides.ShouldBe(GameDataKinds.DispelTypes | GameDataKinds.CooldownCategories);
    }

    [Fact]
    public async Task The_mirror_s_daily_new_tag_of_the_same_addon_version_downloads_nothing_again()
    {
        await StartAsync();
        OmniCdSource.Downloads.ShouldBe(["2.8.35.1"]);

        await _statusBar.GameData.UpdateCommand.ExecuteAsync(null);

        // The release is asked about again; its version, the addon's, is the one there is.
        OmniCdSource.ReleaseRequests.ShouldBe(2);
        OmniCdSource.Downloads.ShouldBe(["2.8.35.1"]);
    }

    [Fact]
    public async Task OmniCD_out_of_reach_leaves_the_other_source_alone_and_says_whose_host_is_down()
    {
        OmniCdSource.Offline = "offline";

        await StartAsync();

        Db2.State.ShouldBe(StatusState.Ok);
        OmniCd.State.ShouldBe(StatusState.Missing);
        OmniCd.Line.ShouldBe("Not downloaded: offline");
        OmniCd.TooltipDetail.ShouldBe("github.com couldn't be reached: offline.");
        _harness.GameData.Catalog.ShouldNotBeNull().Provides.ShouldBe(GameDataKinds.DispelTypes);
    }

    [Fact]
    public async Task A_list_that_fails_its_check_is_not_used_the_old_copy_stays_and_the_status_names_OmniCD_and_why()
    {
        await StartAsync();
        var catalog = _harness.GameData.Catalog;
        OmniCdSource.Version = "2.8.36";
        OmniCdSource.Files = new Dictionary<string, string> { ["Spells_Mainline"] = "local E = {}\n" };

        await _statusBar.GameData.UpdateCommand.ExecuteAsync(null);

        Store.Copies[GameDataSourceId.OmniCd].Info.Version.ShouldBe("2.8.35.1");
        _harness.GameData.Catalog.ShouldBeSameAs(catalog);
        _harness.GameData.Catalog.ShouldNotBeNull().Ability(5394).ShouldNotBeNull();
        OmniCd.State.ShouldBe(StatusState.Error);
        OmniCd.TooltipTitle.ShouldBe("Update failed");
        OmniCd.TooltipDetail.ShouldBe("The new copy failed its check: the list holds no E.spell_db table. Using the Dec 6 copy.");
        Db2.State.ShouldBe(StatusState.Ok);
        _harness.GameDataLogger.Collector.GetSnapshot().ShouldContain(
            record => record.Level == LogLevel.Warning && record.Message.Contains("omnicd game data failed its sanity check: the list holds no E.spell_db table", StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_OmniCD_update_is_logged_and_so_is_its_download()
    {
        await StartAsync();

        _harness.GameDataLogger.Collector.GetSnapshot().ShouldContain(
            record => record.Level == LogLevel.Information && record.Message.Contains("Updated omnicd game data to 2.8.35.1", StringComparison.Ordinal));
    }

    // The harness's clock stands at 2026-12-06 12:00 UTC.
    private void Have(TimeSpan age) =>
        Store.Copies[GameDataSourceId.Db2] = SampleGameData.Copy(SampleGameData.Db2(), "12.1.7.71423", _harness.Time.GetUtcNow() - age);

    private async Task StartAsync()
    {
        await _harness.GameData.LoadAsync(Cancellation);
        await _harness.GameData.UpdateIfDueAsync(Cancellation);
    }

    private static async Task Until(Func<bool> reached)
    {
        for (var tries = 0; tries < 500 && !reached(); tries++)
        {
            await Task.Delay(10, Cancellation);
        }

        reached().ShouldBeTrue();
    }
}
