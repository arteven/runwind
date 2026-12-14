using Runwind.Core.Replay;
using Runwind.Core.Settings;
using Runwind.Core.Time;
using Runwind.ViewModels.Replay;
using Shouldly;

namespace Runwind.ViewModels.Tests;

// Settings → Hidden spells and Settings → Storage, with a Replay open behind the page as "Timeline settings…" leaves it.
public partial class ReplayTests
{
    private SettingsViewModel Settings => _shell.Settings;

    private async Task ShowAsync(string spell)
    {
        var row = Settings.HiddenSpells.Single(row => row.Name == spell);
        row.ShowCommand.Execute(row.Spell);
        await Settings.SaveTask;
    }

    private async Task ResetViewSettingsAsync()
    {
        Settings.ResetViewSettingsCommand.Execute(null);
        await Settings.SaveTask;
    }

    // Every view setting there is, away from its default.
    private async Task ChangeEveryViewSettingAsync(ReplayViewModel replay)
    {
        var settings = _harness.ViewSettings;
        await settings.SetNearDeathAtAsync(NearDeathThreshold.FromPercent(5)!, Cancel);
        await settings.SetCooldownFromAsync(CooldownThreshold.FromSeconds(120)!, Cancel);
        await settings.SetShowAllCastsAsync(true, Cancel);
        await settings.SetMouseWheelAsync(MouseWheelMode.Pans, Cancel);
        await settings.SetFollowModeAsync(FollowMode.Scroll, Cancel);
        await settings.SetSpeedAsync(PlaybackSpeed.FromRate(2)!, Cancel);
        await settings.SetZoomedOutAsync(ZoomedOutLook.Bin, Cancel);
        await settings.SetIconsUpToAsync(IconThreshold.FromSeconds(30)!, Cancel);
        replay.ZoomInCommand.Execute(null);
        await replay.SaveTask;
        await HideAsync(replay, EnemySpell("Savage Rend"));
    }

    [Fact]
    public async Task Settings_lists_the_hidden_spells_as_they_were_hidden_each_with_whose_it_is()
    {
        var replay = await ReplayOfRunAAsync();
        Settings.HasHiddenSpells.ShouldBeFalse();

        await HideAsync(replay, PlayerSpell("Riptide"));
        await HideAsync(replay, EnemySpell("Shoot"));

        Settings.HasHiddenSpells.ShouldBeTrue();
        Settings.HiddenSpells.Select(row => (row.Name, row.Side)).ShouldBe([("Riptide", "Player"), ("Shoot", "Enemy")]);
    }

    [Fact]
    public async Task Show_in_Settings_brings_a_hidden_spell_back()
    {
        var replay = await ReplayOfRunAAsync();
        var rends = CastsOf(replay, "Savage Rend");
        var debuffs = HealerDebuffs(replay).Count;
        await HideAsync(replay, EnemySpell("Savage Rend"));
        await HideAsync(replay, PlayerSpell("Riptide"));

        await ShowAsync("Savage Rend");

        CastsOf(replay, "Savage Rend").ShouldBe(rends);
        HealerDebuffs(replay).Count.ShouldBe(debuffs);
        Presses(replay, TimelineRow.Casts).ShouldNotContain(press => press.Ability == "Riptide");
        Settings.HiddenSpells.Select(row => row.Name).ShouldBe(["Riptide"]);
        _harness.ViewSettingsStore.Saved.HiddenSpells.ShouldNotBeNull().Select(entry => entry!.Name).ShouldBe(["Riptide"]);
    }

    [Fact]
    public async Task A_Show_that_cannot_be_saved_still_shows_the_spell_and_says_so()
    {
        var replay = await ReplayOfRunAAsync();
        await HideAsync(replay, EnemySpell("Savage Rend"));
        _harness.ViewSettingsStore.SaveFailure = new UnauthorizedAccessException("Read-only");

        await ShowAsync("Savage Rend");

        Settings.HasHiddenSpells.ShouldBeFalse();
        CastsOf(replay, "Savage Rend").ShouldBeGreaterThan(0);
        Settings.HiddenSpellsSaveError.ShouldBe(SettingsViewModel.CouldNotSave);
    }

    [Fact]
    public async Task Reset_view_settings_puts_every_view_setting_back_and_the_open_Replay_with_it()
    {
        var replay = await ReplayOfRunAAsync();
        var casts = replay.Enemies.Casts.Length;
        await ChangeEveryViewSettingAsync(replay);

        await ResetViewSettingsAsync();

        var settings = _harness.ViewSettings;
        settings.NearDeathAt.ShouldBe(NearDeathThreshold.Default);
        settings.CooldownFrom.ShouldBe(CooldownThreshold.Default);
        settings.ShowAllCasts.ShouldBeFalse();
        settings.MouseWheel.ShouldBe(MouseWheelMode.Zooms);
        settings.FollowMode.ShouldBe(FollowMode.Page);
        settings.Speed.ShouldBe(PlaybackSpeed.Default);
        settings.ZoomedOut.ShouldBe(ZoomedOutLook.Merge);
        settings.IconsUpTo.ShouldBe(IconThreshold.Default);
        settings.ZoomSpan.ShouldBeNull();
        settings.HiddenSpells.ShouldBeEmpty();
        _harness.ViewSettingsStore.Saved.ShouldBe(new ViewSettings());
        Settings.HasHiddenSpells.ShouldBeFalse();
        Settings.ResetSaveError.ShouldBeNull();

        await replay.LoadTask;
        replay.ShowAllCasts.ShouldBeFalse();
        replay.Enemies.Casts.Length.ShouldBe(casts);
        replay.ViewSpan.ShouldBe(TimeSpan.FromMinutes(3));
        replay.ZoomedOut.ShouldBe(ZoomedOutLook.Merge);
        replay.SpeedText.ShouldBeNull();
        replay.Model.ShouldNotBeNull().NearDeathAt.ShouldBe(NearDeathThreshold.Default);
    }

    [Fact]
    public async Task A_reset_while_a_Replay_is_still_building_opens_it_at_the_default_zoom()
    {
        _harness.ViewSettingsStore.Saved = new ViewSettings(ZoomSpanMs: 30_000);
        await StartAsync();
        await OpenRunAsync(RunA, _runALogLink);
        var gate = new TaskCompletionSource();
        _harness.Store.ReadLogGate = gate.Task;
        Library.Runs.Single().OpenCommand.Execute(null);
        var replay = _shell.CurrentScreen.ShouldBeOfType<ReplayViewModel>();

        await ResetViewSettingsAsync();
        gate.SetResult();
        await replay.LoadTask;

        replay.ViewSpan.ShouldBe(TimeSpan.FromMinutes(3));
    }

    [Fact]
    public async Task Reset_view_settings_keeps_what_only_the_file_sets_and_touches_neither_credentials_nor_Runs()
    {
        _harness.ViewSettingsStore.Saved = new ViewSettings(LogLevel: "Debug", VideoRender: "Software", ShowAllCasts: true);
        var replay = await ReplayOfRunAAsync();
        var run = (await _harness.Store.ScanAsync(Cancel)).ShouldHaveSingleItem();

        await ResetViewSettingsAsync();

        _harness.ViewSettingsStore.Saved.ShouldBe(new ViewSettings(LogLevel: "Debug", VideoRender: "Software"));
        _credentials.Saved.ShouldBe(new Core.WarcraftLogs.WarcraftLogsCredentials(ClientId, ClientSecret));
        (await _harness.Store.ScanAsync(Cancel)).ShouldHaveSingleItem().ShouldBe(run);
        replay.Model.ShouldNotBeNull();
    }

    [Fact]
    public async Task A_reset_that_cannot_be_saved_holds_until_the_app_closes_says_so_and_is_written_by_the_next_save()
    {
        var replay = await ReplayOfRunAAsync();
        await ChangeEveryViewSettingAsync(replay);
        _harness.ViewSettingsStore.SaveFailure = new IOException("The disk is full");

        await ResetViewSettingsAsync();

        _harness.ViewSettings.HiddenSpells.ShouldBeEmpty();
        Settings.ResetSaveError.ShouldBe(SettingsViewModel.CouldNotSave);

        _harness.ViewSettingsStore.SaveFailure = null;
        await _harness.ViewSettings.SetFollowModeAsync(FollowMode.StayPut, Cancel);

        _harness.ViewSettingsStore.Saved.HiddenSpells.ShouldBeNull();
        _harness.ViewSettingsStore.Saved.ZoomedOut.ShouldBeNull();
        _harness.ViewSettingsStore.Saved.FollowMode.ShouldBe("stayput");
    }

    [Fact]
    public async Task Reset_clears_what_earlier_saves_said_could_not_be_kept()
    {
        var replay = await ReplayOfRunAAsync();
        _harness.ViewSettingsStore.SaveFailure = new IOException("The disk is full");
        await HideAsync(replay, EnemySpell("Savage Rend"));
        Settings.MouseWheel = Settings.MouseWheelChoices.Single(choice => choice.Mode == MouseWheelMode.Pans);
        await Settings.SaveTask;
        _harness.ViewSettingsStore.SaveFailure = null;

        await ResetViewSettingsAsync();

        replay.ShowsViewSettingUnsaved.ShouldBeFalse();
        Settings.ShowsMouseWheelSaveError.ShouldBeFalse();
        Settings.MouseWheel.ShouldNotBeNull().Mode.ShouldBe(MouseWheelMode.Zooms);
    }

    [Fact]
    public void Storage_shows_where_the_Library_the_settings_and_the_game_data_cache_are()
    {
        var locations = _harness.Locations;

        Settings.StorageFolders.Select(folder => (folder.Label, folder.Path)).ShouldBe(
        [
            ("Library", locations.LibraryDir),
            ("Settings", locations.ConfigDir),
            ("Game data cache", locations.GameDataDir),
        ]);
        var separator = Path.DirectorySeparatorChar;
        Settings.StorageFolders[0].ShownPath.ShouldBe($"~{separator}.local{separator}share{separator}runwind{separator}library");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task Open_folder_opens_that_folder(int index)
    {
        var folder = Settings.StorageFolders[index];

        await folder.OpenCommand.ExecuteAsync(null);

        _harness.Folders.Opened.ShouldBe([folder.Path]);
        folder.ShowsOpenError.ShouldBeFalse();
    }

    [Fact]
    public async Task A_folder_that_cannot_be_opened_says_so_until_it_can()
    {
        var folder = Settings.StorageFolders[0];
        _harness.Folders.Fails = true;

        await folder.OpenCommand.ExecuteAsync(null);

        folder.OpenError.ShouldBe("Couldn't open this folder.");

        _harness.Folders.Fails = false;
        await folder.OpenCommand.ExecuteAsync(null);

        folder.ShowsOpenError.ShouldBeFalse();
    }
}
